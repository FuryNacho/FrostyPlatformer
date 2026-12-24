
/***************************************************************************************************************************************
* Developer notes                                                                                                                      *
*                                                                                                                                      *
* This project (Penguin After All) started out as a pure tinker project trying out OLCPixelGameEngine.                                 *
*                                                                                                                                      *
* As the project progressed I started indulging the thought of actually publishing the compiled version to the public.                 *
* The game is available for free on itch.io (https://furynacho.itch.io/penguin-after-all)                                              *
* Later, this project became a tinkering project to test out Claude Code. This gave new life to the project                            *
* and the goal became to refactor and update the project.                                                                              *
*                                                                                                                                      *
* I want to remind you that all creative content belonging to this project is copyright protected.                                     *
*                                                                                                                                      *
* 2026-04-06, Dev.                                                                                                                     *
*                                                                                                                                      *
***************************************************************************************************************************************/

#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using FrostyPlatformer.Engine.MonoGame;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Models;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer
{
    /// <summary>
    /// Composition Root — ärver MonoGame.Framework.Game, skapar och kopplar samman
    /// alla system, hanterar spelets livscykel via Initialize/LoadContent/Update/Draw.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Composition Root
    ///
    /// MOTIVERING:
    /// Program.cs var tidigare en Raylib-spelloop. I Fas 2e ersätts den med MonoGames
    /// Game-klass. All spellogik delegeras till GameStateManager/IGameState — Program
    /// ansvarar enbart för att skapa beroenden, koppla samman systemen och starta
    /// spelloopen.
    ///
    /// MONOGAME-LOOPMÖNSTER:
    /// Logik körs i Update(GameTime) via _stateManager.Update(), flera gånger om bilden tog lång tid (se FrameSteps).
    /// Rendering körs i Draw(GameTime) via _stateManager.Draw().
    /// IGameState.Update hanterar input och spellogik; IGameState.Draw hanterar rendering (SRP).
    ///
    /// CLEAR:
    /// GraphicsDevice.Clear() måste anropas FÖRE SpriteBatch.Begin(). Rensningen sker
    /// i Draw() här, en gång per frame, innan batchen öppnas.
    /// IRenderContext.Clear() i states är ett no-op och används inte.
    /// </remarks>
    public class Program : Game
    {
        // ── MonoGame-infrastruktur ────────────────────────────────────────────
        private readonly GraphicsDeviceManager _graphics;
        private readonly Engine.MonoGame.WindowManager _windowManager;
        private SpriteBatch                    _spriteBatch   = null!;
        private Microsoft.Xna.Framework.Input.KeyboardState _prevKeyboard;

        // ── Spelsystem ────────────────────────────────────────────────────────
        private MonoGameInputProvider   _input         = null!;
        private ICameraSystem           _camera        = null!;
        private ITileMapRenderer        _tileRenderer  = null!;
        private MonoGameRenderContext   _renderContext = null!;
        private MonoGameAudioSystem     _audioSystem   = null!;
        private IDialogSystem           _dialog        = null!;
        private IWorldMapSystem         _worldMapSystem  = null!;
        private ISaveLoadSystem         _saveLoadSystem  = null!;
        private ISettingsService        _settings        = null!;
        private IScriptSystem           _script          = null!;
        private IStageProgress          _stageProgress   = null!;
        private Random                  _effectsRandom   = null!;
        private Core.ReadWrite          _readWrite       = null!;
        private Core.IAssets            _assets          = null!;
        private BuiltInMaps             _maps            = null!;

        // ── Tillståndsmaskin ──────────────────────────────────────────────────
        private States.GameStateManager _stateManager = null!;
        private States.GameServices     _services     = null!;

        // ── Delad spelkontext (Blackboard) ────────────────────────────────────
        private Core.GameContext _context = new Core.GameContext();

        // ── Tidsmätning ───────────────────────────────────────────────────────
        // Tak för en enskild frames delta-tid. Efter ett fönster-fokus-tapp (alt-tab / annan skärm),
        // GC-paus eller disk-IO kan EN frame annars rapportera ett enormt elapsed (hela pausen). Med
        // elapsed-baserad fysik blir det ett gigantiskt position-hopp på en frame → objekt tunnlar
        // genom varandra och kartan (ingen kollision, ingen skada) och kan fastna i trasigt läge. Att
        // kapa elapsed gör att spelet saktar in en aning vid en spik i stället för att teleportera.
        // Tiden som blir kvar delas i logiksteg av FrameSteps, högst tre per bild.
        private const float MaxFrameElapsed = 1f / 20f;   // ~3 normal-frames @60 Hz; under 20 Hz saktar spelet in
        private TimeSpan _runningTime = TimeSpan.Zero;

        // ── Frame-tidsmätning (diagnostik) ───────────────────────────────────
        // Loggar bara när Update tar > SpikeThresholdMs eller MonoGame flaggar
        // IsRunningSlowly (catch-up). Cooldown stoppar log-storm vid sustained lag.
        private readonly System.Diagnostics.Stopwatch _updateWatch   = new();
        private          double                        _nextSpikeLog  = 0;
        private const    double                        SpikeThresholdMs = 12.0;
        private const    double                        SpikeLogCooldown = 0.5;

        // ── Skärmkonstanter ───────────────────────────────────────────────────
        private const int ScreenW = GameConstants.ScreenWidth;
        private const int ScreenH = GameConstants.ScreenHeight;
        private const int PixW    = GameConstants.PixelWidth;
        private const int PixH    = GameConstants.PixelHeight;

        // ── Virtuell upplösning (16:9, fyller skärmen) ────────────────────────
        // Spelet renderas alltid till en fast 1920×1080-yta (16:9-vyn = hur det ser ut
        // maximerat på en 1080p-skärm) och skalas upp för att FYLLA skärmen. Samma bild
        // på monitor och TV, bara olika stor. På en icke-16:9-skärm läggs kanter till
        // (aldrig beskuren eller förvrängd vy).
        private const int VirtualW = GameConstants.ViewWidth  * PixW;   // 1920
        private const int VirtualH = GameConstants.ViewHeight * PixH;   // 1080
        private RenderTarget2D _virtualScreen = null!;
        private Rectangle      _presentDest;
        private float          _presentScale = PixW;

        // ── Egenskaper som delegerar till _context ────────────────────────────
        private DynamicCreatureHero Hero
        {
            get => _context.Player!;
            set => _context.Player = value;
        }
        private List<DynamicGameObject> listDynamics => _context.ActiveObjects;
        private FrostyPlatformer.Models.Map CurrentMap
        {
            get => _context.CurrentLevel!;
            set => _context.CurrentLevel = value;
        }
        public HashSet<int> EnergiIdLista
        {
            get => _context.CollectedEnergiIds;
            set => _context.CollectedEnergiIds = value;
        }
        private TimeSpan ActualTotalTime
        {
            get => _context.ActualTotalTime;
            set => _context.ActualTotalTime = value;
        }
        private bool RightToAccessPodium
        {
            get => _context.RightToAccessPodium;
            set => _context.RightToAccessPodium = value;
        }

        // ── Konstruktor ───────────────────────────────────────────────────────

        public Program()
        {
            _graphics = new GraphicsDeviceManager(this);
            _windowManager = new Engine.MonoGame.WindowManager(_graphics);
            // Initial fönsterstorlek (windowed). Det riktiga läget appliceras i LoadContent
            // när sparade inställningar lästs in.
            _graphics.PreferredBackBufferWidth  = GameConstants.WindowedWidth;
            _graphics.PreferredBackBufferHeight = GameConstants.WindowedHeight;
            // Variabelt tidssteg + VSync: loopen synkroniseras med skärmens faktiska Hz
            // (60, 75, 144, 165 Hz etc.) utan ackumulatordrift. IsFixedTimeStep = true
            // orsakar periodiska catch-up-uppdateringar på skärmar som inte kör exakt
            // 60 Hz, vilket upplevs som sporadiskt ryck trots att Update-kroppen är snabb.
            // Fysik och kameralerp använder elapsed-tid. Långa bilder delas i flera logiksteg (se FrameSteps).
            IsFixedTimeStep = false;
            Window.AllowUserResizing = true;
            Content.RootDirectory  = ".";
            Window.Title           = "Penguin After All - Remastered Edition";
        }

        // ── Krokar för automatisk provkörning (Tools/PlayTest) ────────────────
        // Verktyget ärver Program, matar in tangenter från ett skript och läser av
        // spelet efter varje bild. Det vanliga spelet använder standardvärdena här.

        /// <summary>Låter en testkörning ersätta tangentbord och handkontroll.</summary>
        protected virtual MonoGameInputProvider CreateInput() => new(() => IsActive);

        internal Core.GameContext    Context       => _context;
        internal States.GameServices GameServices  => _services;
        internal RenderTarget2D      VirtualScreen => _virtualScreen;

        // ── Entry point ───────────────────────────────────────────────────────
        static void Main()
        {
            // ── Utvecklingsflaggor ──────────────────────────────────────────────
            // Flippa här under utveckling. Båda ska vara false vid release.
            DevConfig.WorldMapEditor  = false;  // världskarte-editering i level editorn
            DevConfig.UnlockAllStages = false;  // alla banor öppna → gå direkt till slutbossen
            DevConfig.FullEnergy = false;
            // Hoppa direkt in i en boss-akt för speltest (BossAct.Mirror = hela striden från start).
            DevConfig.BossStartAct = BossAct.Mirror;

            try
            {
                using var game = new Program();
                game.Run();
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("Fatal error: " + ex.ToString());
            }
        }

        // ── MonoGame livscykel ────────────────────────────────────────────────

        /// <summary>
        /// Skapar spelsystem som inte behöver GraphicsDevice. Anropas av MonoGame
        /// innan LoadContent.
        /// </summary>
        protected override void Initialize()
        {
            Window.ClientSizeChanged += OnClientSizeChanged;

            _readWrite = new Core.ReadWrite();
            _settings  = new SettingsService(_readWrite);   // först: kan slå på loggen för allt som läses efteråt
            _script        = new ScriptSystem(ChangeMap);
            _stageProgress = new StageProgress(_settings);
            _effectsRandom = GameRandom.Create(GameRandom.EffectsSeries);
            _assets        = new Core.GameAssets(_readWrite);
            _maps          = new BuiltInMaps(_assets, _effectsRandom, _script, _stageProgress);

            var wmLevelObj  = _assets.GetMapData(MapName.WorldMap);
            var stopPoints  = wmLevelObj?.Objects
                                  .Where(o => o.ObjectType == "StopPoint")
                                  .ToList() ?? new List<PlacedObject>();
            _worldMapSystem = new TiledWorldMapSystem(stopPoints);
            _saveLoadSystem = new SaveLoadSystem(
                _context,
                new SaveGameRepository(_settings),
                () => _runningTime = TimeSpan.Zero);

            ActualTotalTime = new TimeSpan();
            Hero = new DynamicCreatureHero();
            ChangeMap(MapName.WorldMap, 2, 3, Hero);

            _input        = CreateInput();
            _camera       = new CameraSystem();
            _tileRenderer = new TileMapRenderer();
            _dialog       = new DialogSystem();

            base.Initialize();
        }

        /// <summary>
        /// Skapar SpriteBatch, RenderContext och AudioSystem. Registrerar sprites och ljud.
        /// Kopplar ihop GameServices och sätter SplashState som startläge.
        /// </summary>
        protected override void LoadContent()
        {
            _spriteBatch   = new SpriteBatch(GraphicsDevice);
            // Spelet ritas i 4×-skala till en fast virtuell yta (VirtualW×VirtualH) och
            // skalas sedan upp centrerat till skärmen i Draw (letterbox). Så vyn är
            // identisk på alla upplösningar. RenderContext arbetar mot den virtuella ytan.
            _virtualScreen = new RenderTarget2D(GraphicsDevice, VirtualW, VirtualH);
            _renderContext = new MonoGameRenderContext(GraphicsDevice, _spriteBatch, scaleX: PixW, scaleY: PixH);
            RegisterSprites();

            _audioSystem = new MonoGameAudioSystem(_readWrite.WriteToLog);
            RegisterSounds();

            _stateManager = new States.GameStateManager();

            string mapDataRoot  = System.IO.Path.Combine(
                _readWrite.GetRoot,
                "Resources", "Assets", "MapData");
            string gameMapsPath = System.IO.Path.Combine(mapDataRoot, "Tiled");
            string userMapsPath = System.IO.Path.Combine(mapDataRoot, "UserMaps");

            _services = new States.GameServices(
                _input, _camera, _tileRenderer, _renderContext, _stateManager,
                _audioSystem,
                new ScoreSystem(_readWrite),
                _script,
                _settings,
                _assets,
                new Systems.TiledMapRepository(gameMapsPath),
                new Systems.TiledMapRepository(userMapsPath, scanDirectory: true),
                _dialog,
                _worldMapSystem,
                _saveLoadSystem,
                new Systems.ParallaxSystem(),
                new Systems.UserMapScoreRepository(_readWrite),
                ChangeMap,
                Reset,
                () => Exit(),
                SetScreenMode,
                _stageProgress,
                _effectsRandom
            );
            _stateManager.SetInitial(new States.SplashState(_services), _context);

            // Applicera sparat fönsterläge (eller standardläget om inget val gjorts).
            // SetScreenMode materialiserar valet i settings i minnet — sparas inte förrän
            // spelaren väljer aktivt (F11 eller menyn).
            ScreenMode startMode = _services.Settings.ScreenMode ?? Engine.MonoGame.WindowManager.DefaultScreenMode;
            SetScreenMode(startMode);
        }

        /// <summary>
        /// Mäter bildens tid, hanterar fönsterkontrollen F11 (helskärm) och
        /// kör bildens logiksteg.
        /// </summary>
        protected override void Update(GameTime gameTime)
        {
            float elapsed = (float)gameTime.ElapsedGameTime.TotalSeconds;
            if (elapsed > MaxFrameElapsed) elapsed = MaxFrameElapsed;   // se MaxFrameElapsed: skydd mot fokus-tapp-spik

            var kb = Microsoft.Xna.Framework.Input.Keyboard.GetState();
            if (kb.IsKeyDown(Microsoft.Xna.Framework.Input.Keys.F11) &&
                _prevKeyboard.IsKeyUp(Microsoft.Xna.Framework.Input.Keys.F11))
            {
                SetScreenMode(_windowManager.NextToggleMode());
                _services.Settings.Save();   // F11 är ett aktivt val → persistera, precis som menyn
            }
            _prevKeyboard = kb;

            _audioSystem.Update();

            _updateWatch.Restart();
            RunLogicSteps(new Core.FrameSteps(elapsed));
            _updateWatch.Stop();

            LogFrameSpike(gameTime);

            base.Update(gameTime);
        }

        /// <summary>
        /// Kör bildens logiksteg, oftast ett enda. Varje steg läser knapparna på nytt genom Poll(),
        /// så ett tryck syns bara i ett av dem.
        /// </summary>
        private void RunLogicSteps(Core.FrameSteps steps)
        {
            for (int step = 0; step < steps.Count; step++)
            {
                _runningTime += steps.ClockTime(step);
                _context.GameTotalTime = _runningTime + _context.ActualTotalTime;
                _stateManager.Update(_context, steps.Elapsed);
            }
        }

        /// <summary>
        /// Loggar frames där Update-kroppen tar för lång tid eller MonoGame kör catch-up.
        /// Utdata syns i VS Output-fönstret (Debug-bygge). Cooldown förhindrar log-storm
        /// vid sustained lagg — rapporterar max en rad var SpikeLogCooldown sekunder.
        /// </summary>
        [System.Diagnostics.Conditional("DEBUG")]
        private void LogFrameSpike(GameTime gameTime)
        {
            double ms       = _updateWatch.Elapsed.TotalMilliseconds;
            double totalSec = gameTime.TotalGameTime.TotalSeconds;
            bool   slow     = gameTime.IsRunningSlowly || ms > SpikeThresholdMs;

            if (!slow || totalSec < _nextSpikeLog) return;

            _nextSpikeLog = totalSec + SpikeLogCooldown;
            System.Diagnostics.Debug.WriteLine(
                $"[SPIKE] Update={ms:F1}ms | obj={_context.ActiveObjects.Count}" +
                $" | t={totalSec:F1}s" +
                (gameTime.IsRunningSlowly ? " | RunningSlowly" : ""));
        }

        /// <summary>
        /// Enkelt-pass-rendering: rensar backbuffern och anropar _stateManager.Draw().
        /// Ingen render target används — koordinater skalas med PixW×PixH (4×4).
        /// </summary>
        protected override void Draw(GameTime gameTime)
        {
            // 1. Rita spelet till den fasta virtuella ytan (256×224 logiskt @ 4× = 1024×896).
            GraphicsDevice.SetRenderTarget(_virtualScreen);
            GraphicsDevice.Clear(Color.Black);
            _spriteBatch.Begin(
                SpriteSortMode.Deferred,
                BlendState.AlphaBlend,
                SamplerState.PointClamp,
                null, null, null, null);
            _stateManager.Draw(_renderContext, _context);
            _spriteBatch.End();

            // 2. Skala upp den centrerat till skärmen. På en 16:9-skärm fyller den helt;
            //    på andra proportioner läggs svarta kanter till (aldrig beskuren vy).
            GraphicsDevice.SetRenderTarget(null);
            GraphicsDevice.Clear(Color.Black);
            _spriteBatch.Begin(
                SpriteSortMode.Deferred,
                BlendState.Opaque,
                SamplerState.PointClamp,
                null, null, null, null);
            _spriteBatch.Draw(_virtualScreen, _presentDest, Color.White);
            _spriteBatch.End();

            base.Draw(gameTime);
        }

        /// <summary>Frigör GPU-texturer och ljud-resurser vid programavslut.</summary>
        protected override void UnloadContent()
        {
            _audioSystem?.CleanUp();
            _renderContext?.UnloadAll();
            base.UnloadContent();
        }

        /// <summary>
        /// MonoGame hoppar över UnloadContent om spelet kraschar. Musiktråden måste ändå stoppas
        /// innan ljudkortet stängs.
        /// </summary>
        protected override void Dispose(bool disposing)
        {
            if (disposing) _audioSystem?.CleanUp();
            base.Dispose(disposing);
        }

        // ── Fönsterhantering ──────────────────────────────────────────────────

        // Återinträdes-spärr: ApplyChanges() triggar ClientSizeChanged synkront, vars
        // handler i sin tur anropar ApplyChanges() → oändlig rekursion (stack overflow).
        // Flaggan gör att vi bara hanterar ett storleksbyte i taget.
        private bool _handlingResize;

        /// <summary>
        /// Byter fönsterläge via WindowManager och re-synkar de logiska skärmdimensionerna.
        /// Anropas vid uppstart, av F11-toggeln och av settings-menyn (via GameServices-callback).
        /// </summary>
        private void SetScreenMode(ScreenMode mode)
        {
            _handlingResize = true;
            _windowManager.Apply(mode);   // kör ApplyChanges() → ClientSizeChanged ignoreras nedan
            _handlingResize = false;
            // Håll det sparade valet i synk med faktiskt läge så att F11 och settings-menyn
            // alltid visar samma sak. Persisteras inte här — det gör F11-handlern och menyn.
            _services.Settings.ScreenMode = mode;
            UpdateScreenDimensions();
        }

        /// <summary>
        /// Anropas av MonoGame när fönstrets klientyta ändrar storlek (t.ex. när spelaren
        /// drar i kanten). Uppdaterar backbuffern och de logiska skärmdimensionerna.
        /// Hoppar över event som vår egen lägesändring råkar trigga (se <see cref="_handlingResize"/>).
        /// </summary>
        private void OnClientSizeChanged(object? sender, EventArgs e)
        {
            if (_handlingResize) return;

            int w = Window.ClientBounds.Width;
            int h = Window.ClientBounds.Height;
            if (w <= 0 || h <= 0) return; // ignorera minimering

            _handlingResize = true;
            _graphics.PreferredBackBufferWidth  = w;
            _graphics.PreferredBackBufferHeight = h;
            _graphics.ApplyChanges();     // egen ClientSizeChanged ignoreras pga flaggan
            _handlingResize = false;
            UpdateScreenDimensions();
        }

        /// <summary>
        /// Synkroniserar <see cref="Core.GameContext.ScreenWidth/Height"/> med
        /// den aktuella viewport-storleken i logiska spelpixlar (pixlar / PixW|PixH).
        /// </summary>
        private void UpdateScreenDimensions()
        {
            // Spelet renderas alltid i det fasta 16:9-utsnittet, så den logiska
            // storleken är konstant oavsett fönster/skärm. Skalningen till den
            // faktiska skärmen beräknas i UpdatePresentTransform och sker i Draw.
            _context.ScreenWidth  = GameConstants.ViewWidth;
            _context.ScreenHeight = GameConstants.ViewHeight;
            UpdatePresentTransform();
        }

        /// <summary>
        /// Beräknar var den virtuella ytan (VirtualW×VirtualH) ritas på den faktiska
        /// skärmen: enhetlig skala som fyller så mycket som möjligt utan att förvränga
        /// bilden, centrerad med svarta kanter (letterbox/pillarbox). Uppdaterar även
        /// musens viewport-transform så editorn träffar rätt tile trots skalningen.
        /// </summary>
        private void UpdatePresentTransform()
        {
            int bbW = GraphicsDevice.PresentationParameters.BackBufferWidth;
            int bbH = GraphicsDevice.PresentationParameters.BackBufferHeight;

            // Enhetlig skala (min av bredd/höjd) = ingen förvrängning, aldrig beskuren vy.
            float sx = (float)bbW / VirtualW;
            float sy = (float)bbH / VirtualH;
            _presentScale = sx < sy ? sx : sy;

            int destW = (int)(VirtualW * _presentScale);
            int destH = (int)(VirtualH * _presentScale);
            _presentDest = new Rectangle((bbW - destW) / 2, (bbH - destH) / 2, destW, destH);

            // Mus: fysisk pixel → logisk spelpixel (kompensera för kant-offset + total skala).
            if (_input != null)
            {
                _input.ViewportOffsetX = _presentDest.X;
                _input.ViewportOffsetY = _presentDest.Y;
                _input.ViewportScale   = _presentScale * PixW;
            }
        }

        // ── Sprite- och ljudregistrering ──────────────────────────────────────

        private void RegisterSprites()
        {
            void Reg(Rendering.SpriteId id, string? path)
            {
                if (path != null) _renderContext.RegisterSprite(id, path);
            }

            Reg(Rendering.SpriteId.Font,              _assets.GetSpritePath(SpriteRef.Font));
            Reg(Rendering.SpriteId.Items,             _assets.GetSpritePath(SpriteRef.Items));
            Reg(Rendering.SpriteId.Hero,              _assets.GetSpritePath(SpriteRef.Hero));
            Reg(Rendering.SpriteId.EnemyPenguin,      _assets.GetSpritePath(SpriteRef.EnemyPenguin));
            Reg(Rendering.SpriteId.EnemyWalrus,       _assets.GetSpritePath(SpriteRef.EnemyWalrus));
            Reg(Rendering.SpriteId.EnemyFrost,        _assets.GetSpritePath(SpriteRef.EnemyFrost));
            Reg(Rendering.SpriteId.EnemyWind,         _assets.GetSpritePath(SpriteRef.EnemyWind));
            Reg(Rendering.SpriteId.EnemyMirrorScarlet, _assets.GetSpritePath(SpriteRef.MirrorScarlet));
            Reg(Rendering.SpriteId.EnemySwarmCopy,     _assets.GetSpritePath(SpriteRef.SwarmCopy));
            Reg(Rendering.SpriteId.GiantBody,          _assets.GetSpritePath(SpriteRef.GiantBody));
            Reg(Rendering.SpriteId.GiantArm,           _assets.GetSpritePath(SpriteRef.GiantArm));
            Reg(Rendering.SpriteId.GiantWeakPoint,     _assets.GetSpritePath(SpriteRef.GiantWeakPoint));
            Reg(Rendering.SpriteId.GiantHazard,        _assets.GetSpritePath(SpriteRef.GiantHazard));
            Reg(Rendering.SpriteId.WorldMapTileSheet,  _assets.GetSpritePath(SpriteRef.TileSheetWorldMap));
            Reg(Rendering.SpriteId.SplashStart,        _assets.GetSpritePath(SplashScreenRef.Start));
            Reg(Rendering.SpriteId.SplashEnd,          _assets.GetSpritePath(SplashScreenRef.End));
            Reg(Rendering.SpriteId.EndArt,             _assets.GetSpritePath(SpriteRef.EndArt));
            Reg(Rendering.SpriteId.MapTileSheet,       CurrentMap.SpritePath);

            // ── Parallax-bakgrundslager ──────────────────────────────────────────
            // Bilderna är 512×224 spelpixlar (PNG med alpha-kanal för mid-lager).
            // Sökvägen byggs direkt utan att gå via GameAssets — samma rot som övriga sprites.
            var bgPath = System.IO.Path.Combine(_readWrite.GetRoot,
                                                "Resources", "Assets", "Sprites");
            void RegBg(Rendering.SpriteId id, string file)
                => _renderContext.RegisterSprite(id,
                       System.IO.Path.Combine(bgPath, file));

            // Startskärmens "Remastered Edition"-sigill (RGBA-alpha, ritas ovanpå splashen).
            RegBg(Rendering.SpriteId.SplashRemastered,   "splash_remastered_seal.png");

            RegBg(Rendering.SpriteId.ParallaxSkySpring,  "parallax_sky_spring.png");
            RegBg(Rendering.SpriteId.ParallaxMidSpring,  "parallax_mid_spring.png");
            RegBg(Rendering.SpriteId.ParallaxSkySummer,  "parallax_sky_summer.png");
            RegBg(Rendering.SpriteId.ParallaxMidSummer,  "parallax_mid_summer.png");
            RegBg(Rendering.SpriteId.ParallaxSkyFall,    "parallax_sky_fall.png");
            RegBg(Rendering.SpriteId.ParallaxMidFall,    "parallax_mid_fall.png");
            RegBg(Rendering.SpriteId.ParallaxSkyWinter,  "parallax_sky_winter.png");
            RegBg(Rendering.SpriteId.ParallaxMidWinter,  "parallax_mid_winter.png");
            RegBg(Rendering.SpriteId.ParallaxSkyCustom,  "parallax_sky_custom.png");
            RegBg(Rendering.SpriteId.ParallaxMidCustom,  "parallax_mid_custom.png");
            RegBg(Rendering.SpriteId.ParallaxSkyBoss,    "parallax_sky_boss.png");
            RegBg(Rendering.SpriteId.ParallaxMidBoss,    "parallax_mid_boss.png");
        }

        private void RegisterSounds()
        {
            var root     = _readWrite.GetRoot;
            var soundDir = System.IO.Path.Combine(root, "Resources", "Assets", "Sound");

            void Reg(string soundRef, bool isLooped = false, float volume = 1f,
                     bool isEditorMusic = false)
                => _audioSystem.RegisterSound(soundRef,
                       Core.MusicFile.Find(soundDir, soundRef),
                       isLooped, volume, isEditorMusic);

            Reg(SoundRef.Jump);
            Reg(SoundRef.Land);
            Reg(SoundRef.Damage);
            Reg(SoundRef.DamageHero);
            Reg(SoundRef.PickUp);

            // Slutboss-SFX (engångsljud). Volymerna halverade 2026-07-04 efter speltest (var för höga) —
            // finjustera här (per-ljud) snarare än i wav-filerna.
            Reg(SoundRef.SlamImpact, volume: 0.45f);
            Reg(SoundRef.SlamHammer, volume: 0.5f);
            Reg(SoundRef.PoffGlitch, volume: 0.35f);
            Reg(SoundRef.ActSting1,  volume: 0.35f);
            Reg(SoundRef.ActSting2,  volume: 0.38f);
            Reg(SoundRef.ActSting3,  volume: 0.35f);
            Reg(SoundRef.IceWhoosh,      volume: 0.125f);   // extra sänkt efter speltest (istappar var för framträdande)
            Reg(SoundRef.IceShatter,     volume: 0.175f);
            Reg(SoundRef.PoffSmall,      volume: 0.3f);
            Reg(SoundRef.GlitchDissolve, volume: 0.35f);
            Reg(SoundRef.GiantCollapse,  volume: 0.5f);
            Reg(SoundRef.GiantArrive,    volume: 0.45f);   // jätte-materialisering (akt 2→3)

            // Musiken. Ligger den som ogg avkodas den i den här ordningen, så det som behövs först står först.
            Reg(SoundRef.BGSoundWorld,      isLooped: true);
            Reg(SoundRef.BGSoundGame,       isLooped: true);
            Reg(SoundRef.BGSoundFinalStage, isLooped: true);
            Reg(SoundRef.BGSoundAcceptance, isLooped: true, volume: GameConstants.AcceptanceMusicVolume);  // akt 4-tema, lågmält
            Reg(SoundRef.BGSoundAcceptanceIntro, isLooped: false, volume: GameConstants.AcceptanceMusicVolume);  // akt 4-upptakt (en gång)
            Reg(SoundRef.BGSoundEnd,        isLooped: true);
            Reg(SoundRef.BGNearPerfectEnd,  isLooped: true);
            Reg(SoundRef.BGPerfectEnd,      isLooped: true);

            // Level editor-musik: ej loopad per instans (EditorMusicSequencer
            // sekvenserar main→main→middle), samma volym som spelmusiken, och
            // undantagen från spelets Mute() så de två ljud-inställningarna är oberoende.
            Reg(SoundRef.EditorMusicMain,   isLooped: false,
                volume: GameConstants.EditorMusicVolume, isEditorMusic: true);
            Reg(SoundRef.EditorMusicMiddle, isLooped: false,
                volume: GameConstants.EditorMusicVolume, isEditorMusic: true);
            _audioSystem.LoadMusic();

            if (_settings.AudioOn)
                _audioSystem.UnMute();
            else
                _audioSystem.Mute();
        }

        // ── Infrastrukturoperationer ──────────────────────────────────────────

        private void Reset()
        {
            _settings.ActivePlayer = new SaveSlot();
            Hero.Health = _settings.ActivePlayer.HeroEnergi;
            ActualTotalTime = new TimeSpan();
            _runningTime    = TimeSpan.Zero;
            RightToAccessPodium = true;
            _settings.ActivePlayer.StageCompleted = 0;
            EnergiIdLista = new HashSet<int>();

            // Dev-genväg: starta med full hälsa (HeroEnergi, visas som "%" i HUD:en) istället
            // för standardstartens 7. Sparar in att tanka upp hälsa innan man speltestar
            // slutbossen.
            if (DevConfig.FullEnergy)
                Hero.Health = Hero.MaxHealth;
        }

        private void ChangeMap(string MapName, float x, float y)
            => ChangeMap(MapName, x, y, this.Hero);

        private void ChangeMap(string MapName, float x, float y, DynamicGameObject hero)
        {
            listDynamics.Clear();
            listDynamics.Add(hero);
            var map = _maps.Get(MapName);
            if (map == null)
            {
                _readWrite.WriteToLog($"ChangeMap: kartan '{MapName}' finns inte.");
                throw new ArgumentException($"Kartan '{MapName}' är inte laddad.", nameof(MapName));
            }
            CurrentMap = map;

            // _renderContext kan vara null under det första ChangeMap-anropet i Initialize()
            // (innan LoadContent körts). Registreringen sker då i RegisterSprites().
            if (_renderContext != null && CurrentMap.SpritePath != null)
                _renderContext.RegisterSprite(Rendering.SpriteId.MapTileSheet, CurrentMap.SpritePath);

            hero.px = x;
            hero.py = y;

            // Snäpp kameran omedelbart till spelarens startposition.
            // Förhindrar att kameran lerpar från föregående karta till den nya.
            _camera?.SnapTo(x, y);

            CurrentMap.PopulateDynamics(listDynamics);
        }

        /// <summary>
        /// Visar en dialogruta. Inget anropar den i dag.
        /// </summary>
        public void ShowDialog(List<string> listLines) => _dialog.Show(listLines);
    }
}
