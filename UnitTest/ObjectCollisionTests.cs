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
using Actions = FrostyPlatformer.Enum.Actions;

namespace UnitTest
{
    /// <summary>
    /// Vad som händer när två objekt möts på en bana, och när en fiende går in i en vägg.
    /// Testerna går genom ObjectCollisions, HeroDamage och GameplayState utifrån, så att de
    /// inte bryr sig om hur koden inuti tar reda på vad objektet gör.
    /// </summary>
    [TestClass]
    public class ObjectCollisionTests
    {
        private const float Frame = 1f / 60f;

        private readonly FakeAudioSystem _audio = new();
        private readonly DynamicCreatureHero _hero = new() { Health = 50, px = 20f, py = 12f };
        private GameContext _context = null!;
        private GameServices _services = null!;
        private HeroDamage _heroDamage = null!;
        private ObjectCollisions _collisions = null!;

        [TestInitialize]
        public void Setup()
        {
            _context = new GameContext { Player = _hero };
            _services = new GameServices(
                input: new FakeInputProvider(), camera: new CameraSystem(), tileRenderer: null!, renderContext: new FakeRenderContext(),
                stateManager: new GameStateManager(), audio: _audio, score: null!, script: new FakeScriptSystem(),
                settings: new FakeSettingsService(), assets: null!, gameMaps: null!, userMaps: null!,
                dialog: new FakeDialogSystem(), worldMap: new FakeWorldMapSystem(),
                saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: null!,
                changeMap: null!, reset: null!, exitGame: null!, setScreenMode: null!,
                stageProgress: new StageProgress(new FakeSettingsService()), effectsRandom: new Random(1));
            var rng = new Random(1);
            _heroDamage = new HeroDamage(_services, rng);
            _collisions = new ObjectCollisions(_services, _heroDamage, new BossFight(_services, rng, _heroDamage));
        }

        // ── Istapp mot jättens näve ──────────────────────────────────────────────

