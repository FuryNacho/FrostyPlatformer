#nullable enable
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Input;
using FrostyPlatformer.Core;
using FrostyPlatformer.Engine.MonoGame;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// När ett tryck på hoppknappen ger ett hopp. Kör det riktiga GameplayState och den riktiga
    /// knappläsningen med ett fejkat tangentbord, i 60 och 144 bilder per sekund. Långa bilder (20 och 25 per sekund)
    /// delas i logiksteg precis som i Program.
    /// </summary>
    [TestClass]
    public class JumpRulesTests
    {
        private const int   FloorRow  = 13;
        private const float OnFloor   = FloorRow - 1f;
        private const float DropFrom  = OnFloor - 4f;
        private const float StartX    = 10f;
        private const float IdleRound = 250f / 60f;   // sekunder tills räknaren för vingflaxet börjar om
        private const float StompBounce = -5.5f;
        private const float LongWait  = 1.5f;   // sekunder, räcker för ett helt hopp

        private static readonly Keys[] None = Array.Empty<Keys>();

        private readonly FakeAudioSystem  _audio   = new();
        private readonly GameStateManager _states  = new();
        private readonly GameContext      _context = new();
        private readonly DynamicCreatureHero _hero = new() { Health = 50 };
        private Keys[] _keys = None;
        private int _fps = 60;

        // ── Tryck i luften, före landningen ──────────────────────────────────────

        [TestMethod]
        [DataRow(60,  Keys.Space)]
        [DataRow(144, Keys.Space)]
        [DataRow(60,  Keys.Up)]
        [DataRow(144, Keys.Up)]
        [DataRow(20,  Keys.Space)]
        [DataRow(25,  Keys.Enter)]
        public void PressedTooEarlyAndHeld_NeverJumps(int fps, Keys key)
        {
            FallAndPress(fps, secondsBefore: 0.3f, tap: false, key);
            Run(LongWait, key);

            AssertStandsWithoutJumping();
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        [DataRow(20)]
        [DataRow(25)]
        public void PressedTooEarlyAndHeld_JumpsAfterReleaseAndNewPress(int fps)
        {
            FallAndPress(fps, secondsBefore: 0.3f, tap: false);
            Run(0.2f, Keys.Space);
            Step(None);
            Step(Keys.Space);

            AssertJumpedNow();
        }

        // Tiden räknas från bilden där trycket syns till slutet av bilden där hjälten landar.
        [TestMethod]
        [DataRow(60,  false)]
        [DataRow(60,  true)]
        [DataRow(144, false)]
        [DataRow(144, true)]
        public void PressedExactlyAtTheLimit_JumpsOnLanding(int fps, bool tap)
        {
            FallAndPress(fps, FramesInWindow(fps), tap);
            Step(tap ? None : new[] { Keys.Space });

            AssertJumpedNow();
        }

        [TestMethod]
        [DataRow(60,  false)]
        [DataRow(60,  true)]
        [DataRow(144, false)]
        [DataRow(144, true)]
        public void PressedOneFrameBeforeTheLimit_NeverJumps(int fps, bool tap)
        {
            FallAndPress(fps, FramesInWindow(fps) + 1, tap);
            Run(LongWait, tap ? None : new[] { Keys.Space });

            AssertStandsWithoutJumping();
        }

        [TestMethod]
        [DataRow(60,  false)]
        [DataRow(60,  true)]
        [DataRow(144, false)]
        [DataRow(144, true)]
        public void PressedJustBeforeLanding_JumpsOnce_WithOneSound(int fps, bool tap)
        {
            FallAndPress(fps, framesBefore: 2, tap);
            Step(tap ? None : new[] { Keys.Space });
            AssertJumpedNow();

            Run(LongWait, tap ? None : new[] { Keys.Space });
            Assert.AreEqual(1, Jumps);
            Assert.AreEqual(OnFloor, _hero.py);
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        [DataRow(20)]
        [DataRow(25)]
        public void HeldSinceTheJumpBefore_DoesNotJumpAgain(int fps)
        {
            StandOnFloor(fps);
            Run(LongWait, Keys.Space);

            Assert.AreEqual(1, Jumps);
            Assert.AreEqual(OnFloor, _hero.py);
        }

        // Hjälten är nästan uppe på kanten, på väg uppåt men strax på väg ner igen.
        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        public void TappedLateOnTheWayUp_JumpsWhenLandingRightAfter(int fps)
        {
            StandOnFloor(fps);
            _hero.py = OnFloor - 0.005f;
            _hero.vy = -0.7f;
            Step(None);

            Step(Keys.Space);
            Assert.IsTrue(_hero.vy < 0f, "Trycket ska komma på uppvägen.");
            int frames = 1 + StepUntilGrounded(None);
            Assert.IsTrue(frames <= FramesInWindow(fps), $"Landade efter {frames} bilder.");
            Step(None);

            AssertJumpedNow();
        }

        // ── Vingflaxet ───────────────────────────────────────────────────────────

        // Hjälten flaxar en stund i varje runda när spelaren inte rör något. Ett tryck ska ge hopp vilken bild det än kommer.
        [TestMethod]
        [DataRow(60,  false)]
        [DataRow(60,  true)]
        [DataRow(144, false)]
        [DataRow(144, true)]
        public void PressedAnyFrameOfIdleRound_JumpsOnceFromFloor(int fps, bool tap)
        {
            var missed = Enumerable.Range(0, (int)(IdleRound * fps)).Where(frame => !JumpsFromFloorAfterIdling(fps, frame, tap)).ToList();

            Assert.AreEqual(0, missed.Count, "Inget hopp efter tryck på bild " + string.Join(" ", missed));
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        public void PressedDuringFlap_ThenFallingOffLedge_DoesNotJump(int fps)
        {
            Start(fps, OnFloor - 4f, (x, y) => y == FloorRow - 4 && x < StartX + 1);
            _hero.px = StartX + 0.95f;
            StepUntilFlapping();
            Step(Keys.Right, Keys.Space);
            Run(LongWait, Keys.Right);

            AssertStandsWithoutJumping();
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        public void PressedDuringFlap_ThenKnockedAway_DoesNotJump(int fps)
        {
            StandOnFloor(fps);
            StepUntilFlapping();
            Step(Keys.Space);
            _hero.KnockBack(0f, -2f, 0.3f);
            Run(LongWait, None);

            AssertStandsWithoutJumping();
        }

        // ── Taket ────────────────────────────────────────────────────────────────

        // Banans tak är 1,5 ruta upp, mitt i hoppet. Ett nytt tryck i luften ska inte märkas alls.
        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        [DataRow(20)]
        [DataRow(25)]
        public void PressedInTheAirAndHeldIntoCeiling_ChangesNothing(int fps)
        {
            float[] expected = JumpIntoCeiling(fps, pressAgain: false);
            float[] actual   = JumpIntoCeiling(fps, pressAgain: true);

            CollectionAssert.AreEqual(expected, actual);
            Assert.AreEqual(1, Jumps);
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        [DataRow(20)]
        [DataRow(25)]
        public void StandingUnderLowCeiling_SoundsOncePerPress(int fps)
        {
            StandOnFloor(fps, LowCeiling(FloorRow - 2));

            Step(Keys.Space);
            Assert.AreEqual(1, Jumps, "Ljudet hörs även när det inte finns plats att hoppa.");
            Run(LongWait, Keys.Space);
            Assert.AreEqual(1, Jumps);
            Assert.AreEqual(OnFloor, _hero.py);

            Step(None);
            Step(Keys.Space);
            Assert.AreEqual(2, Jumps);
        }

        // ── Det som ska vara som förut ───────────────────────────────────────────

        [TestMethod]
        [DataRow(60,  Keys.Space, 2.085f)]
        [DataRow(144, Keys.Space, 2.130f)]
        [DataRow(60,  Keys.Up,    2.085f)]
        [DataRow(144, Keys.Up,    2.130f)]
        [DataRow(60,  Keys.Enter, 2.085f)]
        [DataRow(144, Keys.Enter, 2.130f)]
        public void PressedOnFloor_JumpsSameFrame_ToSameHeight(int fps, Keys key, float height)
        {
            StandOnFloor(fps);
            Step(key);
            AssertJumpedNow();

            float top = _hero.py;
            for (int i = 0; i < fps * LongWait; i++) { Step(key); top = Math.Min(top, _hero.py); }

            Assert.AreEqual(height, OnFloor - top, 0.002f);
            Assert.AreEqual(1, Jumps);
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        public void JustAfterLedge_JumpsInTheAir(int fps)
        {
            WalkOffLedge(fps);
            Run(0.03f, Keys.Right);
            Assert.IsFalse(_hero.Grounded);
            Step(Keys.Right, Keys.Space);

            AssertJumpedNow();
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        public void TooLongAfterLedge_DoesNotJump(int fps)
        {
            WalkOffLedge(fps);
            Run(0.12f, Keys.Right);
            Step(Keys.Right, Keys.Space);
            Run(LongWait, None);

            AssertStandsWithoutJumping();
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        public void StompWithJumpHeld_JumpsFromEnemy_HoweverOldThePressIs(int fps)
        {
            FallOnto(fps, new DynamicCreatureEnemyWalrus { px = StartX, py = OnFloor });
            HoldUntilStomp();
            Step(Keys.Space);

            AssertJumpedNow();
        }

        // Trycket strax före stampen ger hoppet från fienden. Då är chansen förbrukad.
        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        public void TappedJustBeforeStomp_JumpsOnce_EvenIfPressedAgain(int fps)
        {
            FallOnto(fps, new DynamicCreatureEnemyWalrus { px = StartX, py = OnFloor });
            while (_hero.py < OnFloor - 1.2f) Step(None);
            Step(Keys.Space);
            do Step(None); while (_hero.vy > 0f);
            Assert.AreEqual(StompBounce, _hero.vy);
            Step(None);
            AssertJumpedNow();

            Step(Keys.Space);
            Assert.AreEqual(1, Jumps);
        }

        // En stamp sätter Grounded i luften. Spegeln ger inget extrahopp, och ett gammalt tryck ska inte göra det heller.
        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        public void StompOnMirrorWithOldPress_OnlyBounces(int fps)
        {
            FallOnto(fps, new DynamicCreatureMirrorScarlet { px = StartX, py = OnFloor, IsAttackable = true });
            HoldUntilStomp();
            Assert.IsTrue(_hero.Grounded);
            Run(0.4f, Keys.Space);

            Assert.AreEqual(0, Jumps);
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        [DataRow(20)]
        [DataRow(25)]
        public void SecondJumpButton_JumpsWhileFirstIsHeld(int fps)
        {
            StandOnFloor(fps);
            Run(LongWait, Keys.Space);
            Step(Keys.Space, Keys.Up);
            Assert.AreEqual(2, Jumps);

            Run(LongWait, Keys.Space, Keys.Up);
            Assert.AreEqual(2, Jumps);
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        [DataRow(20)]
        [DataRow(25)]
        public void EnterInTheSameFrameAsSpaceIsReleased_Jumps(int fps)
        {
            StandOnFloor(fps);
            Run(LongWait, Keys.Space);
            Step(Keys.Enter);

            Assert.AreEqual(2, Jumps);
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        [DataRow(20)]
        [DataRow(25)]
        public void EnterWhileSpaceIsHeld_DoesNotJump(int fps)
        {
            StandOnFloor(fps);
            Run(LongWait, Keys.Space);
            Run(LongWait, Keys.Space, Keys.Enter);

            Assert.AreEqual(1, Jumps);
        }

        // Samma knapp startar banan från världskartan och hoppar.
        [TestMethod]
        [DataRow(60,  Keys.Space)]
        [DataRow(144, Keys.Space)]
        [DataRow(60,  Keys.Enter)]
        [DataRow(144, Keys.Enter)]
        [DataRow(20,  Keys.Space)]
        [DataRow(20,  Keys.Enter)]
        public void HeldWhenLevelStarts_DoesNotJumpUntilPressedAgain(int fps, Keys key)
        {
            _keys = new[] { key };
            Start(fps, OnFloor);
            Run(LongWait, key);
            Assert.AreEqual(0, Jumps);

            Step(None);
            Step(key);
            AssertJumpedNow();
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        [DataRow(20)]
        [DataRow(25)]
        public void HeldWhenPauseCloses_DoesNotJumpUntilPressedAgain(int fps)
        {
            StandOnFloor(fps);
            Step(Keys.P);
            Step(None);
            Assert.IsInstanceOfType(_states.Current, typeof(PauseState));
            Run(0.2f, None);

            Run(0.5f, Keys.Space);
            Assert.IsInstanceOfType(_states.Current, typeof(GameplayState));
            Assert.AreEqual(0, Jumps);

            Step(None);
            Step(Keys.Space);
            AssertJumpedNow();
        }

        // ── Långsamma datorer ────────────────────────────────────────────────────

        // Banorna är byggda för hopp på 2 rutor.
        [TestMethod]
        [DataRow(20)]
        [DataRow(25)]
        [DataRow(28)]
        public void LongFrames_AreSplit_SoTheJumpReachesTwoTiles(int fps)
        {
            float whole = JumpHeight(fps, StepWithoutSplitting);
            float split = JumpHeight(fps, Step);

            Assert.IsTrue(whole < 2f, $"Utan uppdelning: {whole}. Räcker det behövs inte FrameSteps.");
            Assert.IsTrue(split >= 2f, $"Med uppdelning: {split}");
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────────

        private int Jumps => _audio.PlayCalls.Count(s => s == SoundRef.Jump);

        private static int FramesInWindow(int fps) => (int)Math.Round(GameConstants.JumpBufferSeconds * fps);

        private void AssertJumpedNow()
        {
            float firstFrame = GameConstants.JumpVelocity + GameConstants.GravityNormal / _fps;
            Assert.AreEqual(firstFrame, _hero.vy, 0.001f, "Hoppet ska börja den här bilden.");
            Assert.AreEqual(1, Jumps, "Ett hopp, ett ljud.");
        }

        private void AssertStandsWithoutJumping()
        {
            Assert.AreEqual(0, Jumps);
            Assert.AreEqual(OnFloor, _hero.py);
            Assert.IsTrue(_hero.Grounded);
        }

        private bool JumpsFromFloorAfterIdling(int fps, int idleFrames, bool tap)
        {
            Start(fps, OnFloor);
            for (int i = 0; i < idleFrames; i++) Step(None);

            Keys[] keys = { Keys.Space };
            float before;
            int framesLeft = fps / 2;
            do
            {
                before = _hero.py;
                Step(keys);
                if (tap) keys = None;
            }
            while (Jumps == 0 && --framesLeft > 0);

            return Jumps == 1 && before == OnFloor && _hero.vy < GameConstants.JumpVelocity / 2f;
        }

        private void StepUntilFlapping()
        {
            StepUntilGrounded(None);
            while (_hero.Grounded) Step(None);
        }

        private void FallAndPress(int fps, float secondsBefore, bool tap, Keys key = Keys.Space)
            => FallAndPress(fps, (int)Math.Round(secondsBefore * fps), tap, key);

        /// <summary>Faller till golvet. Trycker så många bilder före landningen, landningsbilden inräknad.</summary>
        private void FallAndPress(int fps, int framesBefore, bool tap, Keys key = Keys.Space)
        {
            Start(fps, DropFrom);
            int landing = StepUntilGrounded(None);

            Start(fps, DropFrom);
            for (int i = 0; i < landing - framesBefore; i++) Step(None);
            Step(key);
            StepUntilGrounded(tap ? None : new[] { key });
            Assert.AreEqual(0, Jumps, "Hoppet kommer bilden efter landningen.");
        }

        private int StepUntilGrounded(params Keys[] keys)
        {
            int frames = 0;
            while (!_hero.Grounded) { Step(keys); frames++; }
            return frames;
        }

        private float[] JumpIntoCeiling(int fps, bool pressAgain)
        {
            StandOnFloor(fps, LowCeiling(FloorRow - 3));
            Step(Keys.Space);
            Step(None);
            return Enumerable.Range(0, fps).Select(_ =>
            {
                Step(pressAgain ? new[] { Keys.Space } : None);
                return _hero.py;
            }).ToArray();
        }

        private void WalkOffLedge(int fps)
        {
            const int ledgeEnd = 12;
            Start(fps, OnFloor - 4f, (x, y) => y == FloorRow - 4 && x < ledgeEnd);
            StepUntilGrounded(None);
            while (_hero.Grounded) Step(Keys.Right);
        }

        private void FallOnto(int fps, DynamicGameObject enemy)
        {
            Start(fps, OnFloor - 1.8f);
            _context.ActiveObjects.Add(enemy);
        }

        private void HoldUntilStomp()
        {
            do Step(Keys.Space); while (_hero.vy > 0f);
            Assert.AreEqual(StompBounce, _hero.vy, "Hjälten ska ha stampat, inte landat.");
            Assert.AreEqual(0, Jumps);
        }

        private void StandOnFloor(int fps, Func<int, int, bool>? alsoSolid = null)
        {
            Start(fps, OnFloor, alsoSolid);
            StepUntilGrounded(None);
            Run(0.1f, None);
        }

        private static Func<int, int, bool> LowCeiling(int row) => (_, y) => y == row;

        private void Start(int fps, float y, Func<int, int, bool>? alsoSolid = null)
        {
            _fps = fps;
            _audio.PlayCalls.Clear();
            _hero.px = StartX;
            _hero.py = y;
            _hero.vx = _hero.vy = 0f;
            _hero.Grounded = false;
            _context.Player = _hero;
            _context.IdleCounter = 0;
            _context.CurrentLevel = CreateMap(alsoSolid ?? ((_, _) => false));
            _context.ActiveObjects.Clear();
            _context.ActiveObjects.Add(_hero);
            _states.SetInitial(new GameplayState(CreateServices()), _context);
        }

        private GameServices CreateServices() => new(
            input: new MonoGameInputProvider(() => true, () => new KeyboardState(_keys), () => default, () => default),
            camera: new CameraSystem(), tileRenderer: null!, renderContext: new FakeRenderContext(),
            stateManager: _states, audio: _audio, score: null!, script: new FakeScriptSystem(),
            settings: new FakeSettingsService(), assets: null!, gameMaps: null!, userMaps: null!,
            dialog: new FakeDialogSystem(), worldMap: new FakeWorldMapSystem(),
            saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: null!,
            changeMap: (_, _, _) => { }, reset: null!, exitGame: null!, setScreenMode: null!,
            stageProgress: new StageProgress(new FakeSettingsService()), effectsRandom: new Random(1));

        private static Map CreateMap(Func<int, int, bool> alsoSolid)
        {
            const int width = 40, height = 16;
            var map = new Map();
            map.Create(new CreateObj
            {
                name = "testbana",
                levelObj = new LevelObj
                {
                    Width = width, Height = height, TileIndex = new int[width * height],
                    AttributeIndex = Enumerable.Range(0, width * height)
                        .Select(i => i / width >= FloorRow || alsoSolid(i % width, i / width) ? 1 : 0).ToArray(),
                },
            });
            return map;
        }

        private void Run(float seconds, params Keys[] keys)
        {
            for (int i = 0; i < (int)Math.Round(seconds * _fps); i++) Step(keys);
        }

        private void Step(params Keys[] keys)
        {
            _keys = keys;
            var steps = new FrameSteps(1f / _fps);
            for (int i = 0; i < steps.Count; i++) _states.Update(_context, steps.Elapsed);
        }

        private void StepWithoutSplitting(params Keys[] keys)
        {
            _keys = keys;
            _states.Update(_context, 1f / _fps);
        }

        private float JumpHeight(int fps, Action<Keys[]> step)
        {
            StandOnFloor(fps);
            float top = _hero.py;
            for (int i = 0; i < fps * LongWait; i++) { step(new[] { Keys.Space }); top = Math.Min(top, _hero.py); }

            Assert.AreEqual(1, Jumps);
            return OnFloor - top;
        }
    }
}
