#nullable enable
using FrostyPlatformer.Global;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Minns när hoppknappen senast trycktes, så att ett tryck strax före landningen ger ett hopp.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Utbruten medhjälpare till GameplayState (SRP)
    ///
    /// MOTIVERING:
    /// Trycket får en ålder i sekunder, inte i bilder. Då är gränsen densamma vid alla bildhastigheter.
    ///
    /// ANVÄNDNING:
    /// GameplayState anropar Advance en gång per logiksteg (utom under vingflaxet), Press när knappen trycks och Forget när hjälten hoppar.
    /// Hur länge trycket minns bestäms bara av GameConstants.JumpBufferSeconds.
    /// </remarks>
    internal sealed class JumpBuffer
    {
        // Ett tryck exakt på gränsen räknas. Summan av bildtiderna blir aldrig helt exakt, så utan marginalen
        // skulle avrundningen avgöra. Den är större än avrundningen men mycket kortare än en bild.
        private const float RoundingMargin = 0.0001f;

        private float _secondsSincePress = float.PositiveInfinity;

        public bool HasRecentPress => _secondsSincePress <= GameConstants.JumpBufferSeconds + RoundingMargin;

        public void Press() => _secondsSincePress = 0f;

        public void Advance(float elapsed) => _secondsSincePress += elapsed;

        /// <summary>Trycket är använt eller ska inte gälla längre.</summary>
        public void Forget() => _secondsSincePress = float.PositiveInfinity;
    }
}
