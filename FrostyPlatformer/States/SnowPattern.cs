#nullable enable
using System;
using System.Collections.Generic;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Ett slumpat mönster av snöflingor, rad för rad.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Value Object
    ///
    /// MOTIVERING:
    /// Startskärmen och slutet har samma sorts snö. De flyttar mönstret nedåt och ritar det själva.
    ///
    /// ANVÄNDNING:
    /// Skapas av SplashState och EndState med GameServices.EffectsRandom. Ett slumptal dras för varje
    /// plats, rad för rad. Ändras antalet eller ordningen så ändras även portalernas flimmer och
    /// energi-regnet, för de drar ur samma serie.
    /// </remarks>
    internal sealed class SnowPattern
    {
        private const int Width = 254;

        // En plats får en flinga om talet, från 1 till 399, är under 10.
        private const int LowestNumber = 1;
        private const int NumberLimit  = 400;
        private const int FlakeBelow   = 10;

        private readonly List<int[]> _rows = new();

        public SnowPattern(Random random, int height)
        {
            for (int row = 0; row < height; row++) _rows.Add(CreateRow(random));
        }

        /// <summary>Flingornas x-värden på varje rad.</summary>
        public IReadOnlyList<int[]> Rows => _rows;

        private static int[] CreateRow(Random random)
        {
            var flakes = new List<int>();
            for (int x = 0; x < Width; x++)
                if (random.Next(LowestNumber, NumberLimit) < FlakeBelow) flakes.Add(x);
            return flakes.ToArray();
        }
    }
}
