#nullable enable
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Rendering;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// Gemensam grund för editorns tester: trycker på knappar och läser det som ritas och sparas.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Test Fixture (gemensam basklass)
    ///
    /// MOTIVERING:
    /// Testerna går bara genom Enter, Update och Draw. De känner inte till hur editorn är
    /// uppdelad inuti, så de ska gå att köra oförändrade när klassen delas i flera.
    ///
    /// ANVÄNDNING:
    /// Ärv klassen. OpenEditor ger listan med platser, OpenEditorWith en öppen bana.
    /// Skärmen är 480x270 som i spelet: kartan till vänster, paletten och panelen från MapAreaWidth.
    /// </remarks>
    public abstract class EditorTestBase
    {
        protected const float Frame        = 1f / 60f;
        protected const int   Tile         = 16;
        protected const int   ScreenWidth  = 480;
        protected const int   ScreenHeight = 270;
        protected const int   MapAreaWidth = 396;

        private protected readonly FakeRenderContext   Rc       = new();
        private protected readonly FakeInputProvider   Input    = new();
        private protected readonly FakeMapRepository   Maps     = new();
        private protected readonly FakeAudioSystem     Audio    = new();
        private protected readonly FakeSettingsService Settings = new() { EditorAudioOn = false };
        private protected readonly GameContext         Context  = new()
        {
            ScreenWidth = ScreenWidth, ScreenHeight = ScreenHeight, Player = new DynamicCreatureHero(),
        };
        private protected GameServices Services = null!;
        private protected EditorState  Editor   = null!;

        [TestInitialize]
        public void CreateServices()
        {
            Services = new GameServices(
                input: Input, camera: new CameraSystem(), tileRenderer: new TileMapRenderer(), renderContext: Rc,
                stateManager: new GameStateManager(), audio: Audio, score: null!,
                script: new FakeScriptSystem(), settings: Settings, assets: new NamedAssets(), gameMaps: null!,
                userMaps: Maps, dialog: new FakeDialogSystem(),
                worldMap: new FakeWorldMapSystem(), saveLoad: null!, parallax: new ParallaxSystem(),
                userMapScores: new FakeUserMapScoreRepository(), changeMap: (_, _, _) => { }, reset: null!, exitGame: null!,
                setScreenMode: null!, stageProgress: new StageProgress(Settings), effectsRandom: new Random(1));
            Services.StateManager.SetInitial(new EmptyState(), Context);
            Editor = new EditorState(Services);
        }

        [TestCleanup]
        public void ResetWorldMapEditor() => DevConfig.WorldMapEditor = false;

        // ── Öppna ────────────────────────────────────────────────────────────────

        /// <summary>Öppnar editorn. Listan med platser visas.</summary>
        protected void OpenEditor() => Editor.Enter(Context);

        /// <summary>Lägger banan på plats 1 och öppnar den.</summary>
        private protected LevelObj OpenEditorWith(LevelObj map)
        {
            Maps.AddMap("slot1", map);
            OpenEditor();
            Confirm();
            return map;
        }

        private protected LevelObj OpenEditorWith(int width, int height) => OpenEditorWith(Map(width, height));

        /// <summary>En tom bana med start på ruta 1,1.</summary>
        private protected static LevelObj Map(int width, int height) => new()
        {
            Width = width, Height = height, SpawnX = 1, SpawnY = 1,
            TileIndex = new int[width * height], AttributeIndex = new int[width * height],
        };

        // ── Knappar ──────────────────────────────────────────────────────────────

        protected void Step(int frames = 1)
        {
            for (int i = 0; i < frames; i++) Editor.Update(Context, Frame);
        }

        /// <summary>Knappen är nedtryckt i en bild.</summary>
        protected void Press(Action<bool> key)
        {
            key(true);
            Step();
            key(false);
        }

        protected void Confirm() => Press(down => Input.IsConfirmPressed = down);
        protected void Cancel()  => Press(down => Input.IsCancelPressed = down);
        protected void Up(int times = 1)    { for (int i = 0; i < times; i++) Press(down => Input.IsUpPressed = down); }
        protected void Down(int times = 1)  { for (int i = 0; i < times; i++) Press(down => Input.IsDownPressed = down); }
        protected void Left(int times = 1)  { for (int i = 0; i < times; i++) Press(down => Input.IsLeftPressed = down); }
        protected void Right(int times = 1) { for (int i = 0; i < times; i++) Press(down => Input.IsRightPressed = down); }
        protected void Save()     => Press(down => Input.IsEditorSave = down);
        protected void Load()     => Press(down => Input.IsEditorLoad = down);
        protected void Preview()  => Press(down => Input.IsEditorPreviewPlay = down);
        protected void ToggleUndo() => Press(down => Input.IsEditorUndoPressed = down);

        protected void MoveMouse(int x, int y) { Input.MouseX = x; Input.MouseY = y; }

        protected void Click(int x, int y)
        {
            MoveMouse(x, y);
            Press(down => Input.IsMouseLeftDown = Input.IsMouseLeftPressed = down);
        }

        protected void RightClick(int x, int y)
        {
            MoveMouse(x, y);
            Press(down => Input.IsMouseRightDown = Input.IsMouseRightPressed = down);
        }

        protected void ClickTile(int x, int y)      => Click(x * Tile + Tile / 2, y * Tile + Tile / 2);
        protected void RightClickTile(int x, int y) => RightClick(x * Tile + Tile / 2, y * Tile + Tile / 2);

        /// <summary>Klickar på en knapp i panelen. Den hittas på texten, som den ritas just nu.</summary>
        protected void ClickButton(string label)
        {
            Texts();
            var button = Rc.DrawnTexts.Single(t => t.Text == label && t.X >= MapAreaWidth);
            Click(button.X, button.Y);
        }

        // ── Läsa av ──────────────────────────────────────────────────────────────

        /// <summary>Ritar en bild och ger alla texter i den.</summary>
        protected string[] Texts()
        {
            Rc.Forget();
            Editor.Draw(Rc, Context);
            return Rc.DrawnTexts.Select(t => t.Text).ToArray();
        }

        /// <summary>Statusfältets fyra rader. Banans föremål har också texter, men aldrig så långt till vänster.</summary>
        protected string[] Status()
        {
            Texts();
            return Rc.DrawnTexts.Where(t => t.X == StatusX && t.Y < StatusBottom).Select(t => t.Text).ToArray();
        }
        private const int StatusX = 2, StatusBottom = 44;

        protected void AssertShown(string text)
            => Assert.IsTrue(Texts().Contains(text), $"\"{text}\" ritades inte. Ritat: {string.Join(" | ", Texts())}");

        protected void AssertNotShown(string text)
            => Assert.IsFalse(Texts().Contains(text), $"\"{text}\" ritades.");

        protected void AssertShownInMode(string mode) => StringAssert.StartsWith(Status()[0], $"[{mode}] ");

        /// <summary>Läget efter att väntande byte har gjorts, som i nästa bild i spelet.</summary>
        private protected IGameState NextState()
        {
            Input.IsWindowFocused = false;   // det nya läget ska bara öppnas, inte reagera på något
            Services.StateManager.Update(Context, Frame);
            Input.IsWindowFocused = true;
            return Services.StateManager.Current!;
        }

        protected void AssertStaysInEditor()
            => Assert.IsInstanceOfType(NextState(), typeof(EmptyState), "Editorn skulle inte lämnas.");

        /// <summary>Objekten som text, till exempel "Enemy Walrus 3,4".</summary>
        private protected static string Objects(LevelObj map)
            => string.Join("; ", map.Objects.Select(o => $"{o.ObjectType} {o.SubType} {o.TileX},{o.TileY}"));

        /// <summary>Står i lägeshanteraren innan editorn bytt till något annat.</summary>
        private sealed class EmptyState : IGameState
        {
            public void Enter(GameContext context) { }
            public void Update(GameContext context, float deltaTime) { }
            public void Draw(IRenderContext renderContext, GameContext context) { }
            public void Exit(GameContext context) { }
        }

        /// <summary>Ger namnet som sökväg, så att det syns vilken tilesheet editorn valde.</summary>
        private sealed class NamedAssets : IAssets
        {
            public string? GetSpritePath(string name) => name;
            public FrostyPlatformer.Models.Items.Item? GetItem(string name) => null;
            public LevelObj? GetMapData(string name) => null;
        }
    }
}
