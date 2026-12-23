#nullable enable
using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;

namespace FrostyPlatformer.Core
{
    public class ReadWrite
    {
        private static readonly JsonSerializerOptions _jsonOptions = new()
        {
            WriteIndented          = true,
            PropertyNameCaseInsensitive = true,
        };

        // Extrafilerna ligger bredvid huvudfilen. De får inte sluta på .json: allt som gör det i UserMaps räknas som en bana.
        private const string BackupSuffix = ".bak";        // den förra hela versionen
        private const string NewSuffix    = ".ny";         // håller på att skrivas, läses aldrig
        private const string BrokenSuffix = ".trasig";     // gick inte att förstå, sparas för säkerhets skull
        private const string UnreadSuffix = ".undanlagd";  // hel, men var låst när spelet ville läsa den
        private const int MaxSetAside  = 9;    // högst så många undanlagda filer av varje sort
        private const int DiskAttempts = 10;   // ett virusskydd kan hålla en fil låst en kort stund
        private const int DiskRetryMs  = 25;

        // Filer som var låsta när spelet ville läsa dem. Delas av alla ReadWrite, för Aggregate byter objekt när loggen slås på.
        private static readonly ConcurrentDictionary<string, bool> _neverRead = new();

        private enum FileState { Empty, Whole, Broken, Unreadable }   // Empty = saknas, 0 byte eller bara nollbyte

        private sealed record LoadedFile<T>(FileState State, byte[] Bytes, T? Value = default, Exception? Error = null);

        private string Root { get; set; }
        public string GetRoot { get { return Root; } }

        private bool EnableWriteToLog { get; set; }


        public ReadWrite(bool enableWriteToLog = false)
        {
            EnableWriteToLog = enableWriteToLog;
            Root = GetCorrectPath();
        }

        /// <summary>För tester: läser och skriver under en egen mapp.</summary>
        internal ReadWrite(string root, bool enableWriteToLog = false)
        {
            EnableWriteToLog = enableWriteToLog;
            Root = root;
        }

        /// <summary>
        /// För tester: anropas före varje ändring på disken med filen som strax ändras.
        /// Kastar testet ett fel här ser disken ut som om spelet dött just då.
        /// </summary>
        internal Action<string>? BeforeDiskChange { get; set; }

        private string GetCorrectPath()
        {
            Root = System.IO.Path.Combine(Environment.CurrentDirectory);
            var BaseDirectory = AppDomain.CurrentDomain.BaseDirectory;
           
            return BaseDirectory;
        }


        /// <summary>
        /// Läser filen. Är den trasig, tom, låst eller borta läses reservkopian. Går inte den heller: default.
        /// </summary>
        public T? ReadJson<T>(string FilePath, string FileName, string FileExtension, bool CreateFile = true)
        {
            try
            {
                CreateIfNotExists(FilePath, FileName, FileExtension, CreateFile);
                string path = FullPathTo(FilePath, FileName, FileExtension);

                foreach (string candidate in new[] { path, path + BackupSuffix })
                {
                    var file = Load<T>(candidate);
                    if (file.State == FileState.Unreadable) _neverRead[candidate] = true;
                    else                                    _neverRead.TryRemove(candidate, out _);

                    if (file.State == FileState.Whole)
                    {
                        if (candidate != path) WriteToLog($"ReadJson - Använder reservkopian {candidate}");
                        return file.Value;
                    }
                    WriteToLog($"ReadJson - {file.State}: {candidate} {file.Error}");
                }
            }
            catch (Exception ex)
            {
                WriteToLog(ex.ToString());
            }
            return default(T);
        }

        /// <summary>Sparar till filen. Går något fel är den gamla filen orörd och svaret false.</summary>
        /// <remarks>
        /// MÖNSTER: Skriv bredvid och byt plats, med reservkopia.
        ///
        /// MOTIVERING:
        /// Skrivs filen över direkt och datorn dör mitt i är alla sparplatser borta. Här skrivs den nya
        /// versionen färdigt i en egen fil, och sedan byts bara namnet. Huvudfilen ändras först i allra sista
        /// steget, så den är alltid antingen den gamla eller den nya. Innan dess sparas det som annars skulle
        /// gå förlorat: en hel huvudfil blir reservkopia, och en trasig läggs undan utan att röra reservkopian.
        ///
        /// File.Move med overwrite är ett namnbyte på både Windows och Linux. File.Replace används inte:
        /// på Linux tar den bort reservkopian innan den gör en ny.
        ///
        /// ANVÄNDNING:
        /// Används för settings.json, highscore.json och scores.json. Anroparen behöver inte veta något om extrafilerna.
        /// </remarks>
        public bool WriteJson<T>(string FilePath, string FileName, string FileExtension, T obj)
        {
            try
            {
                CreateIfNotExists(FilePath, FileName, FileExtension, CreateFile: false);   // skapar mappen
                string path   = FullPathTo(FilePath, FileName, FileExtension);
                string backup = path + BackupSuffix;
                byte[] json   = new UTF8Encoding(false).GetBytes(JsonSerializer.Serialize(obj, _jsonOptions));

                var current = SetAsideIfNeeded<T>(path, path);
                if (current.State == FileState.Whole)
                {
                    SetAsideIfNeeded<T>(backup, path);
                    ReplaceFile(backup, current.Bytes);
                }
                ReplaceFile(path, json);
            }
            catch (Exception ex)
            {
                WriteToLog(ex.ToString());
                return false;
            }
            return true;
        }

