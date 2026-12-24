#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;

namespace FrostyPlatformer.Core
{
    /// <summary>
    /// Läser, skriver och tar bort en fil så att ett avbrott mitt i aldrig förstör den.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Skriv bredvid och byt plats, med reservkopia.
    ///
    /// MOTIVERING:
    /// Skrivs filen över direkt och datorn dör mitt i är innehållet borta. Här skrivs den nya
    /// versionen färdigt i en egen fil, och sedan byts bara namnet. Huvudfilen ändras först i allra sista
    /// steget, så den är alltid antingen den gamla eller den nya. Innan dess sparas det som annars skulle
    /// gå förlorat: en hel huvudfil blir reservkopia, och en trasig läggs undan utan att röra reservkopian.
    ///
    /// File.Move med overwrite är ett namnbyte på både Windows och Linux. File.Replace används inte:
    /// på Linux tar den bort reservkopian innan den gör en ny.
    ///
    /// ANVÄNDNING:
    /// ReadWrite använder den för sparfilerna och TiledMapRepository för banorna. Anroparen skickar med en
    /// funktion som förstår innehållet. Den svarar null eller kastar JsonException om filen är trasig.
    /// </remarks>
    internal sealed class SafeFile
    {
        // Extrafilerna ligger bredvid huvudfilen. De får inte sluta på .json: allt som gör det i UserMaps räknas som en bana.
        private const string BackupSuffix = ".bak";        // den förra hela versionen
        private const string NewSuffix    = ".ny";         // håller på att skrivas, läses aldrig
        private const string BrokenSuffix = ".trasig";     // gick inte att förstå, sparas för säkerhets skull
        private const string UnreadSuffix = ".undanlagd";  // hel, men var låst när spelet ville läsa den
        private const int MaxSetAside  = 9;    // högst så många undanlagda filer av varje sort
        private const int DiskAttempts = 10;   // ett virusskydd kan hålla en fil låst en kort stund
        private const int DiskRetryMs  = 25;

        // Filer som var låsta när spelet ville läsa dem. Delas av alla SafeFile, för samma fil kan läsas genom flera
        // (spelets banor läses av två TiledMapRepository).
        private static readonly ConcurrentDictionary<string, bool> _neverRead = new();

        private enum FileState { Empty, Whole, Broken, Unreadable }   // Empty = saknas, 0 byte eller bara nollbyte

        private sealed record LoadedFile<T>(FileState State, byte[] Bytes, T? Value = default, Exception? Error = null);

        /// <summary>
        /// För tester: anropas före varje ändring på disken med filen som strax ändras.
        /// Kastar testet ett fel här ser disken ut som om spelet dött just då.
        /// </summary>
        internal Action<string>? BeforeDiskChange { get; set; }

        /// <summary>
        /// Läser filen. Är den trasig, tom, låst eller borta läses reservkopian. Går inte den heller: default.
        /// Ändrar aldrig något på disken.
        /// </summary>
        public T? Read<T>(string path, Func<string, T?> parse, Action<string>? log = null)
        {
            foreach (string candidate in new[] { path, path + BackupSuffix })
            {
                var file = Load(candidate, parse);
                if (file.State == FileState.Unreadable) _neverRead[candidate] = true;
                else                                    _neverRead.TryRemove(candidate, out _);

                if (file.State == FileState.Whole)
                {
                    if (candidate != path) log?.Invoke($"Använder reservkopian {candidate}");
                    return file.Value;
                }
                log?.Invoke($"{file.State}: {candidate} {file.Error}");
            }
            return default;
        }

        /// <summary>Skriver filen. Går något fel kastas felet och den gamla filen är orörd.</summary>
        public void Write<T>(string path, byte[] bytes, Func<string, T?> parse)
        {
            string backup = path + BackupSuffix;

            var current = SetAsideIfNeeded(path, path, parse);
            if (current.State == FileState.Whole)
            {
                SetAsideIfNeeded(backup, path, parse);
                ReplaceFile(backup, current.Bytes);
            }
            ReplaceFile(path, bytes);
        }

        /// <summary>
        /// Tar bort filen och alla extrafiler. Reservkopian först och huvudfilen sist: avbryts det mitt i finns
        /// filen kvar och kan tas bort igen, men en gammal reservkopia blir aldrig ensam kvar.
        /// </summary>
        public void Delete(string path)
        {
            foreach (string extra in ExtraFiles(path))
            {
                // Är en extrafil låst ska det inte hindra spelaren från att ta bort själva filen.
                try { DeleteIfExists(extra); }
                catch (Exception ex) when (IsDiskError(ex)) { }
            }
            DeleteIfExists(path);
        }

