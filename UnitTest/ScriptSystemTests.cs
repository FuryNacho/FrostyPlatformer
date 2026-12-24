#nullable enable
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Systems;

namespace UnitTest
{
    /// <summary>
    /// Kommandoköns takt, bild för bild. Körs en bild för sent eller för tidigt byter spelet bana på fel bild.
    /// </summary>
    [TestClass]
    public class ScriptSystemTests
    {
        private const string Nothing = "-";

        private readonly List<string> _changes = new();
        private readonly ScriptSystem _script;

        public ScriptSystemTests() => _script = new ScriptSystem((mapName, _, _) => _changes.Add(mapName));

        [TestMethod]
        public void Tick_EmptyQueue_NothingHappens()
            => CollectionAssert.AreEqual(new[] { Nothing, Nothing }, Tick(2));

        [TestMethod]
        public void QueueMapChange_WaitsForNextTick_AndHappensOnce()
        {
            Queue("a");
            Assert.AreEqual(0, _changes.Count, "Banan får inte bytas mitt i bilden.");

            CollectionAssert.AreEqual(new[] { "a", Nothing, Nothing }, Tick(3));
        }

        [TestMethod]
        public void QueueMapChange_Twice_SecondWaitsWhileFirstIsRemoved()
        {
            Queue("a");
            Queue("b");

            CollectionAssert.AreEqual(new[] { "a", Nothing, "b", Nothing, Nothing }, Tick(5));
        }

        [TestMethod]
        public void QueueMapChange_RightAfterTheFirstRan_StillWaitsOneExtraTick()
        {
            Queue("a");
            Tick(1);
            Queue("b");

            CollectionAssert.AreEqual(new[] { Nothing, "b", Nothing }, Tick(3));
        }

        [TestMethod]
        public void QueueMapChange_WhenQueueIsEmptyAgain_RunsAtNextTick()
        {
            Queue("a");
            Tick(2);
            Queue("b");

            CollectionAssert.AreEqual(new[] { "b", Nothing }, Tick(2));
        }

        [TestMethod]
        public void CompleteCurrentCommand_BeforeItRan_SkipsIt()
        {
            Queue("a");
            Queue("b");
            _script.CompleteCurrentCommand();

            CollectionAssert.AreEqual(new[] { Nothing, "b", Nothing }, Tick(3));
        }

        [TestMethod]
        public void CompleteCurrentCommand_EmptyQueue_DoesNotAffectNextCommand()
        {
            _script.CompleteCurrentCommand();
            Queue("a");

            CollectionAssert.AreEqual(new[] { "a", Nothing }, Tick(2));
        }

        [TestMethod]
        public void Tick_PassesOnMapAndPosition()
        {
            (string, float, float)? change = null;
            var script = new ScriptSystem((mapName, x, y) => change = (mapName, x, y));

            script.QueueMapChange("mapone", 2f, 3.5f);
            script.Tick();

            Assert.AreEqual(("mapone", 2f, 3.5f), change);
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────────

        private void Queue(string mapName) => _script.QueueMapChange(mapName, 0f, 0f);

        // Vilken bana varje bild bytte till.
        private string[] Tick(int frames) => Enumerable.Range(0, frames).Select(_ => TickOnce()).ToArray();

        private string TickOnce()
        {
            int before = _changes.Count;
            _script.Tick();
            return _changes.Count == before ? Nothing : string.Join("+", _changes.Skip(before));
        }
    }
}