        private static LoadedFile<T> Load<T>(string path)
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
                T? value = JsonSerializer.Deserialize<T>(reader.ReadToEnd(), _jsonOptions);
                return new(value == null ? FileState.Broken : FileState.Whole, bytes, value);
            }
            catch (JsonException ex) { return new(FileState.Broken, bytes, Error: ex); }
        }

        // Anropas innan file skrivs över. Sparar en kopia om innehållet är trasigt, eller helt men aldrig kom med in i spelet.
        private LoadedFile<T> SetAsideIfNeeded<T>(string file, string mainPath)
        {
            var loaded = Load<T>(file);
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

        private static bool IsMissing(Exception ex)   => ex is FileNotFoundException or DirectoryNotFoundException;
        private static bool IsDiskError(Exception ex) => ex is IOException or UnauthorizedAccessException;

        public void WriteToLog(string Msg)
        {
            if (!EnableWriteToLog) return;
            try
            {
                var fullDirectory = CreateIfNotExists("\\Log", "\\log", ".txt");
                string[] lines = {
                    "--------------------------------"+DateTime.Now+"--------------------------------",
                    Msg,
                    "END"
                };

                using (StreamWriter writer = new StreamWriter(fullDirectory, true))
                {
                    foreach (var line in lines)
                        writer.WriteLine(line);
                }
            }
            catch (Exception ex) when (IsDiskError(ex)) { }   // en full disk får inte fälla spelet via loggen
        }

        private string FullPathTo(string FilePath, string FileName, string FileExtension)
            => NormalizeSeparators(Root + FilePath + FileName + FileExtension);

        public string CreateIfNotExists(string FilePath, string FileName, string FileExtension, bool CreateFile = true)
        {
            string PathLocation = NormalizeSeparators(Root + FilePath);
            string FullPath     = FullPathTo(FilePath, FileName, FileExtension);

            if (!string.IsNullOrEmpty(FilePath) && !System.IO.Directory.Exists(PathLocation))
            {
                var info = System.IO.Directory.CreateDirectory(PathLocation);
            }

            if (!string.IsNullOrEmpty(FilePath) && !string.IsNullOrEmpty(FileName) && !string.IsNullOrEmpty(FileExtension) && !File.Exists(FullPath))
            {
                if (CreateFile)
                {
                    using (StreamWriter writer = new StreamWriter(FullPath)) { };
                }
                else
                {
                    return string.Empty;
                }
            }

            return FullPath;
        }

        /// <summary>
        /// Normaliserar sökvägsseparatorer till plattformens egen — '\' på Windows,
        /// '/' på Linux (t.ex. Raspberry Pi).
        /// </summary>
        /// <remarks>
        /// MÖNSTER: Normaliserings-boundary (Anti-Corruption Layer för filsystemet).
        ///
        /// MOTIVERING:
        /// Kodbasens sökvägskonstanter (PathSprites, DataFile.Settings m.fl.) är skrivna
        /// med Windows-backslash. På Linux är '\' ett giltigt filnamnstecken — INTE en
        /// mappavgränsare — så utan detta blir "root/\Resources\hero.png" ETT enda knasigt
        /// filnamn och all asset-laddning brister. Genom att normalisera vid fil-I/O-gränsen
        /// (denna klass) behöver resten av koden aldrig känna till plattformen. På Windows
        /// är resultatet oförändrat (backslash → backslash), så beteendet där är intakt.
        ///
        /// ANVÄNDNING:
        /// Anropas i CreateIfNotExists på de sammansatta sökvägarna innan de rör disken.
        /// </remarks>
        internal static string NormalizeSeparators(string path)
            => path.Replace('\\', System.IO.Path.DirectorySeparatorChar)
                   .Replace('/',  System.IO.Path.DirectorySeparatorChar);


    }

}