        [TestMethod]
        [DataRow(true,  DisplayName = "istappen rör sig")]
        [DataRow(false, DisplayName = "näven rör sig")]
        public void IcicleMeetsFist_IcicleShattersWhereItIs_FistIsUntouched(bool icicleMoves)
        {
            var icicle = FallingIcicle(5f, 9.5f);
            var fist = DroppingFist(5f, 10f);
            var before = Snapshot(fist);

            var (x, y, jump) = icicleMoves ? Collide(icicle, fist, 5f, 9.7f) : Collide(fist, icicle, 5f, 9.9f);

            Assert.AreEqual(BossIciclePhase.Shatter, icicle.Phase);
            CollectionAssert.AreEqual(before, Snapshot(fist));
            Assert.AreEqual((5f, icicleMoves ? 9.7f : 9.9f, false), (x, y, jump), "Ingen av dem ska knuffas undan.");
            Assert.AreEqual(0, _audio.PlayCalls.Count);
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void IcicleBesideFist_KeepsFalling(bool icicleMoves)
        {
            var icicle = FallingIcicle(5f, 9.5f);
            var fist = DroppingFist(7f, 10f);

            _ = icicleMoves ? Collide(icicle, fist, 5f, 9.7f) : Collide(fist, icicle, 7f, 9.9f);

            Assert.AreEqual(BossIciclePhase.Fall, icicle.Phase);
        }

        // ── Hjälten landar på något ──────────────────────────────────────────────

        [TestMethod]
        public void HeroLandsOnIcicle_IsHurt_AndDoesNotBounce()
        {
            var icicle = FallingIcicle(5f, 11f);

            var (_, y, jump) = LandOn(_hero, icicle);

            Assert.IsTrue(_hero.Health < 50);
            Assert.AreEqual(3f, _hero.vy, "Ingen studs.");
            Assert.AreEqual(10f, y);
            Assert.IsFalse(jump);
            Assert.AreEqual(BossIciclePhase.Shatter, icicle.Phase);
            CollectionAssert.AreEqual(new[] { SoundRef.DamageHero }, _audio.PlayCalls);
        }

        [TestMethod]
        [DataRow(typeof(DynamicCreatureEnemyPenguin))]
        [DataRow(typeof(DynamicCreatureEnemyWalrus))]
        [DataRow(typeof(DynamicCreatureEnemyFrost))]
        [DataRow(typeof(DynamicCreatureSwarmCopy))]
        public void HeroLandsOnEnemy_StompsItAndBounces(Type type)
        {
            var enemy = At(type, 5f, 11f);

            var (_, _, jump) = LandOn(_hero, enemy);

            Assert.AreEqual(50, _hero.Health);
            Assert.AreEqual(-5.5f, _hero.vy);
            Assert.IsTrue(jump);
            Assert.IsTrue(enemy.Redundant);
            CollectionAssert.AreEqual(new[] { SoundRef.Damage }, _audio.PlayCalls);
        }

        // ── En fiende landar på en annan ─────────────────────────────────────────

        [TestMethod]
        public void SwarmCopyLandsOnSwarmCopy_UpperOneHopsOff()
        {
            var upper = At(typeof(DynamicCreatureSwarmCopy), 5.2f, 10f);
            var lower = At(typeof(DynamicCreatureSwarmCopy), 5f, 11f);
            var before = Snapshot(lower);

            LandOn(upper, lower);

            Assert.IsTrue(upper.vy < 0f && upper.vx > 0f, $"vx={upper.vx} vy={upper.vy}");
            CollectionAssert.AreEqual(before, Snapshot(lower));
        }

        [TestMethod]
        [DataRow(typeof(DynamicCreatureSwarmCopy), typeof(DynamicCreatureEnemyPenguin))]
        [DataRow(typeof(DynamicCreatureEnemyPenguin), typeof(DynamicCreatureSwarmCopy))]
        [DataRow(typeof(DynamicCreatureEnemyWalrus), typeof(DynamicCreatureEnemyWalrus))]
        public void OtherEnemyLandsOnEnemy_StaysOnTop(Type upperType, Type lowerType)
        {
            var upper = At(upperType, 5.2f, 10f);

            var (_, y, _) = LandOn(upper, At(lowerType, 5f, 11f));

            Assert.AreEqual((0f, 3f, 10f), (upper.vx, upper.vy, y));
        }

        // ── Två fiender går in i varandra ────────────────────────────────────────

        [TestMethod]
        [DataRow(typeof(DynamicCreatureEnemyWalrus),   true)]
        [DataRow(typeof(DynamicCreatureEnemyFrost),    true)]
        [DataRow(typeof(DynamicCreatureEnemyPenguin),  false)]
        [DataRow(typeof(DynamicCreatureSwarmCopy),     false)]
        [DataRow(typeof(DynamicCreatureMirrorScarlet), false)]
        public void EnemyWalksIntoEnemy_OnlyWalrusAndFrostTurn(Type type, bool turns)
        {
            foreach (bool left in new[] { true, false })
            {
                var enemy = WalkInto(type, new DynamicCreatureEnemyPenguin(), left);

                var before = left ? (Actions.Left, -1f) : (Actions.Right, 1f);
                var turned = left ? (Actions.Right, 2f) : (Actions.Left, -2f);
                Assert.AreEqual(turns ? turned : before, (enemy.Patrol, enemy.vx), $"åt vänster: {left}");
            }
        }

        [TestMethod]
        [DataRow(typeof(DynamicCreatureEnemyWalrus))]
        [DataRow(typeof(DynamicCreatureEnemyFrost))]
        public void PatrollingEnemyWalksIntoHeroOrWind_DoesNotTurn(Type type)
        {
            foreach (Creature friendly in new Creature[] { _hero, new DynamicCreatureEnemyWind() })
            {
                var enemy = WalkInto(type, friendly, left: true);

                Assert.AreEqual((Actions.Left, -1f), (enemy.Patrol, enemy.vx), friendly.Name);
            }
        }

        // ── Den som skadar hjälten ───────────────────────────────────────────────

        // Går igenom alla sorter i spelet: en ny klass ska inte reagera om den inte läggs till här.
        [TestMethod]
        [DynamicData(nameof(AllCreatureTypes))]
        public void DamageHero_OnlyBossPartsReact(Type type)
        {
            var assailant = ReadyToHit(type);
            _hero.px = 5f; _hero.py = 10f;
            var before = Snapshot(assailant);

            _heroDamage.DamageHero(assailant, _hero);

            switch (assailant)
            {
                case DynamicCreatureMirrorScarlet:
                case DynamicCreatureSwarmCopy:        Assert.AreEqual(-4f, assailant.vy, "Ska studsa undan."); break;
                case DynamicCreatureBossIcicle icicle: Assert.AreEqual(BossIciclePhase.Shatter, icicle.Phase); break;
                case DynamicCreatureGiantArm fist:     Assert.AreEqual(GiantArmPhase.Recoiling, fist.Phase); break;
                default: CollectionAssert.AreEqual(before, Snapshot(assailant), "Ska inte bry sig."); break;
            }
            Assert.IsTrue(_hero.SolidVsDynamic);
        }

        [TestMethod]
        [DynamicData(nameof(AllCreatureTypes))]
        public void DamageHero_SomeoneElseIsHit_NobodyReacts(Type type)
        {
            var assailant = ReadyToHit(type);
            var before = Snapshot(assailant);

            _heroDamage.DamageHero(assailant, new DynamicCreatureEnemyWind { px = 5f, py = 10f });

            CollectionAssert.AreEqual(before, Snapshot(assailant));
        }

        [TestMethod]
        [DynamicData(nameof(AllCreatureTypes))]
        public void DamageHero_HeroCannotBeHurtRightNow_NobodyReacts(Type type)
        {
            var assailant = ReadyToHit(type);
            var before = Snapshot(assailant);
            _hero.IsAttackable = false;

            _heroDamage.DamageHero(assailant, _hero);

            CollectionAssert.AreEqual(before, Snapshot(assailant));
        }

        // ── Fiender mot en vägg (ruta 4, i luften) ───────────────────────────────

        // Frost mitt i ett hopp trycker på mot väggen: farten är alltid kvar. Åt vänster ställs den
        // ändå vid väggen, åt höger fortsätter den in i den. Skillnaden är gammal och ska vara kvar.
        [TestMethod]
        [DataRow(typeof(DynamicCreatureEnemyFrost),   -9f, 5f,   -9f)]
        [DataRow(typeof(DynamicCreatureEnemyFrost),    9f, 3.1f,  9f)]
        [DataRow(typeof(DynamicCreatureEnemyPenguin), -9f, 5f,    0f)]
        [DataRow(typeof(DynamicCreatureEnemyPenguin),  9f, 3f,    0f)]
        [DataRow(typeof(DynamicCreatureEnemyWind),    -9f, 5f,    0f)]
        [DataRow(typeof(DynamicCreatureEnemyWind),     9f, 3f,    0f)]
        [DataRow(typeof(DynamicCreatureEnemyWalrus),  -9f, 5.1f,  2f)]
        [DataRow(typeof(DynamicCreatureEnemyWalrus),   9f, 3f,   -2f)]
        public void EnemyFliesIntoWall(Type type, float vx, float expectedX, float expectedVx)
        {
            var state = StartLevelWithWall(column: 4);
            var enemy = At(type, vx < 0 ? 5.1f : 2.95f, 8f);
            enemy.vx = vx;
            enemy.StateTick = 5f;             // inga nya beslut under testet
            enemy.ToCor = 100;
            enemy.DoSpecialAction = enemy.HasJumped = true;
            _context.ActiveObjects.Add(enemy);

            state.Update(_context, Frame);

            Assert.AreEqual(expectedX, enemy.px, 0.0001f);
            Assert.AreEqual(expectedVx, enemy.vx);
        }

        // ── Hjälten går genom något som inte är solidt ───────────────────────────

        [TestMethod]
        public void HeroWalksThroughMirror_IsNotAPickup()
        {
            var mirror = At(typeof(DynamicCreatureMirrorScarlet), 5f, 10f);
            mirror.CoinId = 7;
            _hero.px = 5f; _hero.py = 10f;

            _collisions.HandleHeroPickup(_hero, mirror, _context, 5f);

            Assert.AreEqual(0, _audio.PlayCalls.Count);
            Assert.AreEqual(0, _context.CollectedEnergiIds.Count);
        }

        // Ingenting ritas mellan stegen, precis som när en lång bild delas i flera logiksteg.
        [TestMethod]
        public void HeroWalksIntoEnergy_GetsOneHealthOnce_AndTheIdIsRemembered()
        {
            var state = StartLevelWithWall(column: 30);
            _hero.px = 5f; _hero.py = 12f;
            var energy = new DynamicItem(5f, 12f, new ItemEnergi(), new Random(1), id: 7);
            _context.ActiveObjects.Add(energy);

            for (int i = 0; i < 10; i++) state.Update(_context, Frame);

            Assert.AreEqual(51, _hero.Health);
            Assert.IsTrue(energy.Collected);
            CollectionAssert.AreEqual(new[] { 7 }, _context.CollectedEnergiIds.ToArray());
            Assert.AreEqual(1, _audio.PlayCalls.Count(sound => sound == SoundRef.PickUp));
            CollectionAssert.DoesNotContain(_context.ActiveObjects, energy);
        }

        [TestMethod]
        public void TouchingTheSameEnergyTwice_GivesOneHealth()
        {
            var energy = new DynamicItem(5f, 12f, new ItemEnergi(), new Random(1), id: 7);

            energy.OnInteract(_hero);
            energy.OnInteract(_hero);

            Assert.AreEqual(51, _hero.Health);
        }

        [TestMethod]
        public void HeroWithFullHealth_StillTakesTheEnergy()
        {
            _hero.Health = _hero.MaxHealth;
            var energy = new DynamicItem(5f, 12f, new ItemEnergi(), new Random(1), id: 7);

            energy.OnInteract(_hero);

            Assert.AreEqual(_hero.MaxHealth, _hero.Health);
            Assert.IsTrue(energy.Collected);
        }

        [TestMethod]
        public void EnergyFromDamage_CannotBeTakenUntilTheProtectionIsOver()
        {
            var energy = new DynamicItem(5f, 12f, new ItemEnergi(), new Random(1), Collectable: 35);

            for (int i = 0; i < 30; i++) { energy.Update(Frame); energy.OnInteract(_hero); }
            Assert.AreEqual(50, _hero.Health);
            Assert.IsFalse(energy.Collected);

            for (int i = 0; i < 10; i++) { energy.Update(Frame); energy.OnInteract(_hero); }
            Assert.AreEqual(51, _hero.Health);
            Assert.IsTrue(energy.Collected);
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────────

        private static IEnumerable<object[]> AllCreatureTypes()
            => typeof(Creature).Assembly.GetTypes()
                .Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(Creature)))
                .OrderBy(t => t.Name).Select(t => new object[] { t });

