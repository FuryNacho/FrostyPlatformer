#nullable enable
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Microsoft.Xna.Framework.Input;
using FrostyPlatformer.Core;
using FrostyPlatformer.Engine.MonoGame;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// När spegeln i akt 1 vaknar: spelaren rör inte kontrollen (cirka 4 s), senast efter 13 s,
    /// eller så fort hjälten flyttar sig. Kör den riktiga knappläsningen med ett fejkat tangentbord,
    /// både med BossFight ensam och i det riktiga GameplayState.
    /// </summary>
    [TestClass]
    public class BossWakeTests
    {
        private const int   FloorRow = 11;
        private const float SpawnX   = 13f;
        private const float SpawnY   = FloorRow - 1f;

        private static readonly Keys[] None = Array.Empty<Keys>();

        private readonly FakeAudioSystem   _audio   = new();
        private readonly GameStateManager  _states  = new();
        private readonly GameContext       _context = new();
        private readonly DynamicCreatureHero _hero  = new() { Health = 50 };
        private DynamicCreatureMirrorScarlet _mirror = null!;
        private BossFight? _bossAlone;
        private Keys[] _keys = None;
        private bool _focused = true;
        private int _fps = 60;
        private int _steps;
        private int _wokeAt;
        private MonoGameInputProvider _input = null!;

        // ── Bara BossFight: hjälten står helt still, inget vingflax ──────────────

        // Vid 60 bilder per sekund väckte vingflaxet bossen i steg 222. Vid andra bildfrekvenser
        // skiljer det som mest två steg från flaxet (120: 444, 240: 888).
        [TestMethod]
        [DataRow(30,  222)]
        [DataRow(45,  167)]
        [DataRow(60,  222)]
        [DataRow(75,  277)]
        [DataRow(120, 443)]
        [DataRow(144, 532)]
        [DataRow(240, 886)]
        public void NoInput_WakesWithoutTheHeroMoving(int fps, int step)
        {
            StartBossAlone(fps);

            Assert.AreEqual(step, StepsUntilAwake(None));
            Assert.AreEqual((SpawnX, SpawnY), (_hero.px, _hero.py));
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        public void KeyHalfway_StartsCountingOver(int fps)
        {
            StartBossAlone(fps);
            Run(2 * fps, None);
            Step(Keys.Down);

            Assert.AreEqual(Expected(fps), StepsUntilAwake(None));
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        public void KeyThatMovesNothing_CountsOnlyWhenPressed(int fps)
        {
            StartBossAlone(fps);
            Run(2 * fps, None);
            Step(Keys.Q);
            Run(1, Keys.Q);   // hålls kvar: inget nytt tryck, så räkningen går igen

            Assert.AreEqual(Expected(fps) - 1, StepsUntilAwake(Keys.Q));
        }

        [TestMethod]
        [DataRow(60)]
        [DataRow(144)]
        public void DownHeld_WakesAfterThirteenSeconds(int fps)
        {
            StartBossAlone(fps);

            Assert.AreEqual(13f * fps, StepsUntilAwake(Keys.Down), 1f);
        }

        [TestMethod]
        public void HeroMoves_WakesAtOnce()
        {
            StartBossAlone(60);
            Step(None);
            Assert.IsFalse(_mirror.Active);

            _hero.px += 0.1f;
            Step(None);

            Assert.IsTrue(_mirror.Active);
        }

        [TestMethod]
        public void Unfocused_DoesNotCountTheShortWait()
        {
            StartBossAlone(60);
            _focused = false;
            Run(5 * 60, None);
            Assert.IsFalse(_mirror.Active);

            _focused = true;
            Assert.AreEqual(Expected(60), StepsUntilAwake(None));
        }

        [TestMethod]
        public void Unfocused_StillWakesAfterThirteenSeconds()
        {
            StartBossAlone(60);
            _focused = false;

            Assert.AreEqual(13f * 60, StepsUntilAwake(None), 1f);
        }

        [TestMethod]
        public void NewRound_CountsFromZero()
        {
            StartBossAlone(60);
            Run(3 * 60, None);

            _bossAlone!.Start(_context);

            Assert.AreEqual(Expected(60), StepsUntilAwake(None));
        }

        // ── Det riktiga spelet ───────────────────────────────────────────────────

        // Samma steg som när vingflaxet väckte bossen.
        [TestMethod]
        public void InTheGame_WakesAtTheSameStepAsBefore()
        {
            StartGame(60);

            Assert.AreEqual(Expected(60), StepsUntilAwake(None));
        }

        [TestMethod]
        public void InTheGame_DownHeld_WakesAfterThirteenSeconds()
        {
            StartGame(60);

            Assert.AreEqual(13f * 60, StepsUntilAwake(Keys.Down), 1f);
        }

        [TestMethod]
        public void InTheGame_HeroMoves_WakesAtOnce()
        {
            StartGame(60);
            Run(30, None);

            Assert.IsTrue(StepsUntilAwake(Keys.Right) < 10);
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────────

        private static int Expected(int fps) => fps == 144 ? 532 : 222;   // logiksteg, 60 eller 144 bilder per sekund

        private void Prepare(int fps)
        {
            _fps = fps;
            _steps = 0;
            _keys = None;
            _hero.px = SpawnX;
            _hero.py = SpawnY;
            _hero.vx = _hero.vy = 0f;
            _hero.Grounded = _hero.IsIdle = false;
            _context.IdleCounter = 0;
            _mirror = new DynamicCreatureMirrorScarlet { px = 22f, py = SpawnY };
            _context.Player = _hero;
            _context.CurrentLevel = CreateArena();
            _context.ActiveObjects.Clear();
            _context.ActiveObjects.Add(_hero);
            _context.ActiveObjects.Add(_mirror);
        }

        private void StartBossAlone(int fps)
        {
            Prepare(fps);
            var services = CreateServices();
            var rng = new Random(1);
            _bossAlone = new BossFight(services, rng, new HeroDamage(services, rng));
            _bossAlone.Start(_context);
        }

        private void StartGame(int fps)
        {
            Prepare(fps);
            _bossAlone = null;
            _states.SetInitial(new GameplayState(CreateServices()), _context);
        }

        private GameServices CreateServices()
        {
            _input = new MonoGameInputProvider(() => _focused, () => new KeyboardState(_keys), () => default, () => default);
            return new(
                input: _input,
                camera: new CameraSystem(), tileRenderer: null!, renderContext: new FakeRenderContext(),
                stateManager: _states, audio: _audio, score: null!, script: new FakeScriptSystem(),
                settings: new FakeSettingsService(), assets: null!, gameMaps: null!, userMaps: null!,
                dialog: new FakeDialogSystem(), worldMap: new FakeWorldMapSystem(),
                saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: null!,
                changeMap: (_, _, _) => { }, reset: null!, exitGame: null!, setScreenMode: null!,
                stageProgress: new StageProgress(new FakeSettingsService()), effectsRandom: new Random(1));
        }

        private static Map CreateArena()
        {
            const int width = 40, height = 16;
            var map = new Map();
            map.Create(new CreateObj
            {
                name = "testarena",
                levelObj = new LevelObj
                {
                    Width = width, Height = height, TileIndex = new int[width * height],
                    AttributeIndex = Enumerable.Range(0, width * height)
                        .Select(i => i / width >= FloorRow ? 1 : 0).ToArray(),
                },
            });
            map.IsBossArena = true;
            return map;
        }

        // En bild. Långa bilder delas i logiksteg som i Program.
        private void Step(params Keys[] keys)
        {
            _keys = keys;
            var steps = new FrameSteps(1f / _fps);
            for (int i = 0; i < steps.Count; i++)
            {
                _steps++;
                if (_bossAlone == null) _states.Update(_context, steps.Elapsed);
                else
                {
                    _input.Poll();
                    _bossAlone.Update(_context, steps.Elapsed);
                }
                if (_mirror.Active && _wokeAt == 0) _wokeAt = _steps;
            }
        }

        private void Run(int frames, params Keys[] keys)
        {
            for (int i = 0; i < frames; i++) Step(keys);
        }

        /// <summary>Logiksteg från nu till och med det där bossen vaknar.</summary>
        private int StepsUntilAwake(params Keys[] keys)
        {
            int before = _steps;
            _wokeAt = 0;
            while (_wokeAt == 0 && _steps - before < 20 * 250) Step(keys);
            return _wokeAt - before;
        }
    }
}