        /// <summary>Tar bort bara reservkopian. Går det inte kastas felet.</summary>
        public void DeleteBackup(string path) => DeleteIfExists(path + BackupSuffix);

        private static IEnumerable<string> ExtraFiles(string path)
        {
            var kept = new List<string> { path + BackupSuffix };
            foreach (string name in new[] { path + BrokenSuffix, path + UnreadSuffix })
            {
                kept.Add(name);
                for (int number = 2; number <= MaxSetAside; number++) kept.Add(name + number);
            }
            return kept.Concat(kept.Prepend(path).Select(file => file + NewSuffix));
        }

        private void DeleteIfExists(string file)
        {
            if (!File.Exists(file)) return;
            BeforeDiskChange?.Invoke(file);
            Retry(() => { File.Delete(file); return true; }, DiskAttempts);
            _neverRead.TryRemove(file, out _);
        }

        private static LoadedFile<T> Load<T>(string path, Func<string, T?> parse)
        {
            byte[] bytes;
            try
            {
                // Var filen låst redan förra gången väntar vi inte igen, annars hackar spelet.
                bytes = Retry(() => File.ReadAllBytes(path), _neverRead.ContainsKey(path) ? 1 : DiskAttempts);
            }
            catch (Exception ex) when (IsMissing(ex)) { return new(FileState.Empty, Array.Empty<byte>()); }
            catch (Exception ex) when (IsDiskError(ex)) { return new(FileState.Unreadable, Array.Empty<byte>(), Error: ex); }

            if (bytes.All(b => b == 0)) return new(FileState.Empty, bytes);
            try
            {
                using var reader = new StreamReader(new MemoryStream(bytes));   // klarar BOM, precis som File.ReadAllText
                T? value = parse(reader.ReadToEnd());
                return new(value == null ? FileState.Broken : FileState.Whole, bytes, value);
            }
            catch (JsonException ex) { return new(FileState.Broken, bytes, Error: ex); }
        }

        // Anropas innan file skrivs över. Sparar en kopia om innehållet är trasigt, eller helt men aldrig kom med in i spelet.
        private LoadedFile<T> SetAsideIfNeeded<T>(string file, string mainPath, Func<string, T?> parse)
        {
            var loaded = Load(file, parse);
            if (loaded.State == FileState.Unreadable)
                throw new IOException($"{file} går inte att läsa just nu och skrivs därför inte över.", loaded.Error);

            if (loaded.State == FileState.Broken)
                SetAside(mainPath + BrokenSuffix, loaded.Bytes);
            else if (loaded.State == FileState.Whole && _neverRead.ContainsKey(file))
                SetAside(mainPath + UnreadSuffix, loaded.Bytes);
            return loaded;
        }

        // Första lediga av namn, namn2 ... namn9. Samma innehåll sparas bara en gång. Är alla upptagna byts den sista
        // ut: de äldsta är kvar, för där finns troligast spelarens riktiga framsteg, och sparandet slutar aldrig fungera.
        private void SetAside(string name, byte[] bytes)
        {
            string target = name;
            for (int number = 2; File.Exists(target); number++)
            {
                if (File.ReadAllBytes(target).AsSpan().SequenceEqual(bytes)) return;
                if (number > MaxSetAside) break;
                target = name + number;
            }
            ReplaceFile(target, bytes);
        }

        // target är hela tiden antingen den gamla eller den nya filen, aldrig en halv.
        private void ReplaceFile(string target, byte[] bytes)
        {
            string newFile = target + NewSuffix;

            BeforeDiskChange?.Invoke(newFile);
            using (var stream = new FileStream(newFile, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);   // innehållet måste ligga på disken före namnbytet
            }

            BeforeDiskChange?.Invoke(target);
            Retry(() => { File.Move(newFile, target, overwrite: true); return true; }, DiskAttempts);
            _neverRead.TryRemove(target, out _);
        }

        private static T Retry<T>(Func<T> action, int attempts)
        {
            for (int attempt = 1; ; attempt++)
            {
                try { return action(); }
                catch (Exception ex) when (attempt < attempts && IsDiskError(ex) && !IsMissing(ex)) { Thread.Sleep(DiskRetryMs); }
            }
        }

        private static bool IsMissing(Exception ex)    => ex is FileNotFoundException or DirectoryNotFoundException;
        internal static bool IsDiskError(Exception ex) => ex is IOException or UnauthorizedAccessException;
    }
}
