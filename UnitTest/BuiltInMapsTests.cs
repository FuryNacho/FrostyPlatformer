#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// Att alla inbyggda banor finns under rätt namn och är ihopkopplade med resten av spelet.
    /// Vad som ligger på varje bana jämförs i <see cref="BuiltInMapTests"/>.
    /// </summary>
    [TestClass]
    public class BuiltInMapsTests
    {
        private readonly FakeSettingsService _settings = new();
        private readonly FakeScriptSystem _script = new();
        private readonly BuiltInMaps _maps;

        public BuiltInMapsTests()
            => _maps = new BuiltInMaps(new GameAssets(new ReadWrite()), new Random(1), _script, new StageProgress(_settings));

        [TestMethod]
        [DynamicData(nameof(MapNames))]
        public void Get_EveryName_GivesThatMap(string name)
        {
            var map = _maps.Get(name)!;

            Assert.IsNotNull(map);
            Assert.AreEqual(name, map.Name);
            Assert.AreSame(map, _maps.Get(name));
        }

        [TestMethod]
        [DataRow(MapName.MapOne, 1)]
        [DataRow(MapName.MapTwo, 2)]
        [DataRow(MapName.MapThree, 3)]
        [DataRow(MapName.MapFour, 4)]
        [DataRow(MapName.MapFive, 5)]
        [DataRow(MapName.MapSix, 6)]
        [DataRow(MapName.MapSeven, 7)]
        [DataRow(MapName.MapEight, 8)]
        public void Portal_CompletesItsOwnStage_AndQueuesOneMapChange(string name, int stage)
        {
            var map = _maps.Get(name)!;
            var objects = new List<DynamicGameObject>();
            map.PopulateDynamics(objects);

            map.OnInteraction(objects, objects.OfType<Teleport>().Single(), FrostyPlatformer.Enum.NATURE.WALK);

            Assert.AreEqual(stage, _settings.ActivePlayer.StageCompleted);
            Assert.AreEqual(MapName.WorldMap, _script.QueuedMapChanges.Single().MapName);
        }

        // MapNine är bara namnet på en nod på världskartan, ingen egen bana.
        [TestMethod]
        [DataRow(MapName.MapNine)]
        [DataRow("finns inte")]
        public void Get_UnknownName_IsNull(string name) => Assert.IsNull(_maps.Get(name));

        private static IEnumerable<object[]> MapNames()
            => typeof(MapName).GetFields().Select(field => (string)field.GetValue(null)!)
                .Where(name => name != MapName.MapNine).Select(name => new object[] { name });
    }
}
