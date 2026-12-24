#nullable enable
using System;
using System.Globalization;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global;
using FrostyPlatformer.Models;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// Typsnittet har bara tecknen FontFirstChar–FontLastChar, andra syns inte alls på skärmen.
    /// Testerna får fram texterna genom de riktiga lägena och kontrollerar varje tecken.
    /// </summary>
    [TestClass]
    public class FontCharacterTests
    {
        private const int   CreateRow = 3;   // "Create" i dialogen för en ny bana
        private const float Frame     = 1f / 60f;

        private readonly FakeRenderContext   _rc       = new();
        private readonly FakeInputProvider   _input    = new();
        private readonly FakeMapRepository   _maps     = new();
        private readonly FakeSettingsService _settings = new();
        private readonly GameContext         _context  = new() { ScreenWidth = 480, ScreenHeight = 270 };
        private readonly CultureInfo         _culture  = CultureInfo.CurrentCulture;
        private GameServices _services = null!;

        [TestInitialize]
        public void Setup()
            => _services = new GameServices(
                input: _input, camera: new CameraSystem(), tileRenderer: new TileMapRenderer(), renderContext: _rc,
                stateManager: new GameStateManager(), audio: new FakeAudioSystem(), score: null!,
                script: new FakeScriptSystem(), settings: _settings, assets: new FakeAssets(), gameMaps: null!,
                userMaps: _maps, dialog: new FakeDialogSystem(),
                worldMap: new FakeWorldMapSystem(), saveLoad: null!, parallax: new ParallaxSystem(),
                userMapScores: new FakeUserMapScoreRepository(), changeMap: (_, _, _) => { }, reset: null!, exitGame: null!,
                setScreenMode: null!, stageProgress: new StageProgress(_settings), effectsRandom: new Random(1));

        [TestCleanup]
        public void RestoreCulture() => CultureInfo.CurrentCulture = _culture;

        // ── Editorn ──────────────────────────────────────────────────────────────

        [TestMethod]
        public void Editor_NewMap_MessageIsInFont()
        {
            var editor = OpenEditor();
            Press(editor, down => _input.IsConfirmPressed = down);
            for (int i = 0; i < CreateRow; i++)
                Press(editor, down => _input.IsDownPressed = down);
            Press(editor, down => _input.IsConfirmPressed = down);

            AssertShownAndInFont(editor, "New map 'slot1' created");
        }

        [TestMethod]
        public void Editor_PreviewWithoutSpawn_MessageIsInFont()
        {
            var editor = OpenEditorWith(Map(hasSpawn: false, hasGoal: true));
            Press(editor, down => _input.IsEditorPreviewPlay = down);

            AssertShownAndInFont(editor, "Preview: no spawn");
        }

        [TestMethod]
        public void Editor_PreviewWithoutGoal_MessageIsInFont()
        {
            var editor = OpenEditorWith(Map(hasSpawn: true, hasGoal: false));
            Press(editor, down => _input.IsEditorPreviewPlay = down);

            AssertShownAndInFont(editor, "Preview: no goal");
        }

        [TestMethod]
        public void Editor_SaveWithoutSpawn_MessageIsInFont()
        {
            var editor = OpenEditorWith(Map(hasSpawn: false, hasGoal: true));
            Press(editor, down => _input.IsEditorSave = down);

            AssertShownAndInFont(editor, "No spawn set");
        }

        // ── My Maps ──────────────────────────────────────────────────────────────

        [TestMethod]
        [DataRow(false, true,  "Map has no spawn point")]
        [DataRow(true,  false, "Map has no goal")]
        public void MyMaps_UnfinishedMap_MessageIsInFont(bool hasSpawn, bool hasGoal, string expected)
        {
            _maps.AddMap("slot1", Map(hasSpawn, hasGoal));
            var state = new UserMapsState(_services);
            state.Enter(_context);
            _input.ButtonsHasGoneIdle = true;
            Press(state, down => _input.IsConfirmPressed = down);

            AssertShownAndInFont(state, expected);
        }

        // ── Sparplatserna ────────────────────────────────────────────────────────

        /// <summary>Datumet ska se likadant ut på alla datorer, oavsett vilket språk de är inställda på.</summary>
        [TestMethod]
        [DataRow("en-US")]
        [DataRow("sv-SE")]
        [DataRow("fr-FR")]
        [DataRow("de-DE")]
        [DataRow("ru-RU")]
        [DataRow("ja-JP")]
        [DataRow("th-TH")]
        public void SaveSlots_DateIsEnglishAndInFont(string culture)
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            _settings.SaveSlots.SlotOne   = UsedSlot(new DateTime(2026, 2, 3));
            _settings.SaveSlots.SlotTwo   = UsedSlot(new DateTime(2026, 3, 14));
            _settings.SaveSlots.SlotThree = UsedSlot(new DateTime(2026, 12, 25));
            _context.MenuNavigation = FrostyPlatformer.Enum.MenuState.Load;
            var state = new SettingsState(_services);
            state.Enter(_context);
            state.Update(_context, Frame);

            AssertShownAndInFont(state, "1 03 Feb 26 4");
            AssertShownAndInFont(state, "2 14 Mar 26 4");
            AssertShownAndInFont(state, "3 25 Dec 26 4");
        }

        // ── Hjälpmetoder ─────────────────────────────────────────────────────────

        private EditorState OpenEditor()
        {
            var editor = new EditorState(_services);
            editor.Enter(_context);
            return editor;
        }

        /// <summary>Öppnar editorn och laddar banan från den första platsen.</summary>
        private EditorState OpenEditorWith(LevelObj map)
        {
            _maps.AddMap("slot1", map);
            var editor = OpenEditor();
            Press(editor, down => _input.IsConfirmPressed = down);
            return editor;
        }

        private void Press(IGameState state, Action<bool> key)
        {
            key(true);
            state.Update(_context, Frame);
            key(false);
        }

        private void AssertShownAndInFont(IGameState state, string expected)
        {
            _rc.DrawnTexts.Clear();
            state.Draw(_rc, _context);
            string[] texts = _rc.DrawnTexts.Select(drawn => drawn.Text).ToArray();

            foreach (string text in texts)
            {
                string missing = string.Concat(text.Where(c => c < GameConstants.FontFirstChar || c > GameConstants.FontLastChar));
                Assert.AreEqual("", missing, $"Tecken som inte finns i typsnittet i \"{text}\"");
            }
            Assert.IsTrue(texts.Any(text => text.Contains(expected)), $"\"{expected}\" ritades inte. Ritat: {string.Join(" | ", texts)}");
        }

        private static SaveSlot UsedSlot(DateTime date) => new() { IsUsed = true, DateTime = date, StageCompleted = 4 };

        private static LevelObj Map(bool hasSpawn, bool hasGoal)
        {
            const int Size = 20;
            var map = new LevelObj
            {
                Width = Size, Height = Size, TileIndex = new int[Size * Size], AttributeIndex = new int[Size * Size],
                SpawnX = hasSpawn ? 1 : -1, SpawnY = hasSpawn ? 1 : -1,
            };
            if (hasGoal) map.Objects.Add(new PlacedObject { ObjectType = "Goal", TileX = 5, TileY = 5 });
            return map;
        }
    }
}
