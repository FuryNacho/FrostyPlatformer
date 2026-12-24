#nullable enable
using System;
using System.Collections.Generic;

namespace FrostyPlatformer
{
    /// <summary>
    /// Enda stället där spelet skapar slumpgeneratorer. Normalt är slumpen äkta;
    /// efter <see cref="UseSeed"/> blir den likadan varje gång spelet körs.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Factory
    ///
    /// MOTIVERING:
    /// Automatisk provkörning (Tools/PlayTest) jämför två körningar bild för bild. Det går
    /// bara om slumpen kan låsas. Varje ägare får en egen serie, räknad från ägarens namn,
    /// så att en ny slumpkälla på ett ställe inte rubbar slumpen på alla andra.
    ///
    /// ANVÄNDNING:
    /// <c>private readonly Random _rng = GameRandom.Create(nameof(MinKlass));</c>
    /// UseSeed anropas bara av testverktyg, innan spelet skapas. Byt inte ägarnamnet vid
    /// omstrukturering — då ändras slumpserien och gamla facit slutar stämma.
    /// </remarks>
    public static class GameRandom
    {
        /// <summary>
        /// Serien för snön, portalernas flimmer och energi-regnets kast. De delar ETT Random-objekt, som
        /// Program skapar en gång. Texten är namnet på klassen som ägde slumpen förut. Den får aldrig
        /// ändras: serien räknas ur texten, och med en annan text slutar gamla facit att stämma.
        /// </summary>
        public const string EffectsSeries = "Aggregate";

        private static int? _seed;
        private static readonly Dictionary<string, int> _created = new();

        /// <summary>Låser slumpen för hela processen och börjar om alla serier.</summary>
        public static void UseSeed(int seed)
        {
            _seed = seed;
            _created.Clear();
        }

        /// <summary>Går tillbaka till äkta slump (standardläget).</summary>
        public static void UseRealRandomness()
        {
            _seed = null;
            _created.Clear();
        }

        /// <summary>Skapar en slumpgenerator åt <paramref name="owner"/>.</summary>
        public static Random Create(string owner)
        {
            if (_seed is not int seed) return new Random();

            _created.TryGetValue(owner, out int number);
            _created[owner] = number + 1;
            return new Random(StableHash($"{seed}/{owner}/{number}"));
        }

        // string.GetHashCode() ger nytt värde varje gång programmet startas, så den duger
        // inte här. Detta är FNV-1a, som alltid ger samma svar.
        private static int StableHash(string text)
        {
            uint hash = 2166136261;
            foreach (char c in text)
                hash = unchecked((hash ^ c) * 16777619);
            return unchecked((int)hash);
        }
    }
}
