#nullable enable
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
    /// Testerna går igenom alla namn i <see cref="MapName"/>, så att en ny bana syns här.
    /// </summary>
    [TestClass]
    public class IcyMapTests
    {
        private const float Frame = 1f / 60f;

        private static readonly string[] IcyMaps = { MapName.MapSeven, MapName.MapEight, MapName.MapTen };

        // ── Vad banan säger ──────────────────────────────────────────────────────

        [TestMethod]
        public void IsIcy_OnlyMapSevenEightAndTen()
        {
            var icy = BuiltInMapNames().Where(name => CreateMap(name).IsIcy).ToList();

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
        [DynamicData(nameof(PlayableMapNames))]
        public void HeroLetsGoOfButtons_SlidesOnlyOnIcyMaps(string mapName)
        {
            Assert.AreEqual(IcyMaps.Contains(mapName), HeroSlidesOn(CreateMap(mapName)));
        }

        [TestMethod]
        [DataRow("tilesheetwinter.tsx")]
        [DataRow("tilesheetspring.tsx")]
        public void HeroLetsGoOfButtons_StopsOnUserMap_EvenInWinter(string tileset)
        {
            Assert.IsFalse(HeroSlidesOn(CreateUserMap(tileset)));
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────────

        // MapNine är bara namnet på en nod på världskartan, ingen egen bana.
        private static IEnumerable<string> BuiltInMapNames()
            => typeof(MapName).GetFields().Select(field => (string)field.GetValue(null)!).Where(name => name != MapName.MapNine);

        // Världskartan spelas av WorldMapState, inte av GameplayState.
        private static IEnumerable<object[]> PlayableMapNames()
            => BuiltInMapNames().Where(name => name != MapName.WorldMap).Select(name => new object[] { name });

        private static Map CreateMap(string name) => BuiltInMapTests.CreateMap(name, new FlatMapAssets(),
            new FakeScriptSystem(), new StageProgress(new FakeSettingsService()));

        private static UserMap CreateUserMap(string tileset)
        {
            var level = MakeFlat(new LevelObj { TilesetSource = tileset });
            return new UserMap(level, "slot1", new FlatMapAssets(), new System.Random(1), new FakeScriptSystem());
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
            dialog: new FakeDialogSystem(), worldMap: new FakeWorldMapSystem(),
            saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: null!,
            changeMap: null!, reset: null!, exitGame: null!, setScreenMode: null!,
            stageProgress: new StageProgress(new FakeSettingsService()), effectsRandom: new System.Random(1));

        // Gör banan tom med golv på rad 13 och nedåt. Allt annat är kvar.
        private static LevelObj MakeFlat(LevelObj level)
        {
            const int width = 36, height = 16, floor = 13;
            level.Width = width;
            level.Height = height;
            level.TileIndex = new int[width * height];
            level.AttributeIndex = Enumerable.Range(0, width * height).Select(i => i / width >= floor ? 1 : 0).ToArray();
            return level;
        }

        // De riktiga banfilerna, men alla med samma platta golv, så att bara banans egna val skiljer.
        private sealed class FlatMapAssets : IAssets
        {
            private readonly BuiltInMapTests.MapFileAssets _files = new();

            public string?   GetSpritePath(string name) => null;
            public Item?     GetItem(string name)       => null;
            public LevelObj? GetMapData(string name)    => MakeFlat(_files.GetMapData(name)!);
        }
    }
}
