#nullable enable
using System;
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
    /// Upplockningsljudet hörs för energi och portaler, inte när hjälten går igenom en varelse
    /// som för tillfället inte är solid.
    /// </summary>
    [TestClass]
    public class HeroPickupSoundTests
    {
        private const float X = 5f, Y = 11f;

        private readonly FakeAudioSystem     _audio   = new();
        private readonly GameContext         _context = new();
        private readonly DynamicCreatureHero _hero    = new() { px = X, py = Y, Health = 50, MaxHealth = 100 };
        private ObjectCollisions _collisions = null!;

        [TestInitialize]
        public void Setup()
        {
            _context.Player = _hero;
            _context.CurrentLevel = new Map();
            var services = new GameServices(
                input: new FakeInputProvider(), camera: new CameraSystem(), tileRenderer: null!, renderContext: new FakeRenderContext(),
                stateManager: new GameStateManager(), audio: _audio, score: null!, script: new FakeScriptSystem(),
                settings: new FakeSettingsService(), assets: null!, gameMaps: null!, userMaps: null!,
                dialog: new FakeDialogSystem(), worldMap: new FakeWorldMapSystem(),
                saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: null!,
                changeMap: null!, reset: null!, exitGame: null!, setScreenMode: null!,
                stageProgress: new StageProgress(new FakeSettingsService()), effectsRandom: new Random(1));
            var rng = new Random(1);
            var heroDamage = new HeroDamage(services, rng);
            _collisions = new ObjectCollisions(services, heroDamage, new BossFight(services, rng, heroDamage));
        }

        // ── Varelser: inget ljud ─────────────────────────────────────────────────

        [TestMethod]
        [DataRow(false, DisplayName = "istappen varnar")]
        [DataRow(true,  DisplayName = "istappens skärvor")]
        public void Icicle_IsSilent(bool shattered)
        {
            var icicle = new DynamicCreatureBossIcicle();
            if (shattered) icicle.Shatter();
            Assert.AreEqual(shattered ? BossIciclePhase.Shatter : BossIciclePhase.Warn, icicle.Phase);

            AssertSilent(icicle);
        }

        [TestMethod]
        [DataRow(GiantArmPhase.Rest)]
        [DataRow(GiantArmPhase.Telegraph)]
        [DataRow(GiantArmPhase.Recoiling)]
        public void GiantFist_IsSilent(GiantArmPhase phase)
        {
            var arm = new DynamicCreatureGiantArm();
            if (phase != GiantArmPhase.Rest) arm.TriggerSlam();
            if (phase == GiantArmPhase.Recoiling)
            {
                while (arm.Phase != GiantArmPhase.Stuck) arm.Update(0.05f, _hero);
                arm.RecoilNow();
            }
            Assert.AreEqual(phase, arm.Phase);

            AssertSilent(arm);
        }

        [TestMethod]
        public void GiantBody_IsSilent() => AssertSilent(new DynamicCreatureGiant());

        [TestMethod]
        public void SwarmCopyGlitchingOut_IsSilent()
        {
            var copy = new DynamicCreatureSwarmCopy();
            copy.BeginExit();

            AssertSilent(copy);
        }

        [TestMethod]
        [DataRow(typeof(DynamicCreatureEnemyPenguin))]
        [DataRow(typeof(DynamicCreatureEnemyWalrus))]
        [DataRow(typeof(DynamicCreatureEnemyFrost))]
        public void StompedEnemy_IsSilent(Type type)
        {
            var enemy = (Creature)Activator.CreateInstance(type)!;
            enemy.Health = 0;
            enemy.Redundant = true;

            AssertSilent(enemy);
        }

        // Hjälten hoppar in i en fiende underifrån: den knuffas undan och går att gå igenom en stund.
        [TestMethod]
        [DataRow(typeof(DynamicCreatureEnemyPenguin))]
        [DataRow(typeof(DynamicCreatureEnemyWalrus))]
        [DataRow(typeof(DynamicCreatureEnemyFrost))]
        public void KnockedAwayEnemy_IsSilent(Type type)
        {
            var enemy = (Creature)Activator.CreateInstance(type)!;
            enemy.KnockBack(0f, -1f, 0.3f);

            AssertSilent(enemy);
        }

        // ── Upplockningar och portaler: ljud som förut ───────────────────────────

        [TestMethod]
        public void Energy_IsHeard_AndTaken()
        {
            var energy = new DynamicItem(X, Y, new ItemEnergi(), new Random(1), id: 7);

            Touch(energy);

            CollectionAssert.AreEqual(new[] { SoundRef.PickUp }, _audio.PlayCalls);
            Assert.IsTrue(energy.Collected);
            CollectionAssert.AreEqual(new[] { 7 }, _context.CollectedEnergiIds.ToArray());
        }

        // Energi som just sprutat ut går inte att ta än, men hörs.
        [TestMethod]
        public void EnergyNotYetCollectable_IsHeard_AndStays()
        {
            var energy = new DynamicItem(X, Y, new ItemEnergi(), new Random(1), Collectable: 35);

            Touch(energy);

            CollectionAssert.AreEqual(new[] { SoundRef.PickUp }, _audio.PlayCalls);
            Assert.IsFalse(energy.Collected);
        }

        [TestMethod]
        public void Portal_IsHeard()
        {
            Touch(new Teleport(X, Y, MapName.WorldMap, 1f, 1f, new Random(1)));

            CollectionAssert.AreEqual(new[] { SoundRef.PickUp }, _audio.PlayCalls);
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────────

        private void Touch(DynamicGameObject other) => _collisions.HandleHeroPickup(_hero, other, _context, X);

        private void AssertSilent(DynamicGameObject other)
        {
            other.px = X;
            other.py = Y;

            Touch(other);

            Assert.AreEqual(0, _audio.PlayCalls.Count);
        }
    }
}
