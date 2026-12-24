#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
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
    /// specifika fält (BPower, enemyJump m.fl.) som tidigare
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
        // _rememberJumpCollision, _jumpBuffer, _fallCounter och _enemyJump är tidsbaserade
        // "grace"-fönster i sekunder (räknas ned/upp med elapsed), inte frame-räknare —
        // se GameConstants.*Seconds. Det gör spelkänslan frame-rate-oberoende.
        private bool _bPower;
        private float _rememberJumpCollision;
        private readonly JumpBuffer _jumpBuffer = new();
        private float? _flapGroundY;   // marken som vingflaxet lyfte hjälten från, null när han inte flaxar
        private float _fallCounter;
        private bool _allowCoyoteTime;
        private bool _detHarBallatUrLog;

        // Fiende-AI
        private float _enemyJump;

        // Slumpen är EN serie som delas av skadan, slutbossen och ritningen.
        private readonly Random _rng = GameRandom.Create(nameof(GameplayState));

        // Skadan hjälten tar och energi-regnet efteråt.
        private readonly HeroDamage _heroDamage;

        // Slutbossens strid. Gör inget på andra banor än boss-arenan.
        private readonly BossFight _boss;
        private readonly BossFightRenderer _bossRenderer;

        // Krockar mellan objekt. Väggar och golv räknas ut i UpdateObject.
        private readonly ObjectCollisions _collisions;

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
            _heroDamage = new HeroDamage(services, _rng);
            _boss = new BossFight(services, _rng, _heroDamage);
            _bossRenderer = new BossFightRenderer(_rc, _rng, _boss);
            _collisions = new ObjectCollisions(services, _heroDamage, _boss);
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
            _services.StageProgress.ClearEnergyCleanupRequest();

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
            _services.Input.JumpButtonDownReleaseOnce = false;
            _services.Input.JumpButtonState           = 0;
            _services.Input.ButtonsHasGoneIdle        = false;
            _jumpBuffer.Forget();
            _flapGroundY = null;
            _allowCoyoteTime = false;
        }

        public void Update(GameContext context, float elapsed)
        {
            _services.Script.Tick();

            if (_services.StageProgress.TakeEnergyCleanupRequest())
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
            UpdateJumpBuffer(context.Player!, elapsed);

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
            _heroDamage.Update(context);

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
                    _bossRenderer.DrawFinaleCircle(cam, context);

                // Akt 3: jätte-materialiseringens energiboll ritas BAKOM objekten → jätten framträder
                // ur glöden (och bollen kollapsar bakom henne).
                if (_boss.GiantMaterialize != null)
                    _bossRenderer.DrawGiantMaterializeGlow(cam, context);

                foreach (var obj in context.ActiveObjects)
                    obj.DrawSelf(_rc, cam.OffsetX, cam.OffsetY);

                // Bossens pixel-explosion ritas ovanpå allt — glitchen blir en liten poff.
                if (_boss.Finale != null)
                    _bossRenderer.DrawFinalePoff(cam, context);

                // Jätte-materialiseringens glitch-gnistor flyger ovanpå allt vid framträdandet.
                if (_boss.GiantMaterialize != null)
                    _bossRenderer.DrawGiantMaterializeSparks(cam, context);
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

            HandleJump(hero);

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
                        {
                            hero.vy = -2.0f;
                            _flapGroundY = hero.py;
                        }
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

        // ── Hopp ─────────────────────────────────────────────────────────────────
        // För spelaren står hjälten på marken även när vingflaxet lyfter honom en aning. Därför åldras
        // inget tryck förrän han landat. Knuffas han undan eller faller från en kant gäller den vanliga gränsen.
        private void UpdateJumpBuffer(DynamicGameObject hero, float elapsed)
        {
            if (hero.Grounded || !hero.Controllable || hero.py > _flapGroundY) _flapGroundY = null;
            if (_flapGroundY == null) _jumpBuffer.Advance(elapsed);
        }

        private void HandleJump(DynamicCreatureHero hero)
        {
            var input = _services.Input;
            bool isDown = input.IsJumpDown || input.IsConfirmPressed;

            // Ett tryck räknas en gång. Knappen måste släppas innan nästa.
            bool isNewPress = isDown && input.JumpButtonDownReleaseOnce;
            input.JumpButtonDownReleaseOnce = !isDown;
            if (isNewPress) _jumpBuffer.Press();

            if (!isDown) input.JumpButtonState = 0;
            else if (input.JumpButtonState < 3) input.JumpButtonState++;

            // Grounded och inte vy == 0: farten är noll även när huvudet slår i taket.
            bool fromGround = hero.Grounded && _jumpBuffer.HasRecentPress;
            bool afterLedge = isNewPress && _allowCoyoteTime;
            bool fromStomp  = isDown && _enemyJump > 0f;
            if (fromGround || afterLedge || fromStomp) Jump(hero);
        }

        private void Jump(DynamicCreatureHero hero)
        {
            _services.Audio.Play(Global.GlobalNamespace.SoundRef.Jump);
            hero.vy = GameConstants.JumpVelocity;
            _jumpBuffer.Forget();
            _flapGroundY = null;
            _enemyJump = 0f;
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
            bool anyDir = _services.Input.IsLeftDown || _services.Input.IsRightDown;
            PhysicsSystem.ApplyDrag(obj, _bPower, map.IsIcy, anyDir, elapsed);

            if (PhysicsSystem.ClampVelocities(obj))
            {
                obj.detHarBallatUr = true;
                _detHarBallatUrLog = true;
            }

            float newX = obj.px + obj.vx * elapsed;
            float newY = obj.py + obj.vy * elapsed;

            if (obj.IsHero && _rememberJumpCollision > 0f)
                if (newY > obj.py) newY = obj.py;

            // Horisontell kollision (karta). Den som inte stannar vid väggar behåller farten åt båda
            // hållen, men ställs intill väggen här bara åt vänster. Så har det alltid varit, låt det vara så.
            if (obj.vx <= 0)
            {
                var (adjX, hitLeft) = CollisionSystem.ResolveHorizontal(obj.py, newX, obj.vx, fBorder, map);
                bool turnPatrol = false;
                if (hitLeft) { newX = adjX; if (obj.StopsAtWalls) obj.vx = 0; turnPatrol = true; }
                obj.OnWallCollision(ref newX, turnPatrol, true, map, fBorder);
            }
            else
            {
                var (adjX, hitRight) = CollisionSystem.ResolveHorizontal(obj.py, newX, obj.vx, fBorder, map);
                bool turnPatrol = false;
                if (hitRight) { if (obj.StopsAtWalls) { newX = adjX; obj.vx = 0; } turnPatrol = true; }
                obj.OnWallCollision(ref newX, turnPatrol, false, map, fBorder);
            }

            obj.Grounded = false;

            // Vertikal kollision (karta)
            if (obj.vy <= 0)
            {
                if (obj.IsHero) { _allowCoyoteTime = false; _fallCounter = 0f; if (context.HeroAirBornState < 3) context.HeroAirBornState++; }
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
                {
                    if (_collisions.HandleDynamicCollision(obj, other, context, ref dx, ref dy))
                        _enemyJump = GameConstants.EnemyStompWindowSeconds;
                }
                else if (obj.IsHero)
                    _collisions.HandleHeroPickup(obj, other, context, dx);
            }

            if (!obj.detHarBallatUr)
            { obj.px = dx; obj.py = dy; }
            else if (_detHarBallatUrLog && obj is not DynamicItem)
                System.Diagnostics.Debug.WriteLine($"Position ej uppdaterad. {obj.Name} vx={obj.vx} vy={obj.vy}");

            obj.Update(elapsed, context.Player!);
        }
    }
}
