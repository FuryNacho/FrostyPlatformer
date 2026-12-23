#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Xna.Framework.Input;

namespace PlayTest
{
    /// <summary>En rad i manuset, uppdelad i ord. Raden sparas för tydliga felmeddelanden.</summary>
    internal sealed record Step(int Line, string Command, string[] Args)
    {
        public int   Int(int i)   => int.Parse(Args[i], CultureInfo.InvariantCulture);
        public float Float(int i) => float.Parse(Args[i], CultureInfo.InvariantCulture);
        public Keys[] Keys(int i) => Args[i].Split('+').Select(k => Enum.Parse<Keys>(k, ignoreCase: true)).ToArray();
        public override string ToString() => $"rad {Line}: {Command} {string.Join(' ', Args)}";
    }

    /// <summary>
    /// Ett manus för en provkörning, läst från en textfil. Kommandona beskrivs i README.md.
    /// seed, fps och start är inställningar för hela körningen; resten körs uppifrån och ned.
    /// </summary>
    internal sealed class Scenario
    {
        public string     Name  { get; }
        public int        Seed  { get; } = 1;
        public int        Fps   { get; } = 60;
        public Step?      Start { get; }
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
                    default:      Steps.Add(step);     break;
                }
            }
        }
    }
}
