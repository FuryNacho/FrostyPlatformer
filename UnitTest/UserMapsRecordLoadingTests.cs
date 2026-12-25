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
    /// Varje GetRecord läser scores.json från disken. Här testas också att en bana som inte går att läsa ger ett meddelande.
    /// </summary>
    [TestClass]
    public class UserMapsRecordLoadingTests
    {
        private const int MapCount = 8;

        private readonly FakeRenderContext          _rc      = new();
        private readonly FakeUserMapScoreRepository _scores  = new();
        private readonly FakeMapRepository          _maps    = new();
        private readonly FakeInputProvider          _input   = new();
        private readonly GameContext                _context = new();
        private GameServices  _services = null!;
        private UserMapsState _state    = null!;

        [TestInitialize]
        public void Setup()
        {
            for (int i = 1; i <= MapCount; i++)
                _maps.AddMap($"slot{i}", new LevelObj());

            _services = new GameServices(
                input: _input, camera: new CameraSystem(), tileRenderer: null!, renderContext: _rc,
                stateManager: new GameStateManager(), audio: new FakeAudioSystem(), score: null!,
                script: new FakeScriptSystem(), settings: new FakeSettingsService(), assets: null!,
                userMaps: _maps, dialog: new FakeDialogSystem(),
                worldMap: new FakeWorldMapSystem(), saveLoad: null!, parallax: new ParallaxSystem(),
                userMapScores: _scores, changeMap: (_, _, _) => { }, reset: null!, exitGame: null!,
                setScreenMode: null!, stageProgress: new StageProgress(new FakeSettingsService()), effectsRandom: new Random(1));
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

        [TestMethod]
        public void StartMap_CannotBeRead_SaysSoAndStaysInTheList()
        {
            _maps.AddMap("slot1", null!);
            _state.Enter(_context);
            CollectionAssert.DoesNotContain(DrawnTexts(), "Could not load 'slot1'");

            _input.ButtonsHasGoneIdle = _input.IsConfirmPressed = true;
            _state.Update(_context, 0.016f);

            CollectionAssert.Contains(DrawnTexts(), "Could not load 'slot1'");
            CollectionAssert.Contains(DrawnTexts(), "My Maps");
        }

        private string[] DrawnTexts()
        {
            _rc.DrawnTexts.Clear();
            _state.Draw(_rc, _context);
            return _rc.DrawnTexts.Select(t => t.Text).ToArray();
        }
    }
}
