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
    /// Snön, portalerna och energi-regnet ska dra ur samma slump, den i GameServices.EffectsRandom.
    /// Varje test räknar vilka tal som dras: får någon en egen slump blir listan tom.
    /// </summary>
    [TestClass]
    public class EffectsRandomTests
    {
        private const float Frame = 1f / 60f;
        private const int SnowWidth = 254;
        private const int SnowPatterns = 2;   // en långsam och en snabb

        // Kastet åt sidan och uppåt, och portalens tre prickar när den ritas på pixel (24, 40).
        private static readonly (int, int)[] Throw = { (-5, 5), (-14, -3) };
        private static readonly (int, int)[] Flicker = { (19, 29), (35, 45), (19, 29), (35, 45), (19, 29), (35, 45) };

        private readonly RecordingRandom _random = new();
        private readonly FakeInputProvider _input = new() { IsIdle = true };
        private readonly FakeMapRepository _userMaps = new();
        private readonly GameServices _services;
        private readonly GameContext _context = new() { Player = new DynamicCreatureHero { Health = 50 }, RightToAccessPodium = false };

        public EffectsRandomTests() => _services = new GameServices(
            input: _input, camera: new CameraSystem(), tileRenderer: new TileMapRenderer(), renderContext: new FakeRenderContext(),
            stateManager: new GameStateManager(), audio: new FakeAudioSystem(), score: null!, script: new FakeScriptSystem(),
            settings: new FakeSettingsService(), assets: new FakeAssets(), gameMaps: null!, userMaps: _userMaps,
            dialog: new FakeDialogSystem(), worldMap: new FakeWorldMapSystem(),
            saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: new FakeUserMapScoreRepository(),
            changeMap: null!, reset: null!, exitGame: null!, setScreenMode: null!,
            stageProgress: new StageProgress(new FakeSettingsService()), effectsRandom: _random);

        // ── Portaler ─────────────────────────────────────────────────────────────

        [TestMethod]
        public void Portal_OnBuiltInMap_FlickersWithTheSharedRandom()
        {
            var level = LevelWithGoal();
            level.StageNumber = 1;
            level.Objects[0].TargetX = level.Objects[0].TargetY = 0f;
            var map = new LevelMap(MapName.MapOne, new OneMapAssets(level), new EnemyFactory(), new ItemFactory(_random),
                _random, new FakeScriptSystem(), new StageProgress(new FakeSettingsService()));
            map.PopulateDynamics(_context.ActiveObjects);

            AssertPortalUsesSharedRandom();
        }

        [TestMethod]
        public void Portal_StartedFromMyMaps_FlickersWithTheSharedRandom()
        {
            _userMaps.AddMap("slot1", LevelWithGoal());
            var state = new UserMapsState(_services);
            state.Enter(_context);
            state.Update(_context, Frame);        // knapparna är släppta
            _input.IsConfirmPressed = true;
            state.Update(_context, Frame);

            AssertPortalUsesSharedRandom();
        }

        [TestMethod]
        public void Portal_StartedFromTheEditor_FlickersWithTheSharedRandom()
        {
            _userMaps.AddMap("slot1", LevelWithGoal());
            var editor = new EditorState(_services);
            editor.Enter(_context);
            _input.IsConfirmPressed = true;       // öppnar slot1
            editor.Update(_context, Frame);
            _input.IsConfirmPressed = false;
            _input.IsEditorPreviewPlay = true;
            editor.Update(_context, Frame);

            AssertPortalUsesSharedRandom();
        }

        // ── Energi ───────────────────────────────────────────────────────────────

        [TestMethod]
        public void EnergyRain_IsThrownWithTheSharedRandom_OnceForEachPiece()
        {
            var ownRandom = new Random(1);
            var damage = new HeroDamage(_services, ownRandom);
            damage.DamageHero(new DynamicCreatureEnemyWalrus { DamageGiven = 10 }, _context.Player!);
            damage.Update(_context);
            var pieces = _context.ActiveObjects.OfType<DynamicItem>().ToList();
            Assert.IsTrue(pieces.Count > 1);
            Assert.AreEqual(0, _random.Draws.Count, "Skadan ska räknas ut med spelomgångens egen slump.");

            foreach (var piece in pieces) { piece.Update(Frame); piece.Update(Frame); }

            CollectionAssert.AreEqual(pieces.SelectMany(_ => Throw).ToArray(), _random.Draws);
        }

        [TestMethod]
        public void ItemFactory_PassesOnItsRandom()
        {
            var piece = new ItemFactory(_random).Create(ItemType.Energi, 0f, 0f, new FakeAssets(), collectable: 35);

            piece.Update(Frame);

            CollectionAssert.AreEqual(Throw, _random.Draws);
        }

        [TestMethod]
        public void EnergyLyingOnTheMap_DrawsNothing()
        {
            new ItemFactory(_random).Create(ItemType.Energi, 0f, 0f, new FakeAssets(), id: 1).Update(Frame);

            Assert.AreEqual(0, _random.Draws.Count);
        }

        // ── Snön ─────────────────────────────────────────────────────────────────

        [TestMethod]
        public void SplashSnow_UsesTheSharedRandom_OnlyTheFirstFrame()
            => AssertSnow(new SplashState(_services), height: 59);

        [TestMethod]
        public void EndSnow_UsesTheSharedRandom_OnlyTheFirstFrame()
        {
            _context.ScreenHeight = 224;

            AssertSnow(new EndState(_services), height: 216);
        }

        private void AssertSnow(IGameState state, int height)
        {
            state.Enter(_context);
            state.Update(_context, Frame);
            state.Update(_context, Frame);

            Assert.AreEqual(SnowPatterns * height * SnowWidth, _random.Draws.Count);
            Assert.IsTrue(_random.Draws.All(draw => draw == (1, 400)));
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────────

        private void AssertPortalUsesSharedRandom()
        {
            var portal = _context.ActiveObjects.OfType<Teleport>().Single();
            Assert.AreEqual(0, _random.Draws.Count, "Inget ska dras innan portalen ritas.");

            portal.DrawSelf(new FakeRenderContext(), 0f, 0f);

            CollectionAssert.AreEqual(Flicker, _random.Draws);
        }

        private static LevelObj LevelWithGoal() => new()
        {
            Width = 4, Height = 4, TileIndex = new int[16], AttributeIndex = new int[16],
            SpawnX = 0, SpawnY = 0,
            Objects = { new PlacedObject { ObjectType = PlacedObjectNames.Goal, X = 1f, Y = 2f, TileX = 1, TileY = 2 } },
        };

        private sealed class RecordingRandom : Random
        {
            public List<(int, int)> Draws { get; } = new();

            public override int Next(int minValue, int maxValue)
            {
                Draws.Add((minValue, maxValue));
                return base.Next(minValue, maxValue);
            }
        }

        private sealed class OneMapAssets : IAssets
        {
            private readonly LevelObj _level;
            public OneMapAssets(LevelObj level) => _level = level;

            public string?   GetSpritePath(string name) => null;
            public Item?     GetItem(string name)       => null;
            public LevelObj? GetMapData(string name)    => _level;
        }
    }
}
