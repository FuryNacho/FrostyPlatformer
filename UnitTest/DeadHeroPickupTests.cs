#nullable enable
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Items;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// En hjälte som fått sin dödliga träff får inte plocka upp energi i samma logiksteg.
    /// Kör det riktiga GameplayState.Update.
    /// </summary>
    [TestClass]
    public class DeadHeroPickupTests
    {
        private const int   FloorRow = 13;
        private const float OnFloor  = FloorRow - 1f;

        // Går fienden först står hjälten kvar på HeroX, går hjälten först knuffas han till WalrusX - 1.
        // Energin ligger så att hjälten rör den i båda fallen.
        private const float WalrusX = 10f;
        private const float HeroX   = 10.4f;
        private const float EnergyX = 9.75f;

        private readonly FakeAudioSystem  _audio   = new();
        private readonly GameStateManager _states  = new();
        private readonly GameContext      _context = new();
        private readonly DynamicCreatureHero _hero = new() { px = HeroX, py = OnFloor, MaxHealth = 100 };

        private static DynamicCreatureEnemyWalrus Walrus() => new() { px = WalrusX, py = OnFloor };

        private static DynamicItem Energy(float x, int id)
            => new(x, OnFloor, new ItemEnergi(), new Random(1), id: id);

        // Valrossen skadar 2. Från 1 liv krävs två energier för att hamna över noll igen.
        [TestMethod]
        [DataRow(60,  true)]
        [DataRow(60,  false)]
        [DataRow(144, true)]
        [DataRow(144, false)]
        public void FatalHit_ThenEnergyInTheSameStep_HeroDies(int fps, bool enemyStepsFirst)
        {
            var walrus = Walrus();
            var first  = Energy(EnergyX, 1);
            var second = Energy(EnergyX, 2);
            Start(health: 1, enemyStepsFirst ? new DynamicGameObject[] { walrus, _hero, first, second }
                                             : new DynamicGameObject[] { _hero, walrus, first, second });

            Step(fps);

            Assert.IsTrue(_hero.Health < 1, $"Liv: {_hero.Health}");
            Assert.AreEqual(0, _context.CollectedEnergiIds.Count);
            Assert.IsFalse(first.Collected || second.Collected, "Energin ska ligga kvar.");
            CollectionAssert.DoesNotContain(_audio.PlayCalls, FrostyPlatformer.Global.GlobalNamespace.SoundRef.PickUp);

            Step(fps);   // döden upptäcks
            Step(fps);   // lägesbytet verkställs
            Assert.IsInstanceOfType(_states.Current, typeof(GameOverState));
        }

        [TestMethod]
        [DataRow(60,  true)]
        [DataRow(60,  false)]
        [DataRow(144, true)]
        [DataRow(144, false)]
        public void HarmlessHit_ThenEnergyInTheSameStep_CountsTheEnergy(int fps, bool enemyStepsFirst)
        {
            var walrus = Walrus();
            var energy = Energy(EnergyX, 1);
            Start(health: 50, enemyStepsFirst ? new DynamicGameObject[] { walrus, _hero, energy }
                                              : new DynamicGameObject[] { _hero, walrus, energy });

            Step(fps);

            Assert.IsTrue(_hero.Health is 48 or 49, $"Skada 2 eller 3 och en energi. Liv: {_hero.Health}");
            Assert.IsTrue(energy.Collected);
            CollectionAssert.AreEqual(new[] { 1 }, _context.CollectedEnergiIds.ToArray());
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        public void EnergyTakenBeforeTheFatalHit_Counts(int fps)
        {
            var energy = Energy(HeroX, 1);
            Start(health: 1, _hero, energy, Walrus());

            Step(fps);

            Assert.IsTrue(energy.Collected);
            CollectionAssert.AreEqual(new[] { 1 }, _context.CollectedEnergiIds.ToArray());
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        public void OneHealth_PicksUpEnergyAsUsual(int fps)
        {
            var energy = Energy(HeroX, 1);
            Start(health: 1, _hero, energy);

            Step(fps);

            Assert.AreEqual(2, _hero.Health);
            CollectionAssert.AreEqual(new[] { 1 }, _context.CollectedEnergiIds.ToArray());
            CollectionAssert.Contains(_audio.PlayCalls, FrostyPlatformer.Global.GlobalNamespace.SoundRef.PickUp);
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────────

        private void Start(int health, params DynamicGameObject[] objects)
        {
            const int width = 40, height = 16;
            var map = new Map();
            map.Create(new CreateObj
            {
                name = "testbana",
                levelObj = new LevelObj
                {
                    Width = width, Height = height, TileIndex = new int[width * height],
                    AttributeIndex = Enumerable.Range(0, width * height)
                        .Select(i => i / width >= FloorRow ? 1 : 0).ToArray(),
                },
            });

            _hero.Health = health;
            _context.Player = _hero;
            _context.CurrentLevel = map;
            _context.ActiveObjects.Clear();
            _context.ActiveObjects.AddRange(objects);

            var services = new GameServices(
                input: new FakeInputProvider { IsIdle = true }, camera: new CameraSystem(), tileRenderer: null!,
                renderContext: new FakeRenderContext(), stateManager: _states, audio: _audio, score: null!,
                script: new FakeScriptSystem(), settings: new FakeSettingsService(), assets: new BuiltInMapTests.MapFileAssets(), gameMaps: null!,
                userMaps: null!, dialog: new FakeDialogSystem(), worldMap: new FakeWorldMapSystem(),
                saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: null!,
                changeMap: null!, reset: null!, exitGame: null!, setScreenMode: null!,
                stageProgress: new StageProgress(new FakeSettingsService()), effectsRandom: new Random(1));
            _states.SetInitial(new GameplayState(services), _context);
        }

        private void Step(int fps) => _states.Update(_context, 1f / fps);
    }
}
