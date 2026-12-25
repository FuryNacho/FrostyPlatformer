#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using FrostyPlatformer;
using FrostyPlatformer.Models;

namespace PlayTest
{
    /// <summary>Startpunkt. Slutkod: 0 = bra, 1 = skillnad eller missad kontroll, 2 = krasch.</summary>
    internal static class PlayTestMain
    {
        /// <summary>Utmappens fil med manusets missade kontroller. Skrivs sist, så den visar också att körningen blev klar.</summary>
        public const string ResultFile = "result.txt";
        public const string TraceFile  = "trace.csv";
        public const string SoundFile  = "sound.csv";
        /// <summary>Först i namnet på utmappens kopior av körningens egna banor och rekord.</summary>
        private const string UserMapPrefix = "egen-bana-";
        private const string ScoresFile    = "scores.json";

        private static readonly string UserMapsDir = Path.Combine(AppContext.BaseDirectory, "Resources", "Assets", "MapData", "UserMaps");

        private static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            try
            {
                return args switch
                {
                    ["run", var scenario, var outDir] => Run(scenario, outDir),
                    ["compare", var before, var after] => Compare(before, after),
                    ["check"]             => Suite.Check(null),
                    ["check", var filter] => Suite.Check(filter),
                    ["save"]              => Suite.Save(null),
                    ["save", var filter]  => Suite.Save(filter),
                    _ => Usage(),
                };
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("KRASCH: " + ex);
                return 2;
            }
        }

        private static int Usage()
        {
            Console.Error.WriteLine("PlayTest check [filter]  |  save [filter]  |  run <manus.txt> <utmapp>  |  compare <före> <efter>");
            return 2;
        }

        private static int Run(string scenarioPath, string outDir)
        {
            var scenario = new Scenario(scenarioPath);

            // Körningar från samma bin-mapp delar inställningar, så en i taget. Nästa väntar på sin tur.
            // check och save kör från egna kopior av mappen och väntar därför inte på varandra.
            byte[] folder = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(AppContext.BaseDirectory));
            using var oneAtATime = WaitForTurn("FrostyPlatformer.PlayTest." + Convert.ToHexString(folder, 0, 8));

            Directory.CreateDirectory(outDir);
            foreach (string old in Directory.GetFiles(outDir, "*.png").Concat(Directory.GetFiles(outDir, UserMapPrefix + "*"))
                         .Append(Path.Combine(outDir, ResultFile)).Append(Path.Combine(outDir, TraceFile))
                         .Append(Path.Combine(outDir, SoundFile)))
                File.Delete(old);

            UseCleanSettings(scenario.Settings);
            UseCleanUserMaps(scenario.UserMaps);
            FrostyPlatformer.Global.GlobalNamespace.DevConfig.WorldMapEditor = scenario.WorldMapEditor;
            GameRandom.UseSeed(scenario.Seed);   // före spelet: Program skapar slump direkt

