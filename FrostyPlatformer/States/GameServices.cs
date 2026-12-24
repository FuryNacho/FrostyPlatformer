#nullable enable
using System;
using FrostyPlatformer.Rendering;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Samlar alla infrastrukturtjänster som ett spelläge behöver och injiceras
    /// i varje state-konstruktor för att undvika att skicka sju parametrar separat.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Service Locator (Parameter Object)
    ///
    /// MOTIVERING:
    /// Utan den här klassen skulle varje state-konstruktor behöva 7+ parametrar
    /// (IInputProvider, ICameraSystem, IRenderContext, GameStateManager, tre callbacks).
    /// GameServices paketerar dem och gör konstruktorsignaturer läsbara.
    /// Den är ett rent databärande objekt — ingen logik läggs här.
    ///
    /// ANVÄNDNING:
    /// Skapas en gång i Program.cs (Composition Root). Skickas till varje state
    /// via konstruktorn. Callbacks (ChangeMap, Reset) pekar på metoder
    /// i Program.cs och fångar dess privata fält via closure.
    /// </remarks>
    public class GameServices
    {
        /// <summary>Abstraherat tangentbords- och gamepad-input.</summary>
        public IInputProvider Input { get; }

        /// <summary>Kameraberäkning för scroll-kartor.</summary>
        public ICameraSystem Camera { get; }

        /// <summary>Tile-renderare för kartvisning.</summary>
        public ITileMapRenderer TileRenderer { get; }

        /// <summary>Motor-agnostisk renderingskontekst för all grafik.</summary>
        public IRenderContext RenderContext { get; }

        /// <summary>Statemaskinen — används av states för att göra övergångar.</summary>
        public GameStateManager StateManager { get; }

        /// <summary>Null-säkert ljudsystem. Anrop är no-ops om hårdvara saknas.</summary>
        public IAudioSystem Audio { get; }

        /// <summary>Topplistan.</summary>
        public IScoreSystem Score { get; }

        /// <summary>Tickar spelets kommandokö en gång per bild. Banorna lägger kartbyten i samma kö.</summary>
        public IScriptSystem Script { get; }

        /// <summary>Inställningar och sparslottar.</summary>
        public ISettingsService Settings { get; }

        /// <summary>Sprites, items och kartdata via Aggregates IAssets-implementation.</summary>
        public Core.IAssets Assets { get; }

        /// <summary>Repository för inbyggda spelkartor (Tiled/). Editorn läser härifrån, sparar aldrig hit.</summary>
        public Systems.IMapRepository GameMaps { get; }

        /// <summary>Repository för editorskapade kartor (UserMaps/). Editorn sparar alltid hit.</summary>
        public Systems.IMapRepository UserMaps { get; }

        /// <summary>Dialogrutor triggas av skriptsystemet och renderas av GameplayState.</summary>
        public IDialogSystem Dialog { get; }

        /// <summary>Världskartans stage-ingångspunkter och spawn-positioner.</summary>
        public IWorldMapSystem WorldMap { get; }

        /// <summary>Parallax-bakgrundslager — skapar och byter säsong per bana.</summary>
        public IParallaxSystem Parallax { get; }

        /// <summary>Läser och skriver bästa genomspelningstid per user map-slot.</summary>
        public Systems.IUserMapScoreRepository UserMapScores { get; }

        /// <summary>
        /// Laddar och aktiverar en karta. Kallar Program.ChangeMap(name, x, y, hero)
        /// med spelarens nuvarande hero-objekt från GameContext.
        /// </summary>
        public Action<string, float, float> ChangeMap { get; }

        /// <summary>
        /// Nollställer spelet (nytt spel). Kallar Program.Reset() som anropar
        /// Clock.HardReset() och återställer GameContext-fält.
        /// </summary>
        public Action Reset { get; }

        /// <summary>Laddar och sparar spel till/från namngivna sparslottar.</summary>
        public ISaveLoadSystem SaveLoad { get; }

        /// <summary>Avslutar spelloopen. Kallar Program.Exit().</summary>
        public Action ExitGame { get; }

        /// <summary>Applicerar ett fönsterläge (Windowed/BorderlessFullscreen). Kallar Program.SetScreenMode().</summary>
        public Action<FrostyPlatformer.Models.ScreenMode> SetScreenMode { get; }

        /// <summary>Tar emot klarade banor. Samma objekt som banorna har.</summary>
        public IStageProgress StageProgress { get; }

        /// <summary>
        /// Den gemensamma slumpen för snön, portalernas flimmer och energi-regnets kast.
        /// Skapa aldrig en egen i stället: alla ska dra ur samma serie.
        /// </summary>
        public Random EffectsRandom { get; }

        /// <summary>
        /// Skapar ett nytt GameServices med alla beroenden och callbacks.
        /// </summary>
        public GameServices(
            IInputProvider input,
            ICameraSystem camera,
            ITileMapRenderer tileRenderer,
            IRenderContext renderContext,
            GameStateManager stateManager,
            IAudioSystem audio,
            IScoreSystem score,
            IScriptSystem script,
            ISettingsService settings,
            Core.IAssets assets,
            Systems.IMapRepository gameMaps,
            Systems.IMapRepository userMaps,
            IDialogSystem dialog,
            IWorldMapSystem worldMap,
            ISaveLoadSystem saveLoad,
            IParallaxSystem parallax,
            Systems.IUserMapScoreRepository userMapScores,
            Action<string, float, float> changeMap,
            Action reset,
            Action exitGame,
            Action<FrostyPlatformer.Models.ScreenMode> setScreenMode,
            IStageProgress stageProgress,
            Random effectsRandom)
        {
            Input                    = input;
            Camera                   = camera;
            TileRenderer             = tileRenderer;
            RenderContext            = renderContext;
            StateManager             = stateManager;
            Audio                    = audio;
            Score                    = score;
            Script                   = script;
            Settings                 = settings;
            Assets                   = assets;
            GameMaps                 = gameMaps;
            UserMaps                 = userMaps;
            Dialog                   = dialog;
            WorldMap                 = worldMap;
            SaveLoad                 = saveLoad;
            Parallax                 = parallax;
            UserMapScores            = userMapScores;
            ChangeMap                = changeMap;
            Reset                    = reset;
            ExitGame                 = exitGame;
            SetScreenMode            = setScreenMode;
            StageProgress            = stageProgress;
            EffectsRandom            = effectsRandom;
        }
    }
}
