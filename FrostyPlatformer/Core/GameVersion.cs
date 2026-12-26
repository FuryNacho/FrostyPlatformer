#nullable enable
using System;

namespace FrostyPlatformer.Core
{
    /// <summary>
    /// Spelets version som text, till exempel "3.0.0".
    /// </summary>
    /// <remarks>
    /// MÖNSTER: En enda källa.
    ///
    /// MOTIVERING:
    /// Numret står bara i FrostyPlatformer.csproj (Version) och byggs in i programfilen.
    /// Det som visas är därför alltid den version som faktiskt körs.
    ///
    /// ANVÄNDNING:
    /// MenuState visar den under About. Ny version: ändra Version i projektfilen, inget annat.
    /// </remarks>
    internal static class GameVersion
    {
        private const int Parts = 3;   // .NET lägger till en fjärde siffra som spelet inte använder

        public static string Text { get; } =
            (typeof(GameVersion).Assembly.GetName().Version ?? new Version(0, 0, 0)).ToString(Parts);
    }
}
