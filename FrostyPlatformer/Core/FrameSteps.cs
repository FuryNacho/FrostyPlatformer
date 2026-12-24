#nullable enable
using System;

namespace FrostyPlatformer.Core
{
    /// <summary>
    /// Delar en bilds tid i lika stora logiksteg, så att inget steg blir för långt för fysiken.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Value Object (Program räknar ut ett nytt för varje bild)
    ///
    /// MOTIVERING:
    /// Ju längre steg, desto lägre hopp. Banorna kräver 2 rutor, och under cirka 29 steg per sekund når hjälten inte dit.
    /// En långsam dator räknar därför spelet flera gånger per bild. En bild som är kort nog får ett enda steg med
    /// exakt sin egen tid, så vid 45 bilder per sekund och uppåt märks klassen inte alls.
    ///
    /// ANVÄNDNING:
    /// Program.Update skapar den av bildens tid och kör GameStateManager.Update Count gånger med Elapsed.
    /// Före varje steg flyttas spelklockan fram med ClockTime. Bildens tid måste ha ett tak, annars blir stegen hur många som helst.
    /// </remarks>
    internal readonly struct FrameSteps
    {
        /// <summary>
        /// Längsta steget i sekunder. Hoppet blir då minst 2,059 rutor. En skärm på 60 Hz som går lite ojämnt
        /// (16–18 ms per bild) ligger långt under, så där delas ingen bild.
        /// </summary>
        public const float LongestStep = 1f / 45f;

        private readonly TimeSpan _frameTime;

        /// <summary>Antal logiksteg i bilden, alltid minst ett.</summary>
        public int Count { get; }

        /// <summary>Tiden för varje steg i sekunder.</summary>
        public float Elapsed { get; }

        public FrameSteps(float frameElapsed)
        {
            _frameTime = TimeSpan.FromSeconds(frameElapsed);
            Count      = frameElapsed <= LongestStep ? 1 : (int)MathF.Ceiling(frameElapsed / LongestStep);
            Elapsed    = Count == 1 ? frameElapsed : frameElapsed / Count;
        }

        /// <summary>
        /// Hur långt spelklockan ska gå i ett steg (det första är 0). Alla steg tillsammans blir exakt bildens tid,
        /// även när den inte går jämnt upp.
        /// </summary>
        public TimeSpan ClockTime(int step) => ClockAfter(step + 1) - ClockAfter(step);

        private TimeSpan ClockAfter(int steps) => TimeSpan.FromTicks(_frameTime.Ticks * steps / Count);
    }
}
