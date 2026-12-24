#nullable enable
using System.Collections.Generic;
using FrostyPlatformer.Systems;

namespace UnitTest.Fakes
{
    /// <summary>
    /// Teststubb för IScriptSystem. Minns vad som lades i kön, men kör det aldrig.
    /// </summary>
    public class FakeScriptSystem : IScriptSystem
    {
        public int TickCount { get; private set; }
        public int CompleteCommandCount { get; private set; }
        public List<(string MapName, float X, float Y)> QueuedMapChanges { get; } = new();

        public void QueueMapChange(string mapName, float x, float y) => QueuedMapChanges.Add((mapName, x, y));

        public void Tick() => TickCount++;

        public void CompleteCurrentCommand() => CompleteCommandCount++;
    }
}
