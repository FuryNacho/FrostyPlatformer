#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace PlayTest
{
    /// <summary>En rad i manuset, uppdelad i ord. Raden sparas för tydliga felmeddelanden.</summary>
    internal sealed record Step(int Line, string Command, string[] Args)
    {
        public int   Int(int i)   => int.Parse(Args[i], CultureInfo.InvariantCulture);
        public float Float(int i) => float.Parse(Args[i], CultureInfo.InvariantCulture);
        public override string ToString() => $"rad {Line}: {Command} {string.Join(' ', Args)}";
    }

    /// <summary>
    /// Ett manus för en provkörning, läst från en textfil. Kommandona beskrivs i README.md.
    /// seed, fps, usermaps, settings, worldmapeditor och start är inställningar för hela körningen; resten körs uppifrån och ned.
    /// </summary>
    internal sealed class Scenario
    {
        public string     Name  { get; }
        public int        Seed  { get; } = 1;
        public int        Fps   { get; } = 60;
        public Step?      Start { get; }
        /// <summary>Mapp med egna banor som läggs in före körningen. Null = inga egna banor.</summary>
        public string?    UserMaps { get; }
        /// <summary>Mapp med sparfiler som läggs in före körningen. Null = nya, tomma inställningar.</summary>
        public string?    Settings { get; }
        /// <summary>Sant om editorn ska kunna redigera världskartan (DevConfig.WorldMapEditor).</summary>
        public bool       WorldMapEditor { get; }
        public List<Step> Steps { get; } = new();

        public Scenario(string path)
        {
            Name = Path.GetFileNameWithoutExtension(path);
            string[] lines = File.ReadAllLines(path);

            for (int i = 0; i < lines.Length; i++)
            {
                string[] words = lines[i].Split('#')[0].Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (words.Length == 0) continue;

                var step = new Step(i + 1, words[0].ToLowerInvariant(), words[1..]);
                switch (step.Command)
                {
                    case "seed":  Seed  = step.Int(0); break;
                    case "fps":   Fps   = step.Int(0); break;
                    case "start": Start = step;        break;
                    case "usermaps": UserMaps = DataDir(path, step.Args[0]); break;
                    case "settings": Settings = DataDir(path, step.Args[0]); break;
                    case "worldmapeditor": WorldMapEditor = step.Args[0] == "on"; break;
                    default:      Steps.Add(step);     break;
                }
            }
        }

        private static string DataDir(string scenarioPath, string name)
            => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(scenarioPath))!, "..", "Data", name);
    }
}
