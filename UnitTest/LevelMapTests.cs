#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Items;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// Inbyggda banor ur en banfil: det som bana 1 inte har (hal mark, boss, Frost), och att
    /// banan säger till när något saknas. De riktiga banorna jämförs i <see cref="BuiltInMapTests"/>.
    /// </summary>
    [TestClass]
    public class LevelMapTests
    {
        [TestMethod]
        public void Constructor_TakesValuesFromTheFile()
        {
            var level = CreateLevel();
            level.IsIcy = level.IsBossArena = true;
            level.TilesetSource = "tilesheetboss.tsx";

            var map = CreateMap(level);

            Assert.IsTrue(map.IsIcy);
            Assert.IsTrue(map.IsBossArena);
            Assert.AreEqual(SpriteRef.TileSheetBoss, map.SpritePath);
            Assert.IsNull(map.MapSeason, "Årstiden ska komma ur banans namn.");
        }

        [TestMethod]
        public void PopulateDynamics_Frost_GetsItsPatrol()
        {
            var frost = ObjectsOn(Place("Enemy", "Frost", o => { o.FromCor = 0; o.ToCor = 28; })).Single();

            Assert.IsInstanceOfType<DynamicCreatureEnemyFrost>(frost);
            Assert.AreEqual(0, frost.FromCor);
            Assert.AreEqual(28, frost.ToCor);
        }

        [TestMethod]
        public void PopulateDynamics_MirrorScarlet_KnowsHerArena()
        {
            var map = Place("Enemy", "MirrorScarlet");

            var scarlet = (DynamicCreatureMirrorScarlet)ObjectsOn(map).Single();

            Assert.AreSame(map, scarlet.Arena);
            Assert.AreEqual(1.5f, scarlet.px);
        }

        // ── När något saknas ─────────────────────────────────────────────────────

        [TestMethod]
        public void Constructor_NoFile_SaysWhichMap()
            => AssertBroken(() => CreateMap(null), "mapone", "saknas");

        [TestMethod]
        public void PopulateDynamics_EnergyWithoutCoinId_SaysWhatAndWhere()
            => AssertBroken(() => ObjectsOn(Place("Pickup", "Energy")), "mapone", "Pickup Energy", "1,2", "coinId");

        [TestMethod]
        public void PopulateDynamics_PortalWithoutTargetX_SaysSo()
            => AssertBroken(() => ObjectsOn(Place("Goal", "Goal", o => o.TargetY = 3)), "mapone", "targetX");

        [TestMethod]
        public void PopulateDynamics_PortalWithoutTargetY_SaysSo()
            => AssertBroken(() => ObjectsOn(Place("Goal", "Goal", o => o.TargetX = 2)), "mapone", "targetY");

        [TestMethod]
        public void PopulateDynamics_PortalWithoutStageNumber_SaysSo()
        {
            var level = CreateLevel(new PlacedObject { ObjectType = "Goal", TargetX = 2, TargetY = 3 });
            level.StageNumber = null;

            AssertBroken(() => ObjectsOn(CreateMap(level)), "mapone", "stageNumber");
        }

        [TestMethod]
        public void PopulateDynamics_FrostWithoutFromCor_SaysSo()
            => AssertBroken(() => ObjectsOn(Place("Enemy", "Frost", o => o.ToCor = 3)), "mapone", "fromCor");

        [TestMethod]
        public void PopulateDynamics_FrostWithoutToCor_SaysSo()
            => AssertBroken(() => ObjectsOn(Place("Enemy", "Frost", o => o.FromCor = 3)), "mapone", "toCor");

        [TestMethod]
        [DataRow("Enemy", "Banana")]
        [DataRow("Pickup", "Banana")]
        [DataRow("StopPoint", "mapone")]
        public void PopulateDynamics_UnknownObject_SaysWhatAndWhere(string type, string name)
            => AssertBroken(() => ObjectsOn(Place(type, name)), "mapone", $"{type} {name}", "1,2", "okänd");

        // ── Hjälpare ─────────────────────────────────────────────────────────────

        private static LevelMap Place(string type, string name, System.Action<PlacedObject>? change = null)
        {
            var obj = new PlacedObject { ObjectType = type, SubType = name, X = 1.5f, Y = 2f };
            change?.Invoke(obj);
            return CreateMap(CreateLevel(obj));
        }

        private static LevelObj CreateLevel(params PlacedObject[] objects) => new()
        {
            Width = 4, Height = 4, TileIndex = new int[16], AttributeIndex = new int[16],
            StageNumber = 1, Objects = objects.ToList(),
        };

        private static LevelMap CreateMap(LevelObj? level)
            => new(MapName.MapOne, new OneMapAssets(level), new EnemyFactory(), new ItemFactory(new Random(1)),
                new Random(1), new FakeScriptSystem(), new StageProgress(new FakeSettingsService()));

        private static List<DynamicGameObject> ObjectsOn(Map map)
        {
            var objects = new List<DynamicGameObject>();
            map.PopulateDynamics(objects);
            return objects;
        }

        private static void AssertBroken(System.Action action, params string[] expectedInMessage)
        {
            string message = Assert.ThrowsExactly<InvalidDataException>(action).Message;
            foreach (string text in expectedInMessage) StringAssert.Contains(message, text);
        }

        private sealed class OneMapAssets : IAssets
        {
            private readonly LevelObj? _level;
            public OneMapAssets(LevelObj? level) => _level = level;

            public string?   GetSpritePath(string name) => name;
            public Item?     GetItem(string name)       => new ItemEnergi();
            public LevelObj? GetMapData(string name)    => _level;
        }
    }
}