        private static Creature At(Type type, float x, float y)
        {
            var creature = (Creature)Activator.CreateInstance(type)!;
            creature.px = x; creature.py = y;
            return creature;
        }

        private static DynamicCreatureBossIcicle FallingIcicle(float x, float y)
        {
            var icicle = new DynamicCreatureBossIcicle();
            icicle.Configure(x, groundMarkerY: 100f);
            icicle.Behaviour(1f);
            icicle.py = y;
            icicle.vy = 12f;
            Assert.AreEqual(BossIciclePhase.Fall, icicle.Phase);
            return icicle;
        }

        private static DynamicCreatureGiantArm DroppingFist(float x, float y)
        {
            var fist = new DynamicCreatureGiantArm();
            fist.TriggerSlam();
            fist.Behaviour(1f);
            fist.px = x; fist.py = y;
            fist.vy = 0.3f;
            Assert.AreEqual(GiantArmPhase.Dropping, fist.Phase);
            return fist;
        }

        // Snett ovanför hjälten och i det läge där objektet kan skada.
        private static Creature ReadyToHit(Type type)
        {
            if (type == typeof(DynamicCreatureBossIcicle)) return FallingIcicle(5.5f, 9.2f);
            if (type == typeof(DynamicCreatureGiantArm))   return DroppingFist(5.5f, 9.2f);
            return At(type, 5.5f, 9.2f);
        }

