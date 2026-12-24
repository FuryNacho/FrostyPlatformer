#nullable enable
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// Krockar på världskartan. Provspelningarna går bara mellan noderna och når aldrig en vägg,
    /// så testerna ställer hjälten intill väggen och det riktiga WorldMapState får flytta hjälten ett steg.
    /// </summary>
    [TestClass]
    public class WorldMapCollisionTests
    {
        private const float Step = 0.1f;   // med farten 3 blir ett steg 0.3 rutor

        private readonly GameContext _context = new() { Player = new DynamicCreatureHero() };
        private WorldMapState _state = null!;

        [TestInitialize]
        public void Setup()
        {
            var services = new GameServices(
                input: new FakeInputProvider(), camera: new CameraSystem(), tileRenderer: null!, renderContext: new FakeRenderContext(),
                stateManager: new GameStateManager(), audio: new FakeAudioSystem(), score: null!, script: new FakeScriptSystem(),
                settings: new FakeSettingsService(), assets: null!, gameMaps: null!, userMaps: null!,
                dialog: new FakeDialogSystem(), quests: null!, items: null!, worldMap: new FakeWorldMapSystem(),
                saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: null!,
                changeMap: null!, reset: null!, exitGame: null!, setScreenMode: null!,
                checkAndClearSwitchedState: () => false, clearSwitchedState: () => { });
            _state = new WorldMapState(services);
        }

        // ── Vägg på ruta (10, 10) ────────────────────────────────────────────────

        [TestMethod]
        [DataRow(11.1f, 10f,   -3f,  0f, 11f,   10f, false, DisplayName = "vänster")]
        [DataRow(11.1f, 9.5f,  -3f,  0f, 11f,  9.5f, false, DisplayName = "vänster, bara fötterna träffar")]
        [DataRow(8.9f,  10f,    3f,  0f,  9f,   10f, false, DisplayName = "höger")]
        [DataRow(8.9f,  9.5f,   3f,  0f,  9f,  9.5f, false, DisplayName = "höger, bara fötterna träffar")]
        [DataRow(10f,   11.1f,  0f, -3f, 10f,   11f, false, DisplayName = "uppåt")]
        [DataRow(9.5f,  11.1f,  0f, -3f, 9.5f,  11f, false, DisplayName = "uppåt, bara högra hörnet träffar")]
        [DataRow(10f,   8.9f,   0f,  3f, 10f,    9f, true,  DisplayName = "nedåt")]
        [DataRow(9.5f,  8.9f,   0f,  3f, 9.5f,   9f, true,  DisplayName = "nedåt, bara högra hörnet träffar")]
        public void Update_HeroMovesIntoWall_StopsBesideIt(
            float x, float y, float vx, float vy, float expectedX, float expectedY, bool grounded)
        {
            LoadMap((10, 10));

            var hero = MoveHero(x, y, vx, vy);

            Assert.AreEqual(expectedX, hero.px);
            Assert.AreEqual(expectedY, hero.py);
            Assert.AreEqual(0f, hero.vx);
            Assert.AreEqual(0f, hero.vy);
            Assert.AreEqual(grounded, hero.Grounded);
        }

        [TestMethod]
        [DataRow(-3f, 0f)]
        [DataRow(3f, 0f)]
        [DataRow(0f, -3f)]
        [DataRow(0f, 3f)]
        public void Update_NoWall_HeroKeepsSpeed(float vx, float vy)
        {
            LoadMap();

            var hero = MoveHero(5.5f, 5.5f, vx, vy);

            Assert.AreEqual(5.5f + vx * Step, hero.px);
            Assert.AreEqual(5.5f + vy * Step, hero.py);
            Assert.AreEqual(vx, hero.vx);
            Assert.AreEqual(vy, hero.vy);
            Assert.IsFalse(hero.Grounded);
        }

        /// <summary>
        /// Därför har världskartan kvar sin egen vågräta uträkning: långt in i en vägg åt vänster
        /// hamnar hjälten utanför väggen, men kvar i den med CollisionSystem.
        /// </summary>
        [TestMethod]
        public void Update_HeroDeepInWallToTheLeft_DiffersFromCollisionSystem()
        {
            LoadMap((10, 10));
            const float x = 10.35f, vx = -3f;   // ett steg till 10.05

            var hero = MoveHero(x, 10f, vx, 0f);
            var (sharedX, _) = CollisionSystem.ResolveHorizontal(
                10f, x + vx * Step, vx, GameConstants.CollisionBorderPrecision, _context.CurrentLevel!);

            Assert.AreEqual(11f, hero.px);
            Assert.AreEqual(10f, sharedX);
        }

        [TestMethod]
        public void Update_VerticalMovement_SameAsCollisionSystemEverywhere()
        {
            LoadMap((4, 4), (5, 4), (8, 7), (2, 9), (11, 10));
            int compared = 0, hits = 0;

            for (float x = 0f; x < 14f; x += 0.13f)
                for (float y = 0f; y < 14f; y += 0.17f)
                    foreach (float vy in new[] { -3f, 3f })
                    {
                        var (expectedY, ceiling, grounded) = CollisionSystem.ResolveVertical(
                            x, y + vy * Step, vy, _context.CurrentLevel!);

                        var hero = MoveHero(x, y, 0f, vy);
                        if (hero.px != x) continue;   // stod i en vägg och knuffades åt sidan först

                        string where = $"x={x} y={y} vy={vy}";
                        Assert.AreEqual(expectedY, hero.py, where);
                        Assert.AreEqual(ceiling || grounded ? 0f : vy, hero.vy, where);
                        Assert.AreEqual(grounded, hero.Grounded, where);
                        compared++;
                        if (ceiling || grounded) hits++;
                    }

            Assert.IsTrue(compared > 10000 && hits > 500, $"{compared} lägen, {hits} träffar");
        }

        // ── Andra objekt på ruta (10, 10) ────────────────────────────────────────

        [TestMethod]
        [DataRow(11.1f, 10.5f, -3f,  0f, 11f,   10.5f)]
        [DataRow(8.9f,  10.5f,  3f,  0f, 9f,    10.5f)]
        [DataRow(10.5f, 11.1f,  0f, -3f, 10.5f, 11f)]
        [DataRow(10.5f, 8.9f,   0f,  3f, 10.5f, 9f)]
        public void Update_HeroMovesIntoSolidObject_StopsBesideItButKeepsSpeed(
            float x, float y, float vx, float vy, float expectedX, float expectedY)
        {
            LoadMap();
            _context.ActiveObjects.Add(new Probe { SolidVsDynamic = true });

            var hero = MoveHero(x, y, vx, vy);

            Assert.AreEqual(expectedX, hero.px);
            Assert.AreEqual(expectedY, hero.py);
            Assert.AreEqual(vx, hero.vx);
            Assert.AreEqual(vy, hero.vy);
        }

        [TestMethod]
        [DataRow(11.1f, 10f,   -3f, 1, DisplayName = "går in i den")]
        [DataRow(11.5f, 10f,   -3f, 0, DisplayName = "når inte fram")]
        [DataRow(10f,   11f,    0f, 0, DisplayName = "står precis intill")]
        [DataRow(10f,   10.9f,  0f, 1, DisplayName = "står lite över kanten")]
        public void Update_HeroTouchesNonSolidObject_Interacts(float x, float y, float vx, int expected)
        {
            LoadMap();
            var probe = new Probe { SolidVsDynamic = false };
            _context.ActiveObjects.Add(probe);

            MoveHero(x, y, vx, 0.001f);   // liten fart nedåt, annars flyttas hjälten till startnoden

            Assert.AreEqual(expected, probe.Interactions);
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────────

        private sealed class Probe : DynamicGameObject
        {
            public int Interactions { get; private set; }
            public Probe() : base("probe") { px = 10f; py = 10f; }
            public override void OnInteract(DynamicGameObject? player = null) => Interactions++;
        }

        private void LoadMap(params (int X, int Y)[] walls)
        {
            const int size = 16;
            var solid = new int[size * size];
            foreach (var (x, y) in walls) solid[y * size + x] = 1;

            var map = new Map();
            map.Create(new CreateObj
            {
                name = MapName.WorldMap,
                levelObj = new LevelObj { Width = size, Height = size, TileIndex = new int[size * size], AttributeIndex = solid },
            });
            _context.CurrentLevel = map;
            _context.ActiveObjects.Add(_context.Player!);
            _state.Enter(_context);
            _state.Update(_context, Step);   // första bilden ställer hjälten på startnoden
        }

        private DynamicGameObject MoveHero(float x, float y, float vx, float vy)
        {
            var hero = _context.Player!;
            hero.px = x; hero.py = y; hero.vx = vx; hero.vy = vy;
            _state.Update(_context, Step);
            return hero;
        }
    }
}
