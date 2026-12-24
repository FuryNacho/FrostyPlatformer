#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Items;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Rendering;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Hanterar gameplay-fasen — fysik, kollision, fiende-AI, kamerarendering och HUD
    /// för alla spel-banor (mapone–mapeight och mapten).
    /// </summary>
    /// <remarks>
    /// MÖNSTER: State Machine (konkret tillstånd)
    ///
    /// MOTIVERING:
    /// Extraherat från Program.DisplayStage (ca 1120 rader). Isolerar alla gameplay-
    /// specifika fält (BPower, jumpMemory, EnergiRain, enemyJump m.fl.) som tidigare
    /// låg som lösa public-fält i Program.cs.
    ///
    /// ANVÄNDNING:
    /// Aktiveras från WorldMapState när spelaren väljer en bana. Övergår till
    /// GameOverState om Hero.Health &lt; 1 eller PauseState vid Escape/P.
    /// Ett objekt = en omgång på en bana. Enter() startar omgången första gången. Efter en paus
    /// kommer PauseState tillbaka till samma objekt, och då fortsätter omgången där den var.
    /// </remarks>
    internal sealed class GameplayState : IGameState
    {
        private readonly GameServices _services;
        private readonly IRenderContext _rc;

        // Parallax-bakgrundssystem — skapas en gång, säsongen sätts i Enter().
        private readonly IParallaxSystem _parallax;

        // Fysik-tillstånd
        // _rememberJumpCollision, _jumpMemory, _fallCounter och _enemyJump är tidsbaserade
        // "grace"-fönster i sekunder (räknas ned/upp med elapsed), inte frame-räknare —
        // se GameConstants.*Seconds. Det gör spelkänslan frame-rate-oberoende.
        private bool _bPower;
        private float _rememberJumpCollision;
        private float _jumpMemory;
        private float _fallCounter;
        private bool _allowCoyoteTime;
        private int _tempMemJumpCounter;
        private int _tempMemCoyoteCounter;
        private bool _detHarBallatUrLog;
        private float _maxR, _maxL;

        // Fiende-AI
        private float _enemyJump;

        // Energi-regn vid träff
        private readonly EnergiRainObject _energiRain = new EnergiRainObject();
        private readonly Random _rng = GameRandom.Create(nameof(GameplayState));

        // Slutbossens strid. Gör inget på andra banor än boss-arenan.
        private readonly BossFight _boss;

        // Paus: sätts när pausmenyn öppnas, så att Exit och Enter vet att omgången ska fortsätta.
        private bool _isPaused;
        private readonly List<string> _pausedMusic = new();   // det som lät när pausen började
        private static readonly string[] LevelMusic =
        {
            Global.GlobalNamespace.SoundRef.BGSoundGame,
            Global.GlobalNamespace.SoundRef.BGSoundFinalStage,
            Global.GlobalNamespace.SoundRef.BGSoundAcceptanceIntro,
            Global.GlobalNamespace.SoundRef.BGSoundAcceptance,
        };

        public GameplayState(GameServices services)
        {
            _services = services;
            _rc = services.RenderContext;
            _parallax = services.Parallax;
            _boss = new BossFight(services, _rng, (assailant, victim) => DamageHero(assailant, victim));
        }

        public void Enter(GameContext context)
        {
            if (_isPaused) ResumeRound(context);
            else           StartRound(context);
        }

        /// <summary>
        /// Fortsätter omgången efter en paus. Banan, bossen och alla räknare står kvar som de var.
        /// Bara hjältens fart och hoppknappen nollställs, så att trycket som stänger pausen inte ger ett hopp.
        /// </summary>
        private void ResumeRound(GameContext context)
        {
            _isPaused = false;
            foreach (string music in _pausedMusic) _services.Audio.Play(music);
            _pausedMusic.Clear();
            ResetControls(context);
        }

        private void StartRound(GameContext context)
        {
            _services.ClearSwitchedState();

            // Välj parallax-bakgrund för den aktuella kartans årstid. Användarbanor
            // bär sin årstid explicit (utifrån vald tileset); inbyggda banor härleds
            // ur kartnamnet. Världskartan och okända kartor → null → inga lager ritas.
            var season = context.CurrentLevel?.MapSeason
                         ?? SeasonHelper.FromMapName(context.CurrentLevel?.Name);
            if (season.HasValue)
                _parallax.SetSeason(season.Value);

            context.ActiveObjects.RemoveAll(x =>
                context.CollectedEnergiIds.Any(id => id == x.CoinId));

            _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundWorld);
            StopAct4Music();   // kan ligga pausad kvar efter Quit to Map
            if (context.CurrentLevel?.IsBossArena != true)
            {
                if (!_services.Audio.IsPlaying(Global.GlobalNamespace.SoundRef.BGSoundGame))
                    _services.Audio.Play(Global.GlobalNamespace.SoundRef.BGSoundGame);
            }

            ResetControls(context);

            if (context.CurrentLevel?.IsBossArena == true)
                _boss.Start(context);
            else
                context.BossPhase = null;
        }

        /// <summary>Stannar hjälten och glömmer gamla hopptryck. Körs både vid ny omgång och efter paus.</summary>
        private void ResetControls(GameContext context)
        {
            context.Player!.vx = 0;
            _enemyJump = 0f;

            // Input-nollställning: samma knapp (A/confirm) som startar banan från
            // världskartan hoppar inne i banan (jump triggas på IsConfirmPressed). Utan detta
            // ligger hoppknappen kvar nedtryckt vid spawn och tolkas som ett färskt hopp direkt.
            // Genom att tvinga latchen till "inte släppt sedan ett tryck" kräver vi att knappen
            // släpps och trycks på nytt innan ett hopp registreras. Nollställ även hopp-buffert/
            // coyote så ingen köad input fyrar av vid spawn.
            _services.Input.JumpButtonDownRelease     = false;
            _services.Input.JumpButtonDownReleaseOnce = false;
            _services.Input.JumpButtonState           = 0;
            _services.Input.ButtonsHasGoneIdle        = false;
            _jumpMemory = 0f;
            _allowCoyoteTime = false;
            _tempMemCoyoteCounter = 0;
        }

        public void Update(GameContext context, float elapsed)
        {
            _services.Script.Tick(elapsed);

            if (_services.CheckAndClearSwitchedState())
            {
                context.ActiveObjects.RemoveAll(x =>
                    context.CollectedEnergiIds.Any(id => id == x.CoinId));
            }

            if (context.CurrentLevel?.Name == MapName.WorldMap)
            {
                if (context.IsPreviewMode)
                {
                    var runTime = context.GameTotalTime - context.UserMapRunStartTime;
                    _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundGame);
                    _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundFinalStage);
                    _services.StateManager.Transition(
                        new UserMapResultState(_services, runTime, context.PreviewReturnState!),
                        context);
                }
                else if (context.UserMapSlotId != null)
                {
                    var runTime = context.GameTotalTime - context.UserMapRunStartTime;
                    _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundGame);
                    _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundFinalStage);
                    _services.StateManager.Transition(
                        new UserMapResultState(_services, runTime,
                            new UserMapsState(_services), context.UserMapSlotId),
                        context);
                }
                else
                {
                    _services.StateManager.Transition(new WorldMapState(_services), context);
                }
                return;
            }

            if (_enemyJump > 0f) _enemyJump -= elapsed;

            if (context.Player!.Health < 1)
            {
                // Striden är slut (även om värmen slocknade) — rensa fas-controllern
                // så en ny boss-omgång alltid startar färskt.
                context.BossPhase = null;
                _services.Input.ButtonsHasGoneIdle = false;
                if (context.IsPreviewMode)
                {
                    _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundGame);
                    _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundFinalStage);
                    ReturnToEditor(context);
                }
                else if (context.UserMapSlotId != null)
                {
                    _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundGame);
                    _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundFinalStage);
                    ReturnToUserMaps(context);
                }
                else
                {
                    _services.StateManager.Transition(new GameOverState(_services), context);
                }
                return;
            }

            context.ActiveObjects.RemoveAll(x => x.RemoveCount >= 4);

            if (context.ActiveObjects.Count <= 0)
            {
                System.Diagnostics.Debug.WriteLine("listDynamics är tom i GameplayState");
                throw new InvalidOperationException("ActiveObjects är tom i GameplayState");
            }

            _services.Input.Poll();
            _detHarBallatUrLog = false;

            // Input — hoppas om dialog är aktiv; dialog-avfärdning hanteras separat
            if (_services.Dialog.IsActive)
                HandleDialogInput();
            else if (_services.Input.IsWindowFocused)
                HandleInput(context, elapsed);

            // Fysik + kollision per objekt
            foreach (var obj in context.ActiveObjects)
            {
                obj.detHarBallatUr = false;

                if (!obj.Redundant)
                {
                    UpdateObject(obj, context, elapsed);
                }
                else
                {
                    obj.RemoveCount += 1;
                    obj.Update(elapsed, context.Player);
                }
            }

            // Energi-regn
            if (_energiRain.MakeItRain)
                MakeItRainEnergi(context);

            // Slutbossen: akterna, istapparna, slut-övergången och stridens ljud.
            _boss.Update(context, elapsed);

            // Uppdatera mjuk kameraposition mot spelarens slutposition för denna tick.
            if (context.Player != null && context.CurrentLevel != null)
                _services.Camera.Advance(context.Player.px, context.Player.py, elapsed);
        }

        public void Draw(IRenderContext renderContext, GameContext context)
        {
            if (context.CurrentLevel != null && context.Player != null)
            {
                var cam = _services.Camera.GetView(
                    context.CurrentLevel.Width, context.CurrentLevel.Height,
                    context.ScreenWidth, context.ScreenHeight);

                // Fyll bakgrunden för områden utanför kartgränsen (t.ex. smala kartor på bred skärm).
                _rc.FillRect(0, 0, context.ScreenWidth, context.ScreenHeight, RenderColor.Black);

                // Rita parallax-bakgrundslager (himmel → mellanskikt) bakom tiles.
                // Lager som inte har fått en årstid (t.ex. världskartan) ritar ingenting.
                _parallax.Draw(_rc, cam.OffsetX, context.ScreenWidth, context.ScreenHeight);

                foreach (var call in _services.TileRenderer.GetDrawCalls(cam, context.CurrentLevel))
                    _rc.DrawPartialSprite(SpriteId.MapTileSheet,
                        call.ScreenX, call.ScreenY, call.SpriteX, call.SpriteY,
                        call.TileWidth, call.TileHeight);

                // Slut-övergångens vita cirkel ritas MELLAN banan och objekten → den sväljer arenan
                // men hjälten (och bossen fram till poffen) syns kvar som silhuett ovanpå det vita.
                if (_boss.Finale != null)
                    DrawFinaleCircle(cam, context);

                // Akt 3: jätte-materialiseringens energiboll ritas BAKOM objekten → jätten framträder
                // ur glöden (och bollen kollapsar bakom henne).
                if (_boss.GiantMaterialize != null)
                    DrawGiantMaterializeGlow(cam, context);

                foreach (var obj in context.ActiveObjects)
                    obj.DrawSelf(_rc, cam.OffsetX, cam.OffsetY);

                // Bossens pixel-explosion ritas ovanpå allt — glitchen blir en liten poff.
                if (_boss.Finale != null)
                    DrawFinalePoff(cam, context);

                // Jätte-materialiseringens glitch-gnistor flyger ovanpå allt vid framträdandet.
                if (_boss.GiantMaterialize != null)
                    DrawGiantMaterializeSparks(cam, context);
            }

            // Dölj HUD:en under slut-övergången (ren, filmisk utblekning).
            if (_boss.Finale == null)
                HudRenderer.Draw(_rc, context);

            // Falsk seger-blixt när jätten rasar (bryggan till akt 4) — kort vit helskärm.
            if (_boss.GiantCollapseFlash > 0f)
                _rc.FillRect(0, 0, context.ScreenWidth, context.ScreenHeight, new RenderColor(255, 255, 255));

            if (_services.Dialog.IsActive)
                _services.Dialog.Render(_rc);
        }

        // Vid paus pausas musiken, så att den kan fortsätta där den var. Annars stoppas akt 4-ljuden
        // (upptakt + tema) vid varje utgång ur boss-arenan (seger→slutskärm, död→game over, avhopp,
        // preview). Får aldrig läcka in i nästa skärm. No-op om de inte spelas.
        public void Exit(GameContext context)
        {
            if (!_isPaused) { StopAct4Music(); return; }

            _pausedMusic.AddRange(LevelMusic.Where(_services.Audio.IsPlaying));
            foreach (string music in _pausedMusic) _services.Audio.Pause(music);
        }

        private void StopAct4Music()
        {
            _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundAcceptanceIntro);
            _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundAcceptance);
        }

        // ── Slut-övergång (akt 4 → slutskärm) ─────────────────────────────────────
        // Rendering av BossFinaleTransition: en vit iris-in som växer bakom hjälten plus bossens
        // pixel-explosion. Ren rendering (som all annan DrawSelf-kod) — timing/kurvor ligger i den
        // testbara BossFinaleTransition; här översätts bara 0..1-värdena till pixlar.

        private const int FinaleEdgeBand = 3;   // bredd (px) på cirkelns dithrade ytterkant

        /// <summary>Ritar den växande vita cirkeln, centrerad på hjältens kropp, med en brusig
        /// (dithrad) ytterkant så den "äter" banan lite organiskt.</summary>
        private void DrawFinaleCircle(CameraView cam, GameContext context)
        {
            float growth = _boss.Finale!.CircleGrowth01;
            if (growth <= 0f || context.Player == null) return;

            int cx = ScreenPixel(context.Player.px + 0.5f, cam.OffsetX);   // centrera på kroppen
            int cy = ScreenPixel(context.Player.py + 0.5f, cam.OffsetY);

            // Maxradie = avstånd till hörnet längst bort → cirkeln täcker garanterat hela skärmen.
            int maxR = MaxCornerDistance(cx, cy, context.ScreenWidth, context.ScreenHeight);
            FillCircle(cx, cy, (int)(growth * maxR), RenderColor.White, FinaleEdgeBand);
        }

        /// <summary>
        /// Ritar en fylld cirkel via horisontella scanlines (FillRect per rad). Om
        /// <paramref name="ditherBand"/> &gt; 0 ditheras de yttersta pixlarna (avtagande sannolikhet
        /// utåt) → en brusig, "ätande" kant. Delas av slut-övergången och jätte-materialiseringen.
        /// </summary>
        private void FillCircle(int cx, int cy, int r, RenderColor color, int ditherBand)
        {
            if (r <= 0) return;
            int w = _rc.ScreenWidth;
            int h = _rc.ScreenHeight;
            int rSq = r * r;
            for (int y = Math.Max(0, cy - r); y <= Math.Min(h - 1, cy + r); y++)
            {
                int dy = y - cy;
                int half = (int)Math.Sqrt(rSq - dy * dy);

                int solid = ditherBand > 0 ? Math.Max(0, half - ditherBand) : half;
                int left  = Math.Max(0, cx - solid);
                int right = Math.Min(w - 1, cx + solid);
                if (right >= left)
                    _rc.FillRect(left, y, right - left + 1, 1, color);

                for (int e = solid + 1; e <= half && ditherBand > 0; e++)
                {
                    float pEdge = 1f - (float)(e - solid) / (ditherBand + 1);
                    int rx = cx + e;
                    if (rx >= 0 && rx < w && _rng.NextDouble() < pEdge) _rc.DrawPixel(rx, y, color);
                    int lx = cx - e;
                    if (lx >= 0 && lx < w && _rng.NextDouble() < pEdge) _rc.DrawPixel(lx, y, color);
                }
            }
        }

        /// <summary>Ritar bossens pixel-explosion — skärvor (cyan/magenta/vitt) som slungas radiellt
        /// utåt från där bossen stod, med utbredningen driven av poff-förloppet.</summary>
        private void DrawFinalePoff(CameraView cam, GameContext context)
        {
            if (!_boss.Finale!.BossPoffed) return;
            float p = _boss.Finale.PoffProgress01;
            if (p >= 1f) return;   // skärvorna har flugit ut → inget mer att rita

            var scarlet = context.ActiveObjects.OfType<DynamicCreatureMirrorScarlet>().FirstOrDefault();
            if (scarlet == null) return;

            int bx = ScreenPixel(scarlet.px + 0.5f, cam.OffsetX);
            int by = ScreenPixel(scarlet.py + 0.5f, cam.OffsetY);

            const int shards  = 48;
            const int maxDist = 26;
            for (int i = 0; i < shards; i++)
            {
                double ang   = i * (Math.PI * 2 / shards) + (_rng.NextDouble() - 0.5) * 0.3;
                double reach = maxDist * p * (0.55 + _rng.NextDouble() * 0.45);
                int sxp = bx + (int)(Math.Cos(ang) * reach);
                int syp = by + (int)(Math.Sin(ang) * reach);
                var col = _rng.Next(3) switch
                {
                    0 => new RenderColor(40, 230, 230),   // cyan
                    1 => new RenderColor(230, 40, 230),   // magenta
                    _ => RenderColor.White,
                };
                _rc.FillRect(sxp, syp, 2 + _rng.Next(0, 2), 2 + _rng.Next(0, 2), col);
            }
        }

        /// <summary>World- → skärm-pixel längs en axel (samma avrundning som DynamicGameObject.ToPixel).</summary>
        private static int ScreenPixel(float world, float cameraOffset)
            => (int)Math.Round((world - cameraOffset) * GameConstants.TileSize, MidpointRounding.AwayFromZero);

        /// <summary>Avstånd (px) från (cx,cy) till skärmens mest avlägsna hörn — cirkelns fulla radie.</summary>
        private static int MaxCornerDistance(int cx, int cy, int w, int h)
        {
            int dxMax = Math.Max(cx, w - 1 - cx);
            int dyMax = Math.Max(cy, h - 1 - cy);
            return (int)Math.Ceiling(Math.Sqrt((double)dxMax * dxMax + dyMax * dyMax));
        }

        // ── Akt 3: jätte-materialisering ──────────────────────────────────────────
        // Rendering av GiantMaterialization: en energiboll i jättens isblå/cyan-palett som byggs upp
        // och kollapsar, plus en cyan/magenta glitch-gnist-burst. Timing/kurvor ligger i den testbara
        // GiantMaterialization; här översätts bara 0..1-värdena till pixlar.

        private const float GiantMatRadiusTiles = 6.5f;   // bollens fulla radie ≈ jättens storlek
        // Koncentriska band, ytterst → innerst (jättens kalla palett med het kärna).
        private static readonly RenderColor[] GiantMatBands =
        {
            new RenderColor( 20,  60, 120),   // mörk isblå ytterkant
            new RenderColor( 60, 130, 200),   // isblå
            new RenderColor(120, 220, 240),   // ljus cyan
            new RenderColor(230, 255, 255),   // nästan vit kärna
        };
        private static readonly float[] GiantMatBandFracs = { 1.0f, 0.72f, 0.45f, 0.22f };

        /// <summary>Skärm-mitt för jätte-materialiseringen = jättens kommande kropp-centrum.</summary>
        private void GiantMatCenter(CameraView cam, IMapData map, out int cx, out int cy)
        {
            float gx = (map.Width - BossFight.GiantWidthTiles) / 2f + BossFight.GiantNudgeX;   // samma som spawn i BossFight.ManageGiant
            cx = ScreenPixel(gx + BossFight.GiantWidthTiles / 2f, cam.OffsetX);
            cy = ScreenPixel(BossFight.GiantAnchorY + 4f, cam.OffsetY);              // ungefär torso-centrum
        }

        /// <summary>Ritar energibollen (bakom jätten): koncentriska palett-band med pulserande radie
        /// och dithrad ytterkant. Växer i Charge, kollapsar i Reveal och avslöjar jätten.</summary>
        private void DrawGiantMaterializeGlow(CameraView cam, GameContext context)
        {
            var mat = _boss.GiantMaterialize;
            if (mat == null || context.CurrentLevel == null) return;
            float rad01 = mat.BallRadius01;
            if (rad01 <= 0f) return;

            GiantMatCenter(cam, context.CurrentLevel, out int cx, out int cy);

            // Subtil energi-puls medan den laddar (dämpas när gnist-bursten tar över).
            float pulse = 1f + 0.08f * (float)Math.Sin(mat.Elapsed * 25f) * (1f - mat.SparkProgress01);
            int rOuter = (int)(rad01 * pulse * GiantMatRadiusTiles * GameConstants.TileSize);
            if (rOuter <= 0) return;

            for (int b = 0; b < GiantMatBands.Length; b++)
                FillCircle(cx, cy, (int)(rOuter * GiantMatBandFracs[b]), GiantMatBands[b],
                           b == 0 ? FinaleEdgeBand : 0);   // brusig kant bara på ytterbandet
        }

        /// <summary>Ritar cyan/magenta glitch-gnistorna som flyger radiellt utåt när jätten
        /// framträder (ovanpå allt). Utbredningen drivs av materialiseringens gnist-förlopp.</summary>
        private void DrawGiantMaterializeSparks(CameraView cam, GameContext context)
        {
            var mat = _boss.GiantMaterialize;
            if (mat == null || context.CurrentLevel == null) return;
            float sp = mat.SparkProgress01;
            if (sp <= 0f || sp >= 1f) return;

            GiantMatCenter(cam, context.CurrentLevel, out int cx, out int cy);

            const int shards = 44;
            int reachMax = (int)(GiantMatRadiusTiles * 1.2f * GameConstants.TileSize);
            for (int i = 0; i < shards; i++)
            {
                double ang   = i * (Math.PI * 2 / shards) + (_rng.NextDouble() - 0.5) * 0.3;
                double reach = reachMax * sp * (0.5 + _rng.NextDouble() * 0.5);
                int sxp = cx + (int)(Math.Cos(ang) * reach);
                int syp = cy + (int)(Math.Sin(ang) * reach);
                var col = _rng.Next(2) == 0 ? new RenderColor(40, 230, 230)    // cyan
                                            : new RenderColor(230, 40, 230);   // magenta
                _rc.FillRect(sxp, syp, 2 + _rng.Next(0, 2), 2 + _rng.Next(0, 2), col);
            }
        }

        // ── Preview-hjälpmetod ───────────────────────────────────────────────────
        /// <summary>
        /// Avslutar preview-läget och återvänder till den EditorState som
        /// startade preview-sessionen.
        /// </summary>
        private void ReturnToEditor(GameContext context)
        {
            _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundGame);
            _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundFinalStage);

            var returnState = context.PreviewReturnState!;
            context.IsPreviewMode = false;
            context.PreviewReturnState = null;
            _services.StateManager.Transition(returnState, context);
        }

        private void ReturnToUserMaps(GameContext context)
        {
            _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundGame);
            _services.Audio.Stop(Global.GlobalNamespace.SoundRef.BGSoundFinalStage);
            context.UserMapSlotId = null;
            _services.StateManager.Transition(new UserMapsState(_services), context);
        }

        // ── Dialog-input ─────────────────────────────────────────────────────────
        private void HandleDialogInput()
        {
            if (_services.Input.IsConfirmPressed)
            {
                _services.Dialog.Dismiss();
                _services.Script.CompleteCurrentCommand();
                _services.Input.ButtonsHasGoneIdle = false;
            }
        }

        // ── Input ────────────────────────────────────────────────────────────────
        private void HandleInput(GameContext context, float elapsed)
        {
            var hero = (DynamicCreatureHero)context.Player!;

            // Akt 4: när hjälten kolliderat med spegeln (vinst triggad) fryses STYRNINGEN — man ska
            // inte kunna dra sig ur glitchen. Bara horisontell styrning nollas; vy behålls så hjälten
            // faller naturligt till marken om kontakten skedde i luften. Sekvensen spelar klart till slutet.
            if (context.BossPhase?.Outcome == BossOutcome.PlayerWon &&
                context.BossPhase.CurrentAct is BossAct.Acceptance or BossAct.Resolved)
            {
                hero.vx = 0f;
                return;
            }

            _bPower = _services.Input.IsRunDown || _services.Input.IsSelectDown;
            // Akt 4 (Spegeln): b-power avstängd — lugnt, avsiktligt tempo.
            if (context.BossPhase?.CurrentAct == BossAct.Acceptance) _bPower = false;

            hero.LookUp = _services.Input.IsUpDown;
            hero.LookDown = _services.Input.IsDownDown;

            // Hopp
            bool jumpDown = _services.Input.IsJumpDown || _services.Input.IsConfirmPressed;
            if (jumpDown)
            {
                if (_services.Input.JumpButtonDownReleaseOnce)
                    _jumpMemory = GameConstants.JumpBufferSeconds;

                if (_services.Input.JumpButtonState < 3)
                    _services.Input.JumpButtonState++;

                if ((hero.vy == 0 && _services.Input.JumpButtonDownRelease) ||
                    (_allowCoyoteTime && _services.Input.JumpButtonDownReleaseOnce) ||
                    _enemyJump > 0f)
                {
                    if (hero.vy != 0 && _allowCoyoteTime)
                        _tempMemCoyoteCounter++;

                    _services.Audio.Play(Global.GlobalNamespace.SoundRef.Jump);

                    hero.vy = GameConstants.JumpVelocity;
                    _services.Input.JumpButtonDownRelease = false;
                    _jumpMemory = 0f;
                    _enemyJump = 0f;
                }
                _services.Input.JumpButtonDownReleaseOnce = false;
            }
            else
            {
                _services.Input.JumpButtonDownReleaseOnce = true;
                _services.Input.JumpButtonState = 0;
                _services.Input.JumpButtonPressRelease = true;
                if (context.HeroLandedState != 0)
                {
                    _services.Input.JumpButtonDownRelease = true;
                    _services.Input.JumpButtonCounter = 0;
                }
            }

            if (_jumpMemory > 0f && hero.Grounded)
            {
                _tempMemJumpCounter++;
                hero.vy = GameConstants.JumpVelocity;
                _services.Input.JumpButtonDownRelease = false;
                _jumpMemory = 0f;
            }

            // Höger
            if (_services.Input.IsRightDown)
            {
                float acc = (hero.Grounded ? GameConstants.MoveAccelerationGround : GameConstants.MoveAccelerationAir) * elapsed;
                hero.vx += acc;
                float maxSpd = _bPower ? GameConstants.MaxSpeedPower : GameConstants.MaxSpeedNormal;
                if (hero.vx > maxSpd) hero.vx = maxSpd;
            }

            // Vänster
            if (_services.Input.IsLeftDown)
            {
                float acc = (-1f * (hero.Grounded ? GameConstants.MoveAccelerationGround : GameConstants.MoveAccelerationAir)) * elapsed;
                hero.vx += acc;
                float maxSpd = _bPower ? GameConstants.MaxSpeedPower : GameConstants.MaxSpeedNormal;
                if (hero.vx < -maxSpd) hero.vx = -maxSpd;
            }

            // Pause
            if (!_services.Input.ButtonsHasGoneIdle && _services.Input.IsIdle && !_services.Input.IsAnyKeyPressed)
                _services.Input.ButtonsHasGoneIdle = true;
            if (_services.Input.ButtonsHasGoneIdle && _services.Input.IsPausePressed)
            {
                _services.Input.ButtonsHasGoneIdle = false;
                if (context.IsPreviewMode)
                    ReturnToEditor(context);
                else if (context.UserMapSlotId != null)
                    ReturnToUserMaps(context);
                else
                {
                    _isPaused = true;
                    _services.StateManager.Transition(new PauseState(_services, PauseOrigin.Gameplay, this), context);
                }
                return;
            }

            // Idle-animation
            // IdleCounter normaliseras till 60 fps-ekvivalenta enheter (som DynamicItem._subTick)
            // så att fördröjningen är korrekt oavsett bildfrekvens.
            if (_services.Input.IsIdle && !_services.Input.IsAnyKeyPressed)
            {
                context.IdleCounter += elapsed * 60f;
                if (context.IdleCounter > GameConstants.IdleTimeout)
                {
                    hero.IsIdle = true;
                    // Lyft: applicera ett enda vertikalt impuls i starten av lyftzonen (220-221),
                    // låt sedan gravitation ta vid naturligt. Den gamla varianten (vy -= 20.1f*elapsed)
                    // tog ut sig nästan exakt mot GravityNormal i samma frame och gav ingen rörelse.
                    if (context.IdleCounter > 220 && context.IdleCounter < 245)
                    {
                        if (hero.vy >= -0.1f && hero.Grounded)
                            hero.vy = -2.0f;
                    }
                }
                if (context.IdleCounter > 250)
                {
                    context.IdleCounter = 0;
                    hero.IsIdle = false;
                }
            }
            else
            {
                context.IdleCounter = 0;
                if (hero.IsIdle) hero.IsIdle = false;
            }
        }

        // ── Fysik + kollision per objekt ──────────────────────────────────────────
        private void UpdateObject(DynamicGameObject obj, GameContext context, float elapsed)
        {
            var map = context.CurrentLevel!;
            float fBorder = GameConstants.CollisionBorderPrecision;

            // Gravitation
            float rjc = _rememberJumpCollision;
            PhysicsSystem.ApplyGravity(obj, obj.IsHero, _bPower, ref rjc, elapsed);
            _rememberJumpCollision = rjc;

            // Luftmotstånd
            bool isIcy = map.Name == MapName.MapSeven || map.Name == MapName.MapEight || map.Name == MapName.MapTen;
            bool anyDir = _services.Input.IsLeftDown || _services.Input.IsRightDown;
            PhysicsSystem.ApplyDrag(obj, _bPower, isIcy, anyDir, elapsed);

            if (obj.IsHero)
            {
                if (obj.vx < _maxL) _maxL = obj.vx;
                if (obj.vx > _maxR) _maxR = obj.vx;
            }

            if (PhysicsSystem.ClampVelocities(obj))
            {
                obj.detHarBallatUr = true;
                _detHarBallatUrLog = true;
            }

            float newX = obj.px + obj.vx * elapsed;
            float newY = obj.py + obj.vy * elapsed;

            if (obj.IsHero && _rememberJumpCollision > 0f)
                if (newY > obj.py) newY = obj.py;

            // Horisontell kollision (karta)
            if (obj.vx <= 0)
            {
                var (adjX, hitLeft) = CollisionSystem.ResolveHorizontal(obj.py, newX, obj.vx, fBorder, map);
                bool turnPatrol = false;
                if (hitLeft) { newX = adjX; if (obj is not DynamicCreatureEnemyFrost) obj.vx = 0; turnPatrol = true; }
                obj.OnWallCollision(ref newX, turnPatrol, true, map, fBorder);
            }
            else
            {
                var (adjX, hitRight) = CollisionSystem.ResolveHorizontal(obj.py, newX, obj.vx, fBorder, map);
                bool turnPatrol = false;
                if (hitRight) { if (obj is not DynamicCreatureEnemyFrost) { newX = adjX; obj.vx = 0; } turnPatrol = true; }
                obj.OnWallCollision(ref newX, turnPatrol, false, map, fBorder);
            }

            obj.Grounded = false;

            // Vertikal kollision (karta)
            if (obj.vy <= 0)
            {
                if (obj.IsHero) { _jumpMemory = 0f; _allowCoyoteTime = false; _fallCounter = 0f; if (context.HeroAirBornState < 3) context.HeroAirBornState++; }
                var (adjY, hitCeil, _) = CollisionSystem.ResolveVertical(newX, newY, obj.vy, map);
                if (hitCeil) { newY = adjY; obj.vy = 0; if (obj.IsHero && _rememberJumpCollision <= 0f) _rememberJumpCollision = GameConstants.CeilingBonkSeconds; }
                if (obj.IsHero) context.HeroLandedState = 0;
            }
            else
            {
                var (adjY, _, grounded) = CollisionSystem.ResolveVertical(newX, newY, obj.vy, map);
                if (grounded)
                {
                    newY = adjY; obj.vy = 0; obj.Grounded = true;
                    if (obj.IsHero)
                    {
                        _fallCounter = 0f; _allowCoyoteTime = true;
                        if (context.HeroLandedState < 3) context.HeroLandedState++;
                        if (context.HeroLandedState <= 1)
                            _services.Audio.Play(Global.GlobalNamespace.SoundRef.Land);
                    }
                }
                if (obj.IsHero)
                {
                    context.HeroAirBornState = 0;
                    if (_jumpMemory > 0f) _jumpMemory -= elapsed;
                    if (obj.vy > 1 && _fallCounter < GameConstants.CoyoteFallCapSeconds) _fallCounter += elapsed;
                    if (_fallCounter > GameConstants.CoyoteFallCutoffSeconds) _allowCoyoteTime = false;
                }
            }

            // AI: fast-detektion (no-op för de flesta, Frost overridar)
            obj.OnStuckCheck();

            // Dynamisk kollision (objekt vs objekt)
            float dx = newX, dy = newY;
            foreach (var other in context.ActiveObjects)
            {
                if (other == obj) continue;
                if (other.SolidVsDynamic && obj.SolidVsDynamic)
                    HandleDynamicCollision(obj, other, context, ref dx, ref dy);
                else if (obj.IsHero)
                    HandleHeroPickup(obj, other, context, dx);
            }

            if (!obj.detHarBallatUr)
            { obj.px = dx; obj.py = dy; }
            else if (_detHarBallatUrLog && obj is not DynamicItem)
                System.Diagnostics.Debug.WriteLine($"Position ej uppdaterad. {obj.Name} vx={obj.vx} vy={obj.vy}");

            obj.Update(elapsed, context.Player!);
        }

        // ── Dynamisk kollision ────────────────────────────────────────────────────
        private void HandleDynamicCollision(DynamicGameObject obj, DynamicGameObject other,
            GameContext context, ref float dx, ref float dy)
        {
            // Istapp mot jättens näve → krossas PÅ PLATS (som mot marken) i stället för att fastna/blockeras
            // på den (båda är icke-vänliga → vanlig kollision skulle bara knuffa). Hoppar över positions-
            // resolutionen så skärvorna lossnar där de möttes.
            if ((obj is DynamicCreatureBossIcicle || other is DynamicCreatureBossIcicle) &&
                (obj is DynamicCreatureGiantArm    || other is DynamicCreatureGiantArm) &&
                dx < other.px + 1f && dx + 1f > other.px &&
                dy < other.py + 1f && dy + 1f > other.py)
            {
                var ic = (obj as DynamicCreatureBossIcicle) ?? (DynamicCreatureBossIcicle)other;
                ic.Shatter();
                return;
            }

            // Horisontell krock
            if (dx < (other.px + 1f) && (dx + 1f) > other.px &&
                obj.py < (other.py + 1f) && (obj.py + 1f) > other.py)
            {
                if (obj.vx < 0)
                {
                    dx = other.px + 1f;
                    if (other.Friendly != obj.Friendly)
                    {
                        if (other.IsHero) DamageHero((Creature)obj, (Creature)other, "3");
                        else DamageHero((Creature)other, (Creature)obj, "2");
                    }
                }
                else
                {
                    dx = other.px - 1f;
                    if (other.Friendly != obj.Friendly)
                    {
                        if (other.IsHero) DamageHero((Creature)obj, (Creature)other, "2");
                        else DamageHero((Creature)other, (Creature)obj, "2");
                    }
                }

                if ((obj is DynamicCreatureEnemyWalrus || obj is DynamicCreatureEnemyFrost) && !other.Friendly)
                {
                    if (obj.Patrol == Enum.Actions.Right) { obj.Patrol = Enum.Actions.Left; obj.vx = -2; }
                    else { obj.Patrol = Enum.Actions.Right; obj.vx = 2; }
                }
            }

            // Vertikal krock
            if (dx < (other.px + 1f) && (dx + 1f) > other.px &&
                dy < (other.py + 1f) && (dy + 1f) > other.py)
            {
                if (obj.vy < 0)
                {
                    dy = other.py + 1f;
                    if (other.Friendly != obj.Friendly)
                    {
                        if (!other.Friendly)
                        { if (context.Player!.px > other.px) DamageHero((Creature)obj, (Creature)other, "1"); }
                        else
                        { if (!obj.IsHero) { context.Player!.vy = -5.5f; context.Player.Grounded = true; JumpDamage((Creature)context.Player, (Creature)obj, context); } }
                    }
                }
                else
                {
                    dy = other.py - 1f;
                    if (other.Friendly != obj.Friendly)
                    {
                        if (!other.Friendly)
                        {
                            if (other is DynamicCreatureBossIcicle)
                                DamageHero((Creature)other, (Creature)context.Player!, "1");
                            else
                            { context.Player!.vy = -5.5f; context.Player.Grounded = true; JumpDamage((Creature)context.Player, (Creature)other, context); }
                        }
                        else
                            DamageHero((Creature)obj, (Creature)context.Player!, "1");
                    }
                    // Akt 2: en svärm-kopia som landar ovanpå en annan hoppar sidledes av (sprider
                    // ut klungan i stället för att torna). Den ÖVRE kopian (obj) får impulsen.
                    else if (obj is DynamicCreatureSwarmCopy topCopy && other is DynamicCreatureSwarmCopy)
                        topCopy.OnStackedOn(other.px);
                }
            }
        }

        private void HandleHeroPickup(DynamicGameObject hero, DynamicGameObject other,
            GameContext context, float dx)
        {
            // Spegel-Scarlet är icke-solid i akt 4 men är ingen pickup — hennes interaktion
            // (sammansmältning/stamp) sköts i BossFight.ManageAcceptance.
            if (other is DynamicCreatureMirrorScarlet) return;

            if (dx < (other.px + 1f) && (dx + 1f) > other.px &&
                hero.py < (other.py + 1f) && (hero.py + 1f) > other.py)
            {
                if (hero.IsAttackable)
                    _services.Audio.Play(Global.GlobalNamespace.SoundRef.PickUp);

                if (other.CoinId > 0)
                    context.CollectedEnergiIds.Add(other.CoinId);

                context.CurrentLevel!.OnInteraction(context.ActiveObjects, other, Enum.NATURE.WALK);
                other.OnInteract(hero);
            }
        }

        // ── Skada / kollision-hjälpare ────────────────────────────────────────────
        private const int SpillPerFrame = 4;

        private void DamageHero(Creature assailant, Creature victim, string from = "")
        {
            _services.Audio.Play(Global.GlobalNamespace.SoundRef.DamageHero);

            if (victim == null || !victim.IsAttackable) return;


            int count = 0;
            victim.Health = HealthRemainingAfterDamage(assailant.DamageGiven, victim.Health, out count);


            _energiRain.RemainingToSpawn += count;
            _energiRain.StartPosX = victim.px;
            _energiRain.StartPosY = victim.py;
            _energiRain.MakeItRain = true;

            float tx = victim.px - assailant.px;
            float ty = victim.py - assailant.py;
            float d = (float)Math.Sqrt(tx * tx + ty * ty);
            if (d < 1) d = 1f;

            victim.KnockBack(tx / d, ty / d - 1f, 0.3f);

            // Bossar drar sig ur efter att ha gett skada → bryter loop där spelaren annars fastnar
            // i upprepade träffar. Scarlet (akt 1): under en platå. Svärm-kopior (akt 2): hela
            // klungan backar en aning så hjälten kommer loss ur högen.
            if (victim.IsHero)
            {
                if (assailant is DynamicCreatureMirrorScarlet dealer)         dealer.OnDealtDamage(victim.px);
                else if (assailant is DynamicCreatureSwarmCopy swarmDealer)   swarmDealer.OnDealtDamage(victim.px);
                else if (assailant is DynamicCreatureBossIcicle icicle)       icicle.Shatter();   // krossas mot hjälten, som mot marken
                else if (assailant is DynamicCreatureGiantArm arm)            arm.RecoilNow();    // näven studsar tillbaka direkt → ingen mosning
            }

            if (victim.IsHero) victim.SolidVsDynamic = true;
            else victim.OnInteract(assailant);
        }

        private int HealthRemainingAfterDamage(int damageGivenValue, int healthBeforeDamage, out int numberOfEnergyToSpawn)
        {
            int calculatedDamage = CalculateDamage(damageGivenValue, healthBeforeDamage);
            int healthRemaining = healthBeforeDamage - calculatedDamage;
            numberOfEnergyToSpawn = RemainingEnergyToSpawn(calculatedDamage, healthRemaining);
            return healthRemaining;
        }

        private int CalculateDamage(int damageGivenValue, int healthBeforeDamage)
        {
            int calculatedDamage = damageGivenValue;
            if (damageGivenValue >= healthBeforeDamage)
            {
                // Låg hälsa. Kommer troligen dö.
                // Om mer än 1 i hälsa så ska vi ge en liten chans till överlevnad, annars toast. 
                if (healthBeforeDamage > 1)
                {
                    if (IsLucky())
                    {
                        // Låt undkomma med 1 i hälsa.
                        calculatedDamage = (healthBeforeDamage - 1);
                    }
                }

                return calculatedDamage;
            }

            if (healthBeforeDamage <= damageGivenValue * 2)
            {
                // Lite mer hälsa än fienden delar ut. Ge minimum skada PLUS eventuellt lite till. 
                int min = damageGivenValue;
                int max = damageGivenValue + (damageGivenValue / 2);
                calculatedDamage = _rng.Next(min, max);
            }
            else
            {
                // Vanlig skada för relativt hög hälsa.
                int min = damageGivenValue;
                int max = damageGivenValue * 2;
                calculatedDamage = _rng.Next(min, max);
            }

            return calculatedDamage;
        }

        private bool IsLucky()
        {
            // Dra ett tal i [0, LuckyChanceDenominator). Exakt ett utfall räknas som "tur"
            // → 1 av LuckyChanceDenominator chans.
            int luckyNumber = _rng.Next(GameConstants.LuckyChanceDenominator);
            return luckyNumber == GameConstants.LuckyChanceDenominator - 1;
        }
        
        /// <summary>
        /// Avgör hur många (uppsamlingsbara) energi-klot som kastas ut när hjälten tar skada.
        ///
        /// Antalet slumpas i intervallet [skada/2, skada) och kapas sedan av hjältens
        /// kvarvarande hälsa. Två egenskaper följer av detta:
        ///
        ///  • Antalet är ALLTID mindre än skadan som togs (när skada &gt; 0). Även om spelaren
        ///    plockar upp varenda utkastad energi nettoförlorar spelaren minst 1 hälsa — en träff
        ///    kan aldrig bli "gratis".
        ///  • Nära döden (lågt healthRemaining) kapas kaskaden ned mot noll: lite hälsa kvar
        ///    innebär lite energi att spilla.
        /// </summary>
        /// <param name="damageGiven">Faktiskt utdelad skada denna träff (ej fiendens rå-DamageGiven).</param>
        /// <param name="healthRemaining">Hjältens hälsa efter att skadan dragits av.</param>
        private int RemainingEnergyToSpawn(int damageGiven, int healthRemaining)
        {
            int n = damageGiven;
            int health = Math.Max(0, healthRemaining);
            int min = n / 2 >= health ? health : n / 2;
            int max = n >= health ? health : n;
            int count = min >= max ? min : _rng.Next(min, max);
            return count;
        }

        private void JumpDamage(Creature assailant, Creature victim, GameContext context)
        {
            _services.Audio.Play(Global.GlobalNamespace.SoundRef.Damage);

            if (_boss.HandleStomp(assailant, victim, context, out bool opensJumpWindow))
            {
                if (opensJumpWindow) _enemyJump = GameConstants.EnemyStompWindowSeconds;
                return;
            }

            if (!victim.IsIndestructible)
            {
                victim.Health = 0; victim.Redundant = true; victim.RemoveCount = 1; _enemyJump = GameConstants.EnemyStompWindowSeconds;
            }
        }

        private void MakeItRainEnergi(GameContext context)
        {
            const int whenCollectable = 35; // ~0.6 sekunder skydd (normaliserat till 60 fps-ekvivalenta frames)
            float sx = _energiRain.StartPosX, sy = _energiRain.StartPosY;

            int toSpawn = Math.Min(SpillPerFrame, _energiRain.RemainingToSpawn);
            for (int i = 0; i < toSpawn; i++)
                context.ActiveObjects.Add(new DynamicItem(sx, sy, _services.Assets.GetItem(ItemRef.Energi)!, whenCollectable));

            _energiRain.RemainingToSpawn -= toSpawn;
            if (_energiRain.RemainingToSpawn == 0)
                _energiRain.MakeItRain = false;
        }
    }
}