        private (float x, float y, bool jump) Collide(DynamicGameObject obj, DynamicGameObject other, float x, float y)
        {
            bool jump = _collisions.HandleDynamicCollision(obj, other, _context, ref x, ref y);
            return (x, y, jump);
        }

        // Ställer obj precis ovanpå other och låter det falla en bit till.
        private (float x, float y, bool jump) LandOn(Creature obj, Creature other)
        {
            if (obj.IsHero) obj.px = other.px;
            obj.py = other.py - 1f;
            obj.vy = 3f;
            return Collide(obj, other, obj.px, obj.py + 0.1f);
        }

        private Creature WalkInto(Type type, Creature other, bool left)
        {
            other.px = 5f; other.py = 10f;
            var enemy = At(type, left ? 6f : 4f, 10f);
            enemy.vx = left ? -1f : 1f;
            enemy.Patrol = left ? Actions.Left : Actions.Right;
            Collide(enemy, other, enemy.px + enemy.vx * 0.1f, enemy.py);
            return enemy;
        }

        private GameplayState StartLevelWithWall(int column)
        {
            const int width = 36, height = 16;
            var map = new Map();
            map.Create(new CreateObj
            {
                name = "testbana",
                levelObj = new LevelObj
                {
                    Width = width, Height = height, TileIndex = new int[width * height],
                    AttributeIndex = Enumerable.Range(0, width * height)
                        .Select(i => i % width == column || i / width >= 13 ? 1 : 0).ToArray(),
                },
            });
            _context.CurrentLevel = map;
            _context.ActiveObjects.Add(_hero);
            var state = new GameplayState(_services);
            state.Enter(_context);
            return state;
        }

        // Allt som syns utifrån på ett objekt, för att kunna visa att inget ändrades.
        private static List<string> Snapshot(DynamicGameObject obj)
            => obj.GetType().GetProperties()
                .Where(p => p.CanRead && !p.GetMethod!.IsStatic)
                .Select(p => $"{p.Name}={p.GetValue(obj)}").ToList();
    }
}