            using (var game = new ScriptedGame(scenario, outDir))
            {
                game.Run();
                if (!game.Completed) throw new InvalidOperationException("Körningen avbröts innan manuset var klart");
                SaveUserMaps(outDir);
                return Report(scenario, outDir, game.Failures);
            }
        }

        public static System.Threading.Mutex WaitForTurn(string name)
        {
            var mutex = new System.Threading.Mutex(false, name);
            try { mutex.WaitOne(); } catch (System.Threading.AbandonedMutexException) { }
            return mutex;
        }

        private static int Report(Scenario scenario, string outDir, List<string> failures)
        {
            File.WriteAllLines(Path.Combine(outDir, ResultFile), failures);
            foreach (string failure in failures) Console.WriteLine("FEL  " + failure);
            Console.WriteLine($"{(failures.Count == 0 ? "OK" : "FEL")}  {scenario.Name} -> {outDir}");
            return failures.Count == 0 ? 0 : 1;
        }

        // Spelet sparar bredvid sin egen exe. PlayTest har en egen bin-mapp, så spelarens
        // riktiga sparfiler rörs aldrig. Ljudet är av och varje körning börjar från noll,
        // eller från de sparfiler manuset ber om (versionerat under Tools/PlayTest/Data).
        private static void UseCleanSettings(string? source)
        {
            string dir = Path.Combine(AppContext.BaseDirectory, "Resources", "Settings");
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            Directory.CreateDirectory(dir);

            var settings = new SettingsObj { AudioOn = false, EditorAudioOn = false, ScreenMode = ScreenMode.Windowed };
            File.WriteAllText(Path.Combine(dir, "settings.json"), JsonSerializer.Serialize(settings));
            if (source != null) CopyFiles(source, dir);
        }

        // Editorn och My Maps skriver egna banor och rekord. Mappen töms före varje körning
        // och fylls bara med det manuset ber om (versionerat under Tools/PlayTest/Data).
        private static void UseCleanUserMaps(string? source)
        {
            if (Directory.Exists(UserMapsDir)) Directory.Delete(UserMapsDir, recursive: true);
            Directory.CreateDirectory(UserMapsDir);
            if (source != null) CopyFiles(source, UserMapsDir);
        }

        // Banorna som finns på disken när manuset är klart läggs bredvid skärmdumparna och jämförs byte för byte.
        // Rekordfilen har klockslaget då rekordet sattes. Det låses, annars skulle varje körning skilja.
        private static void SaveUserMaps(string outDir)
        {
            foreach (string file in Directory.GetFiles(UserMapsDir))
            {
                string name = Path.GetFileName(file), copy = Path.Combine(outDir, UserMapPrefix + name);
                if (name.StartsWith(ScoresFile, StringComparison.OrdinalIgnoreCase))
                    File.WriteAllText(copy, Regex.Replace(File.ReadAllText(file), "(\"SetAt\"\\s*:\\s*\")[^\"]*", "$1låst"));
                else
                    File.Copy(file, copy, overwrite: true);
            }
        }

        private static void CopyFiles(string from, string to)
        {
            foreach (string file in Directory.GetFiles(from))
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
        }

        private static int Compare(string before, string after)
        {
            var differences = Differences(before, after);
            foreach (string line in differences) Console.WriteLine(line);

            bool same = differences.Count == 0;
            Console.WriteLine(same ? $"LIKA  {File.ReadAllLines(Path.Combine(before, TraceFile)).Length - 1} bilder" : "OLIKA");
            return same ? 0 : 1;
        }

        /// <summary>Det som skiljer två utmappar, som rader att skriva ut. Tom lista = lika.</summary>
        public static List<string> Differences(string before, string after)
        {
            string[] a = File.ReadAllLines(Path.Combine(before, TraceFile));
            string[] b = File.ReadAllLines(Path.Combine(after,  TraceFile));
            var found = new List<string>();

            int row = Enumerable.Range(0, Math.Min(a.Length, b.Length)).FirstOrDefault(i => a[i] != b[i], -1);
            if (row >= 0)
            {
                string[] names = a[0].Split(','), va = a[row].Split(','), vb = b[row].Split(',');
                found.Add($"SKILLNAD först på bild {va[0]}:");
                for (int c = 0; c < names.Length; c++)
                    if (va[c] != vb[c]) found.Add($"  {names[c]}: {va[c]} -> {vb[c]}");
            }
            else if (a.Length != b.Length)
            {
                found.Add($"SKILLNAD i längd: {a.Length - 1} -> {b.Length - 1} bilder");
            }

            found.AddRange(SoundDifferences(Path.Combine(before, SoundFile), Path.Combine(after, SoundFile)));

            found.AddRange(FileDifferences(before, after, "*.png", "skärmdump"));
            found.AddRange(FileDifferences(before, after, UserMapPrefix + "*", "sparad fil"));

            string[] missedBefore = Missed(before), missedAfter = Missed(after);
            if (!missedBefore.SequenceEqual(missedAfter))
            {
                found.Add("SKILLNAD i missade kontroller:");
                found.AddRange(missedBefore.Except(missedAfter).Select(m => "  bara före:  " + m));
                found.AddRange(missedAfter.Except(missedBefore).Select(m => "  bara efter: " + m));
            }
            return found;
        }

        private static IEnumerable<string> FileDifferences(string before, string after, string pattern, string kind)
        {
            var names = new[] { before, after }.SelectMany(d => Directory.GetFiles(d, pattern))
                                               .Select(f => Path.GetFileName(f)!).Distinct().OrderBy(n => n, StringComparer.Ordinal);
            foreach (string name in names)
            {
                string fa = Path.Combine(before, name), fb = Path.Combine(after, name);
                if      (!File.Exists(fa)) yield return $"SKILLNAD i {kind}: {name} finns bara efter";
                else if (!File.Exists(fb)) yield return $"SKILLNAD i {kind}: {name} finns bara före";
                else if (!File.ReadAllBytes(fa).AsSpan().SequenceEqual(File.ReadAllBytes(fb))) yield return $"SKILLNAD i {kind}: {name}";
            }
        }

        private static IEnumerable<string> SoundDifferences(string before, string after)
        {
            if (!File.Exists(before) || !File.Exists(after)) return new[] { "LJUD kan inte jämföras: sound.csv saknas. Spara om facit." };

            string[] a = File.ReadAllLines(before), b = File.ReadAllLines(after);
            int row = Enumerable.Range(0, Math.Max(a.Length, b.Length)).FirstOrDefault(i => a.ElementAtOrDefault(i) != b.ElementAtOrDefault(i), -1);
            if (row < 0) return Array.Empty<string>();
            return new[] { "SKILLNAD i ljud, första raden (bild,ljud):",
                           "  före:  " + (a.ElementAtOrDefault(row) ?? "slut"), "  efter: " + (b.ElementAtOrDefault(row) ?? "slut") };
        }

        public static string[] Missed(string dir)
        {
            string path = Path.Combine(dir, ResultFile);
            return File.Exists(path) ? File.ReadAllLines(path) : Array.Empty<string>();
        }
    }
}
