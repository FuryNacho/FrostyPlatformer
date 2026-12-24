#nullable enable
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
    /// Vad som händer när en bana klaras, och begäran att ta bort redan plockad energi.
    /// </summary>
    [TestClass]
    public class StageProgressTests
    {
        private readonly FakeSettingsService _settings = new();
        private readonly StageProgress _progress;

        public StageProgressTests() => _progress = new StageProgress(_settings);

        [TestMethod]
        [DataRow(0, 3, 3, DisplayName = "första gången")]
        [DataRow(3, 3, 3, DisplayName = "samma bana igen")]
        [DataRow(7, 3, 7, DisplayName = "en tidigare bana")]
        public void Complete_NeverLowersStageCompleted_ButAlwaysMovesSpawn(int before, int stage, int after)
        {
            _settings.ActivePlayer.StageCompleted = before;

            _progress.Complete(stage);

            Assert.AreEqual(after, _settings.ActivePlayer.StageCompleted);
            Assert.AreEqual(stage, _settings.ActivePlayer.SpawnAtWorldMap);
        }

        [TestMethod]
        public void Complete_AfterNewGame_ChangesTheNewPlayer()
        {
            var old = _settings.ActivePlayer;
            _settings.ActivePlayer = new SaveSlot();

            _progress.Complete(2);

            Assert.AreEqual(2, _settings.ActivePlayer.StageCompleted);
            Assert.AreEqual(0, old.StageCompleted);
        }

        [TestMethod]
        [DataRow(7, 8, true,  DisplayName = "bana 8 första gången")]
        [DataRow(0, 8, true,  DisplayName = "bana 8 direkt")]
        [DataRow(8, 8, false, DisplayName = "bana 8 igen")]
        [DataRow(6, 7, false, DisplayName = "bana 7")]
        [DataRow(8, 9, false, DisplayName = "bana 9")]
        public void TakeEnergyCleanupRequest_OnlyAfterStageEightTheFirstTime(int before, int stage, bool expected)
        {
            _settings.ActivePlayer.StageCompleted = before;

            _progress.Complete(stage);

            Assert.AreEqual(expected, _progress.TakeEnergyCleanupRequest());
            Assert.IsFalse(_progress.TakeEnergyCleanupRequest(), "Begäran gäller bara en gång.");
        }

        [TestMethod]
        public void ClearEnergyCleanupRequest_ForgetsIt()
        {
            _progress.Complete(8);

            _progress.ClearEnergyCleanupRequest();

            Assert.IsFalse(_progress.TakeEnergyCleanupRequest());
        }

        [TestMethod]
        public void EnergyCleanupRequest_StaysWhenAnotherStageIsCompleted()
        {
            _progress.Complete(8);
            _progress.Complete(1);

            Assert.IsTrue(_progress.TakeEnergyCleanupRequest());
        }

        // ── Vad GameplayState gör med begäran ────────────────────────────────────

        [TestMethod]
        [DataRow(true,  true,  false, DisplayName = "plockad energi och en begäran: bort")]
        [DataRow(true,  false, true,  DisplayName = "plockad energi men ingen begäran: kvar")]
        [DataRow(false, true,  true,  DisplayName = "oplockad energi: kvar")]
        public void GameplayUpdate_RemovesCollectedEnergyOnlyOnRequest(bool collected, bool requested, bool stays)
        {
            var (state, context) = StartLevel();
            var energy = AddFarAwayEnergy(context, collected);
            if (requested) _progress.Complete(8);

            state.Update(context, 1f / 60f);

            Assert.AreEqual(stays, context.ActiveObjects.Contains(energy));
        }

        [TestMethod]
        public void GameplayEnter_ForgetsAnOldRequest()
        {
            _progress.Complete(8);

            StartLevel();

            Assert.IsFalse(_progress.TakeEnergyCleanupRequest());
        }

        private static DynamicItem AddFarAwayEnergy(GameContext context, bool collected)
        {
            const int id = 7;
            var energy = new DynamicItem(30f, 5f, new ItemEnergi(), new System.Random(1), id: id);
            context.ActiveObjects.Add(energy);
            if (collected) context.CollectedEnergiIds.Add(id);
            return energy;
        }

        private (GameplayState, GameContext) StartLevel()
        {
            var script = new FakeScriptSystem();
            var hero = new DynamicCreatureHero { Health = 50, px = 5f, py = 5f };
            var context = new GameContext
            {
                Player = hero,
                CurrentLevel = BuiltInMapTests.CreateMap(MapName.MapOne, new BuiltInMapTests.MapFileAssets(), script, _progress),
            };
            context.ActiveObjects.Add(hero);
            var state = new GameplayState(new GameServices(
                input: new FakeInputProvider(), camera: new CameraSystem(), tileRenderer: null!, renderContext: new FakeRenderContext(),
                stateManager: new GameStateManager(), audio: new FakeAudioSystem(), score: null!, script: script,
                settings: _settings, assets: null!, gameMaps: null!, userMaps: null!,
                dialog: new FakeDialogSystem(), worldMap: new FakeWorldMapSystem(),
                saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: null!,
                changeMap: null!, reset: null!, exitGame: null!, setScreenMode: null!,
                stageProgress: _progress, effectsRandom: new System.Random(1)));
            state.Enter(context);
            return (state, context);
        }
    }
}
