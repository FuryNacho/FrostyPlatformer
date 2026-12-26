#nullable enable
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>About i huvudmenyn: versionen överst, sedan de som gjort spelet.</summary>
    [TestClass]
    public class AboutMenuTests
    {
        private const float Frame = 1f / 60f;

        private readonly FakeRenderContext _rc      = new();
        private readonly FakeInputProvider _input   = new() { ButtonsHasGoneIdle = true };
        private readonly GameContext       _context = new()
        {
            ScreenWidth = 480, ScreenHeight = 270, MenuNavigation = FrostyPlatformer.Enum.MenuState.StartMenu,
        };
        private MenuState _menu = null!;

        [TestInitialize]
        public void OpenMenu()
        {
            var settings = new FakeSettingsService();
            _menu = new MenuState(new GameServices(
                input: _input, camera: new CameraSystem(), tileRenderer: new TileMapRenderer(), renderContext: _rc,
                stateManager: new GameStateManager(), audio: new FakeAudioSystem(), score: null!,
                script: new FakeScriptSystem(), settings: settings, assets: new FakeAssets(),
                userMaps: new FakeMapRepository(), dialog: new FakeDialogSystem(),
                worldMap: new FakeWorldMapSystem(), saveLoad: null!, parallax: new ParallaxSystem(),
                userMapScores: new FakeUserMapScoreRepository(), changeMap: (_, _, _) => { }, reset: null!, exitGame: null!,
                setScreenMode: null!, stageProgress: new StageProgress(settings), effectsRandom: new Random(1)));
            _menu.Enter(_context);
        }

        [TestMethod]
        public void Version_HasThreeNumbers()
            => StringAssert.Matches(GameVersion.Text, new(@"^\d+\.\d+\.\d+$"));

        [TestMethod]
        public void About_ShowsVersionFirst_ThenTheNames()
        {
            OpenAbout();

            CollectionAssert.AreEqual(
                new[] { "About", "Version " + GameVersion.Text, "", "Developer:", "FuryNacho", "Music and Sound:", "Fiskifickorna", "", "Back" },
                Texts());
        }

        [TestMethod]
        public void About_FitsOnScreen()
        {
            OpenAbout();
            Texts();

            Assert.IsTrue(_rc.DrawnTexts.All(text => text.Y + GameConstants.FontCharHeight <= _context.ScreenHeight));
        }

        [TestMethod]
        public void About_Confirm_GoesBackToTheMenu()
        {
            OpenAbout();
            Press(down => _input.IsConfirmPressed = down);
            _menu.Update(_context, Frame);

            CollectionAssert.Contains(Texts(), "Start New Game");
        }

        private void OpenAbout()
        {
            _menu.Update(_context, Frame);
            int stepsDown = Array.IndexOf(Texts(), "About") - 1;   // rubriken ritas först, och första raden är redan vald
            for (int i = 0; i < stepsDown; i++) Press(down => _input.IsDownPressed = down);
            Press(down => _input.IsConfirmPressed = down);
            _menu.Update(_context, Frame);
        }

        private void Press(Action<bool> key)
        {
            _input.ButtonsHasGoneIdle = true;
            key(true);
            _menu.Update(_context, Frame);
            key(false);
            _input.ButtonsHasGoneIdle = true;
        }

        private string[] Texts()
        {
            _rc.DrawnTexts.Clear();
            _menu.Draw(_rc, _context);
            return _rc.DrawnTexts.Select(drawn => drawn.Text).ToArray();
        }
    }
}
