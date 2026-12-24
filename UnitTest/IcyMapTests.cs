#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Items;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// Vilka banor som är hala, och att hjälten verkligen glider på dem.
    /// Testerna går igenom alla banklasser i spelet, så att en ny bana syns här.
    /// </summary>
    [TestClass]
    public class IcyMapTests
    {
        private const float Frame = 1f / 60f;

        private static readonly Type[] IcyMaps = { typeof(MapSeven), typeof(MapEight), typeof(MapTen) };

        // ── Vad banan säger ──────────────────────────────────────────────────────

        [TestMethod]
        public void IsIcy_OnlyMapSevenEightAndTen()
        {
            var icy = BuiltInMapTypes().Where(t => CreateMap(t).IsIcy).ToList();

            CollectionAssert.AreEquivalent(IcyMaps, icy);
        }

        [TestMethod]
        public void IsIcy_UserMapWithWinterLook_IsFalse()
        {
            var map = CreateUserMap("tilesheetwinter.tsx");

            Assert.AreEqual(Season.Winter, map.MapSeason);
            Assert.IsFalse(map.IsIcy);
        }

        // ── Genom spelet: hjälten släpper knapparna i låg fart ───────────────────

        [TestMethod]
        [DynamicData(nameof(PlayableMapTypes))]
        public void HeroLetsGoOfButtons_SlidesOnlyOnIcyMaps(Type mapType)
        {
            Assert.AreEqual(IcyMaps.Contains(mapType), HeroSlidesOn(CreateMap(mapType)));
        }

        [TestMethod]
        [DataRow("tilesheetwinter.tsx")]
        [DataRow("tilesheetspring.tsx")]
        public void HeroLetsGoOfButtons_StopsOnUserMap_EvenInWinter(string tileset)
        {
            Assert.IsFalse(HeroSlidesOn(CreateUserMap(tileset)));
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────────

        private static IEnumerable<Type> BuiltInMapTypes()
            => typeof(Map).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(Map)) && t != typeof(UserMap));

        // Världskartan spelas av WorldMapState, inte av GameplayState.
        private static IEnumerable<object[]> PlayableMapTypes()
            => BuiltInMapTypes().Where(t => t != typeof(WorldMap)).Select(t => new object[] { t });

        private static Map CreateMap(Type type)
            => (Map)Activator.CreateInstance(type, new FlatMapAssets(), new EnemyFactory(), new ItemFactory())!;

        private static UserMap CreateUserMap(string tileset)
        {
            var level = FlatLevel();
            level.TilesetSource = tileset;
            return new UserMap(level, "slot1", new FlatMapAssets());
        }

        private static bool HeroSlidesOn(Map map)
        {
            var hero = new DynamicCreatureHero { px = 10f, py = 12f };
            var context = new GameContext { Player = hero, CurrentLevel = map };
            context.ActiveObjects.Add(hero);
            var state = new GameplayState(CreateServices());
            state.Enter(context);
            for (int i = 0; i < 5; i++) state.Update(context, Frame);
            Assert.IsTrue(hero.Grounded, "Hjälten ska stå på marken.");

            hero.vx = 1f;
            state.Update(context, Frame);
            return hero.vx > 0f;
        }

        private static GameServices CreateServices() => new(
            input: new FakeInputProvider(), camera: new CameraSystem(), tileRenderer: null!, renderContext: new FakeRenderContext(),
            stateManager: new GameStateManager(), audio: new FakeAudioSystem(), score: null!, script: new FakeScriptSystem(),
            settings: new FakeSettingsService(), assets: null!, gameMaps: null!, userMaps: null!,
            dialog: new FakeDialogSystem(), quests: null!, items: null!, worldMap: new FakeWorldMapSystem(),
            saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: null!,
            changeMap: null!, reset: null!, exitGame: null!, setScreenMode: null!,
            checkAndClearSwitchedState: () => false, clearSwitchedState: () => { });

        // Tom bana med golv på rad 13 och nedåt.
        private static LevelObj FlatLevel()
        {
            const int width = 36, height = 16, floor = 13;
            return new LevelObj
            {
                Width = width, Height = height, TileIndex = new int[width * height],
                AttributeIndex = Enumerable.Range(0, width * height).Select(i => i / width >= floor ? 1 : 0).ToArray(),
            };
        }

        // Ger alla banor samma platta golv, så att bara banans egna val skiljer.
        private sealed class FlatMapAssets : IAssets
        {
            public string?   GetSpritePath(string name) => null;
            public Item?     GetItem(string name)       => null;
            public LevelObj? GetMapData(string name)    => FlatLevel();
        }
    }
}
