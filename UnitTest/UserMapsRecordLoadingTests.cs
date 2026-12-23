#nullable enable
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Models;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// My Maps ska hämta rekorden när listan öppnas, inte varje gång den ritas.
    /// Varje GetRecord läser scores.json från disken.
    /// </summary>
    [TestClass]
    public class UserMapsRecordLoadingTests
    {
        private const int MapCount = 8;

        private readonly FakeRenderContext          _rc      = new();
        private readonly FakeUserMapScoreRepository _scores  = new();
        private readonly GameContext                _context = new();
        private GameServices  _services = null!;
        private UserMapsState _state    = null!;

        [TestInitialize]
        public void Setup()
        {
            var maps = new FakeMapRepository();
            for (int i = 1; i <= MapCount; i++)
                maps.AddMap($"slot{i}", new LevelObj());

            _services = new GameServices(
                input: new FakeInputProvider(), camera: new CameraSystem(), tileRenderer: null!, renderContext: _rc,
                stateManager: new GameStateManager(), audio: new FakeAudioSystem(), score: null!,
                script: new FakeScriptSystem(), settings: new FakeSettingsService(), assets: null!, gameMaps: null!,
                userMaps: maps, dialog: new FakeDialogSystem(), quests: null!, items: null!,
                worldMap: new FakeWorldMapSystem(), saveLoad: null!, parallax: new ParallaxSystem(),
                userMapScores: _scores, changeMap: (_, _, _) => { }, reset: null!, exitGame: null!,
                setScreenMode: null!, checkAndClearSwitchedState: () => false, clearSwitchedState: () => { },
                triggerBossCheck: null!, getBossObjectX: null!);
            _state = new UserMapsState(_services);
        }

        [TestMethod]
        public void EnterAndSixtyDraws_ReadsEachRecordOnlyOnce()
        {
            _state.Enter(_context);
            int afterEnter = _scores.GetRecordCallCount;

            for (int i = 0; i < 60; i++)
                _state.Draw(_rc, _context);

            Assert.AreEqual(0, _scores.GetRecordCallCount - afterEnter, $"Draw ska inte hämta rekord. Totalt {_scores.GetRecordCallCount} anrop.");
            Assert.IsTrue(afterEnter <= MapCount, $"Enter hämtade {afterEnter} gånger.");
        }

        [TestMethod]
        public void Draw_ShowsTimeAndHandle_OrNoHighScore()
        {
            _scores.SaveRecord("slot2", "ACE", new TimeSpan(0, 1, 30));
            _state.Enter(_context);

            var texts = DrawnTexts();

            CollectionAssert.Contains(texts, "slot2   1:30.00   ACE");
            CollectionAssert.Contains(texts, "slot1   No high score set");
        }

        [TestMethod]
        public void Enter_Again_ShowsChangedAndClearedRecords()
        {
            _scores.SaveRecord("slot1", "OLD", new TimeSpan(0, 2, 0));
            _scores.SaveRecord("slot2", "ACE", new TimeSpan(0, 1, 30));
            _state.Enter(_context);

            _scores.SaveRecord("slot1", "NEW", new TimeSpan(0, 1, 0));
            _scores.DeleteRecord("slot2");
            _state.Enter(_context);
            var texts = DrawnTexts();

            CollectionAssert.Contains(texts, "slot1   1:00.00   NEW");
            CollectionAssert.Contains(texts, "slot2   No high score set");
        }

        private string[] DrawnTexts()
        {
            _rc.DrawnTexts.Clear();
            _state.Draw(_rc, _context);
            return _rc.DrawnTexts.Select(t => t.Text).ToArray();
        }
    }
}
