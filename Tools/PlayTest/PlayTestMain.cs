#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using FrostyPlatformer;
using FrostyPlatformer.Models;

namespace PlayTest
{
    /// <summary>Startpunkt. Slutkod: 0 = bra, 1 = skillnad eller missad kontroll, 2 = krasch.</summary>
    internal static class PlayTestMain
    {
        private static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            try
            {
                return args switch
                {
                    ["run", var scenario, var outDir] => Run(scenario, outDir),
                    ["compare", var before, var after] => Compare(before, after),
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
            Console.Error.WriteLine("PlayTest run <manus.txt> <utmapp>  |  PlayTest compare <före> <efter>");
            return 2;
        }

        private static int Run(string scenarioPath, string outDir)
        {
            var scenario = new Scenario(scenarioPath);

            // Alla körningar delar samma inställningsmapp, så en i taget. Nästa väntar på sin tur.
            using var oneAtATime = new System.Threading.Mutex(false, "FrostyPlatformer.PlayTest");
            try { oneAtATime.WaitOne(); } catch (System.Threading.AbandonedMutexException) { }

            if (Directory.Exists(outDir))
                foreach (string old in Directory.GetFiles(outDir, "*.png")) File.Delete(old);
            Directory.CreateDirectory(outDir);

            UseCleanSettings();
            UseCleanUserMaps(scenario.UserMaps);
            GameRandom.UseSeed(scenario.Seed);   // före spelet: Aggregate skapar slump direkt

            using var game = new ScriptedGame(scenario, outDir);
            game.Run();

            foreach (string failure in game.Failures) Console.WriteLine("FEL  " + failure);
            Console.WriteLine($"{(game.Failures.Count == 0 ? "OK" : "FEL")}  {scenario.Name} -> {outDir}");
            return game.Failures.Count == 0 ? 0 : 1;
        }

        // Spelet sparar bredvid sin egen exe. PlayTest har en egen bin-mapp, så spelarens
        // riktiga sparfiler rörs aldrig. Ljudet är av och varje körning börjar från noll.
        private static void UseCleanSettings()
        {
            string dir = Path.Combine(AppContext.BaseDirectory, "Resources", "Settings");
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            Directory.CreateDirectory(dir);

            var settings = new SettingsObj { AudioOn = false, EditorAudioOn = false, ScreenMode = ScreenMode.Windowed };
            File.WriteAllText(Path.Combine(dir, "settings.json"), JsonSerializer.Serialize(settings));
        }

        // Editorn och My Maps skriver egna banor och rekord. Mappen töms före varje körning
        // och fylls bara med det manuset ber om (versionerat under Tools/PlayTest/Data).
        private static void UseCleanUserMaps(string? source)
        {
            string dir = Path.Combine(AppContext.BaseDirectory, "Resources", "Assets", "MapData", "UserMaps");
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
            Directory.CreateDirectory(dir);
            if (source == null) return;

            foreach (string file in Directory.GetFiles(source))
                File.Copy(file, Path.Combine(dir, Path.GetFileName(file)));
        }

        private static int Compare(string before, string after)
        {
            string[] a = File.ReadAllLines(Path.Combine(before, "trace.csv"));
            string[] b = File.ReadAllLines(Path.Combine(after,  "trace.csv"));
            bool same = true;

            int row = Enumerable.Range(0, Math.Min(a.Length, b.Length)).FirstOrDefault(i => a[i] != b[i], -1);
            if (row >= 0)
            {
                same = false;
                string[] names = a[0].Split(','), va = a[row].Split(','), vb = b[row].Split(',');
                Console.WriteLine($"SKILLNAD först på bild {va[0]}:");
                for (int c = 0; c < names.Length; c++)
                    if (va[c] != vb[c]) Console.WriteLine($"  {names[c]}: {va[c]} -> {vb[c]}");
            }
            else if (a.Length != b.Length)
            {
                same = false;
                Console.WriteLine($"SKILLNAD i längd: {a.Length - 1} -> {b.Length - 1} bilder");
            }

            var shots = new[] { before, after }.SelectMany(d => Directory.GetFiles(d, "*.png"))
                                               .Select(f => Path.GetFileName(f)!).Distinct().OrderBy(n => n);
            foreach (string shot in shots)
            {
                string fa = Path.Combine(before, shot), fb = Path.Combine(after, shot);
                if (File.Exists(fa) && File.Exists(fb) && File.ReadAllBytes(fa).AsSpan().SequenceEqual(File.ReadAllBytes(fb))) continue;
                same = false;
                Console.WriteLine($"SKILLNAD i skärmdump: {shot}");
            }

            Console.WriteLine(same ? $"LIKA  {a.Length - 1} bilder" : "OLIKA");
            return same ? 0 : 1;
        }
    }
}
