#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace PlayTest
{
    /// <summary>
    /// check och save: kör alla manus, några samtidigt, och jämför med eller sparar facit.
    /// Varje körning är en egen process (run) från en egen kopia av bin-mappen,
    /// så att inställningar och egna banor aldrig delas. Inga länkar, bara riktiga kopior.
    /// </summary>
    internal static class Suite
    {
        private const int MaxAtOnce = 4;
        private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(90);   // längsta manuset tar runt 10 s

        /// <summary>Ett körts manus. Crash är null när körningen blev klar.</summary>
        private sealed record Outcome(string Name, string OutDir, string? Crash);

        private static readonly string Root    = FindRoot();
        private static readonly string Output  = Path.Combine(Root, "artifacts", "playtest");
        private static readonly string Facit   = Path.Combine(Output, "facit");
        private static readonly string Latest  = Path.Combine(Output, "senaste");
        private static readonly string OldFacit = Facit + ".gammal";

        public static int Check(string? filter)
        {
            var clock = Stopwatch.StartNew();
            using var turn = TakeTurn();
            int same = 0, known = 0, different = 0, noFacit = 0, crashed = 0;

            foreach (var run in RunAll(filter))
            {
                Outcome outcome = run.Result;
                string facit = Path.Combine(Facit, outcome.Name);
                if (outcome.Crash != null)
                {
                    crashed++;
                    Print("KRASCH", outcome.Name, new[] { outcome.Crash });
                }
                else if (!IsComplete(facit))
                {
                    noFacit++;
                    Print("SAKNAR FACIT", outcome.Name, PlayTestMain.Missed(outcome.OutDir));
                }
                else if (PlayTestMain.Differences(facit, outcome.OutDir) is { Count: > 0 } differences)
                {
                    different++;
                    Print("OLIKA", outcome.Name, differences);
                }
                else if (PlayTestMain.Missed(outcome.OutDir) is { Length: > 0 } missed)
                {
                    known++;
                    Print("KÄNT FEL", outcome.Name, missed.Prepend("samma som facit:"));
                }
                else
                {
                    same++;
                    Print("LIKA", outcome.Name, Array.Empty<string>());
                }
            }

            Console.WriteLine();
            Console.WriteLine($"{same} lika, {known} med känt fel, {different} olika, {noFacit} saknar facit, " +
                              $"{crashed} kraschade. {clock.Elapsed.TotalSeconds:0} s");
            return crashed > 0 ? 2 : different + noFacit > 0 ? 1 : 0;
        }

        public static int Save(string? filter)
        {
            var clock = Stopwatch.StartNew();
            using var turn = TakeTurn();
            var outcomes = new List<Outcome>();

            foreach (var run in RunAll(filter))
            {
                Outcome outcome = run.Result;
                outcomes.Add(outcome);
                if (outcome.Crash != null)
                    Print("KRASCH", outcome.Name, new[] { outcome.Crash });
                else if (PlayTestMain.Missed(outcome.OutDir) is { Length: > 0 } missed)
                    Print("MISSAR", outcome.Name, missed);
                else
                    Print("OK", outcome.Name, Array.Empty<string>());
            }

            Console.WriteLine();
            int crashed = outcomes.Count(o => o.Crash != null);
            if (crashed > 0)
            {
                Console.WriteLine($"{crashed} kraschade. Facit är INTE ändrat. {clock.Elapsed.TotalSeconds:0} s");
                return 2;
            }

            ReplaceFacit(outcomes, keepOthers: filter != null);
            int missing = outcomes.Count(o => PlayTestMain.Missed(o.OutDir).Length > 0);
            Console.WriteLine($"Nytt facit för {outcomes.Count} manus, varav {missing} med missade kontroller. " +
                              $"{clock.Elapsed.TotalSeconds:0} s");
            return 0;
        }

        // Nytt facit byggs bredvid och byter sedan plats med det gamla, så att det aldrig blir halvt utbytt.
        // Sparas allt börjar det tomt, så att borttagna manus försvinner. Med filter följer övriga med.
        private static void ReplaceFacit(List<Outcome> outcomes, bool keepOthers)
        {
            string next = Facit + ".ny";
            DeleteIfExists(next);
            Directory.CreateDirectory(next);

            if (keepOthers && Directory.Exists(Facit))
                foreach (string dir in Directory.GetDirectories(Facit))
                    if (!outcomes.Any(o => o.Name == Path.GetFileName(dir)))
                        CopyFiles(dir, Path.Combine(next, Path.GetFileName(dir)));
            foreach (Outcome outcome in outcomes)
                CopyFiles(outcome.OutDir, Path.Combine(next, outcome.Name));

            DeleteIfExists(OldFacit);
            if (Directory.Exists(Facit)) Directory.Move(Facit, OldFacit);
            Directory.Move(next, Facit);
            DeleteIfExists(OldFacit);
        }

        // En check eller save i taget: de delar arbetskopior, facit och senaste.
        private static IDisposable TakeTurn()
        {
            var mutex = PlayTestMain.WaitForTurn("FrostyPlatformer.PlayTest.Suite");
            // Avbröts en save mitt i bytet finns det gamla facit kvar under sitt tillfälliga namn.
            if (!Directory.Exists(Facit) && Directory.Exists(OldFacit)) Directory.Move(OldFacit, Facit);
            return mutex;
        }

        // Startar alla valda manus och lämnar dem i namnordning, så att utskriften blir lika varje gång.
        private static List<Task<Outcome>> RunAll(string? filter)
        {
            var scenarios = Directory.GetFiles(Path.Combine(Root, "Tools", "PlayTest", "Scenarios"), "*.txt")
                .Where(f => filter == null || Path.GetFileNameWithoutExtension(f).Contains(filter, StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.Ordinal).ToList();
            if (scenarios.Count == 0) throw new ArgumentException($"Inget manus matchar '{filter}'");

            if (filter == null) DeleteIfExists(Latest);

            int atOnce = Math.Clamp(Environment.ProcessorCount / 2, 1, MaxAtOnce);
            var freeDirs = new System.Collections.Concurrent.ConcurrentBag<string>();
            for (int i = 1; i <= Math.Min(atOnce, scenarios.Count); i++)
            {
                string dir = Path.Combine(Output, "arbetskopior", i.ToString());
                SyncCopy(dir);
                freeDirs.Add(dir);
            }

            var slots = new SemaphoreSlim(freeDirs.Count);
            return scenarios.Select(async scenario =>
            {
                await slots.WaitAsync();
                freeDirs.TryTake(out string? dir);
                try     { return await Task.Run(() => RunOne(scenario, dir!)); }
                finally { freeDirs.Add(dir!); slots.Release(); }
            }).ToList();
        }

        private static Outcome RunOne(string scenario, string baseDir)
        {
            string name   = Path.GetFileNameWithoutExtension(scenario);
            string outDir = Path.Combine(Latest, name);
            DeleteIfExists(outDir);

            var start = new ProcessStartInfo(Path.Combine(baseDir, Path.GetFileName(Environment.ProcessPath!)))
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardErrorEncoding = System.Text.Encoding.UTF8,
            };
            foreach (string arg in new[] { "run", scenario, outDir }) start.ArgumentList.Add(arg);

            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEndAsync();   // läses hela tiden, annars kan processen fastna
            var errors = process.StandardError.ReadToEndAsync();

            if (!process.WaitForExit(TimeLimit))
            {
                process.Kill(entireProcessTree: true);   // bara den process vi själva startade
                process.WaitForExit();
                return new Outcome(name, outDir, $"stoppad efter {TimeLimit.TotalSeconds:0} s");
            }

            bool finished = process.ExitCode is 0 or 1 && IsComplete(outDir);
            string firstError = errors.Result.Split('\n').FirstOrDefault()?.Trim() ?? "";
            return new Outcome(name, outDir, finished ? null : $"slutkod {process.ExitCode}. {firstError}");
        }

        private static bool IsComplete(string dir)
            => File.Exists(Path.Combine(dir, PlayTestMain.TraceFile)) && File.Exists(Path.Combine(dir, PlayTestMain.ResultFile));

        // Gör arbetskopian lik PlayTests bin-mapp. Koden kopieras alltid, så att den är nybyggd.
        // Ljud och bilder är stora och kopieras bara om de ändrats. Inställningar och egna banor
        // kopieras aldrig; dem skapar varje körning själv.
        private static void SyncCopy(string target)
        {
            string source    = AppContext.BaseDirectory;
            string resources = "Resources" + Path.DirectorySeparatorChar;
            string[] writable =
            {
                Path.Combine("Resources", "Settings") + Path.DirectorySeparatorChar,
                Path.Combine("Resources", "Assets", "MapData", "UserMaps") + Path.DirectorySeparatorChar,
            };

            var wanted = Directory.GetFiles(source, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(source, f))
                .Where(f => !writable.Any(w => f.StartsWith(w, StringComparison.OrdinalIgnoreCase)))
                .ToHashSet();
            Directory.CreateDirectory(target);
            foreach (string old in Directory.GetFiles(target, "*", SearchOption.AllDirectories))
                if (!wanted.Contains(Path.GetRelativePath(target, old))) File.Delete(old);

            foreach (string file in wanted)
            {
                var from = new FileInfo(Path.Combine(source, file));
                var to   = new FileInfo(Path.Combine(target, file));
                bool unchanged = to.Exists && to.Length == from.Length && to.LastWriteTimeUtc == from.LastWriteTimeUtc;
                if (unchanged && file.StartsWith(resources, StringComparison.OrdinalIgnoreCase)) continue;
                Directory.CreateDirectory(to.DirectoryName!);
                from.CopyTo(to.FullName, overwrite: true);
            }
        }

        private static void CopyFiles(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (string file in Directory.GetFiles(from))
                File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }

        private static void DeleteIfExists(string dir)
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }

        // En rad per manus. Detaljer bara när något avviker.
        private static void Print(string status, string name, IEnumerable<string> details)
        {
            Console.WriteLine($"{status,-13}{name}");
            foreach (string line in details) Console.WriteLine("             " + line);
        }

        // Projektets rot, letad uppåt från exen så att det går att starta var som helst.
        private static string FindRoot()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (Directory.Exists(Path.Combine(dir.FullName, "Tools", "PlayTest", "Scenarios")))
                    return dir.FullName;
            throw new DirectoryNotFoundException("Hittar inte Tools/PlayTest/Scenarios ovanför " + AppContext.BaseDirectory);
        }
    }
}
