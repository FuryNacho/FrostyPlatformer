#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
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
    /// Paus på en bana. "Resume" ska fortsätta samma omgång (samma GameplayState), annars glömmer
    /// spelet var bossen, energiregnet och musiken var. "Quit to Map" ska börja om från början.
    /// Kör de riktiga lägena genom GameStateManager, med fejkat ljud och fejkade knappar.
    /// </summary>
    [TestClass]
    public class PauseResumeTests
    {
        private const float Frame = 1f / 60f;

        private static readonly string[] Music =
        {
            SoundRef.BGSoundWorld, SoundRef.BGSoundGame, SoundRef.BGSoundFinalStage,
            SoundRef.BGSoundAcceptance, SoundRef.BGSoundAcceptanceIntro,
        };

        private readonly FakeAudioSystem   _audio   = new();
        private readonly FakeInputProvider _input   = new();
        private readonly GameStateManager  _states  = new();
        private readonly GameContext       _context = new();
        private GameServices _services = null!;

        [TestInitialize]
        public void Setup()
        {
            _services = new GameServices(
                input: _input, camera: new CameraSystem(), tileRenderer: null!, renderContext: new FakeRenderContext(),
                stateManager: _states, audio: _audio, score: null!, script: new FakeScriptSystem(),
                settings: new FakeSettingsService(), assets: null!, gameMaps: null!, userMaps: null!,
                dialog: new FakeDialogSystem(), quests: null!, items: null!, worldMap: new FakeWorldMapSystem(),
                saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: null!,
                changeMap: (name, _, _) => LoadMap(name), reset: null!, exitGame: null!, setScreenMode: null!,
                checkAndClearSwitchedState: () => false, clearSwitchedState: () => { },
                triggerBossCheck: null!, getBossObjectX: null!);
            _context.Player = new DynamicCreatureHero();
        }

        // ── Samma omgång eller en ny ─────────────────────────────────────────────

        [TestMethod]
        [DataRow("p")]
        [DataRow("escape")]
        [DataRow("enter")]
        public void Resume_ReturnsToSameGameplayState(string button)
        {
            StartLevel();
            var before = _states.Current;

            Pause();
            Resume(button);

            Assert.AreSame(before, _states.Current);
        }

        [TestMethod]
        public void PauseTwice_ReturnsToSameGameplayStateBothTimes()
        {
            StartLevel();
            var before = _states.Current;

            Pause(); Resume(); Step(5);
            Pause(); Resume();

            Assert.AreSame(before, _states.Current);
        }

        [TestMethod]
        public void QuitToMap_StartsBossFromTheBeginningNextTime()
        {
            StartBoss();
            var before = _states.Current;
            GoToAct4();
            Pause();

            QuitToMap();
            Assert.IsInstanceOfType(_states.Current, typeof(WorldMapState));
            Assert.IsNull(_context.BossPhase);

            StartBoss();
            Assert.AreNotSame(before, _states.Current);
            Assert.AreEqual(BossAct.Mirror, _context.BossPhase!.CurrentAct);
            Step(SecondsToFrames(GameConstants.Act4MusicDelaySeconds + 1f));
            CollectionAssert.AreEqual(new[] { SoundRef.BGSoundFinalStage }, PlayingMusic(),
                "Akt 4-musiken från den avbrutna omgången får inte dyka upp i den nya.");
        }

        [TestMethod]
        public void QuitToMap_DoesNotLeaveAct4MusicHalfPlayed()
        {
            StartBoss();
            GoToAct4();
            Pause();
            QuitToMap();

            StartBoss();

            // Ett pausat ljud fortsätter där det var. Nästa omgång ska höra musiken från början.
            Assert.IsFalse(_audio.IsPaused(SoundRef.BGSoundAcceptance));
            Assert.IsFalse(_audio.IsPaused(SoundRef.BGSoundAcceptanceIntro));
        }

        [TestMethod]
        public void WorldMapPause_ResumesToNewWorldMapState()
        {
            LoadMap(MapName.WorldMap);
            _states.SetInitial(new WorldMapState(_services), _context);
            var before = _states.Current;

            Pause();
            Resume();

            Assert.IsInstanceOfType(_states.Current, typeof(WorldMapState));
            Assert.AreNotSame(before, _states.Current);
        }

        // ── Musik ────────────────────────────────────────────────────────────────

        [TestMethod]
        public void LevelMusic_IsSilentDuringPauseAndContinuesAfter()
        {
            StartLevel();
            Pause();
            Assert.AreEqual(0, PlayingMusic().Count);

            Resume();
            CollectionAssert.AreEqual(new[] { SoundRef.BGSoundGame }, PlayingMusic());
        }

        [TestMethod]
        public void BossMusic_ContinuesAfterPause()
        {
            StartBoss();
            Pause();
            Resume();
            CollectionAssert.AreEqual(new[] { SoundRef.BGSoundFinalStage }, PlayingMusic());
        }

        [TestMethod]
        public void PauseDuringAct4Countdown_ThemeComesWhenCountdownIsDone()
        {
            StartBoss();
            GoToAct4();
            Step(SecondsToFrames(2f));
            Pause();
            Assert.AreEqual(0, PlayingMusic().Count);
            Step(SecondsToFrames(10f));   // tiden i pausen räknas inte

            Resume();
            CollectionAssert.AreEqual(new[] { SoundRef.BGSoundAcceptanceIntro }, PlayingMusic(),
                "Upptakten fortsätter, men temat ska vänta på nedräkningen.");

            Step(SecondsToFrames(GameConstants.Act4MusicDelaySeconds - 2f) - 10);
            Assert.IsFalse(_audio.IsPlaying(SoundRef.BGSoundAcceptance), "För tidigt.");
            Step(20);
            Assert.IsTrue(_audio.IsPlaying(SoundRef.BGSoundAcceptance), "Temat kom aldrig.");
            Assert.AreEqual(1, Plays(SoundRef.BGSoundAcceptance));
        }

        [TestMethod]
        public void Act4Music_IsPausedNotStopped_SoItContinuesWhereItWas()
        {
            StartBoss();
            GoToAct4();
            Step(SecondsToFrames(GameConstants.Act4MusicDelaySeconds + 1f));
            _audio.Stop(SoundRef.BGSoundAcceptanceIntro);   // upptakten har spelat klart

            Pause();
            Assert.IsTrue(_audio.IsPaused(SoundRef.BGSoundAcceptance));
            Resume();

            CollectionAssert.AreEqual(new[] { SoundRef.BGSoundAcceptance }, PlayingMusic());
        }

        [TestMethod]
        public void Silence_StaysSilentAfterPause()
        {
            StartBoss();
            GoToAct4();
            _audio.Stop(SoundRef.BGSoundAcceptanceIntro);   // tyst: bossens musik är stoppad och temat har inte börjat

            Pause();
            Resume();

            Assert.AreEqual(0, PlayingMusic().Count, string.Join(", ", PlayingMusic()));
        }

        [TestMethod]
        public void ActChangeOnSameFrameAsPause_PlaysStingerOnce()
        {
            StartBoss();
            _context.BossPhase!.TakeHit(999);
            Pause();
            Resume();
            Step(5);
            Assert.AreEqual(1, Plays(SoundRef.ActSting1));
        }

        [TestMethod]
        public void ActChangeNotYetHandledWhenPaused_PlaysStingerOnceAfterResume()
        {
            StartBoss();
            PressPause();                          // pausen väntar på nästa bild
            _context.BossPhase!.TakeHit(999);      // akten byts innan banan hunnit se det
            Step();
            Assert.IsInstanceOfType(_states.Current, typeof(PauseState));

            Resume();
            Step(5);
            Assert.AreEqual(1, Plays(SoundRef.ActSting1));
        }

        // ── Knappar och fart ─────────────────────────────────────────────────────

        [TestMethod]
        public void ButtonThatClosesPause_DoesNotJump_AndHeroStandsStill()
        {
            StartLevel();
            Step(60);                              // hjälten har landat
            _context.Player!.vx = 3f;
            Pause();

            _input.IsJumpDown = true;              // hopp och välj är samma knapp
            Resume("enter");
            Step(10);
            Assert.AreEqual(0f, _context.Player.vx);
            Assert.AreEqual(0, Plays(SoundRef.Jump));

            _input.IsJumpDown = false; Step(2);
            _input.IsJumpDown = true;  Step();
            Assert.AreEqual(1, Plays(SoundRef.Jump), "Nästa tryck ska hoppa som vanligt.");
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────────

        private void StartLevel() => Start("testbana", boss: false);
        private void StartBoss()  => Start("testarena", boss: true);

        private void Start(string name, bool boss)
        {
            LoadMap(name, boss);
            _states.SetInitial(new GameplayState(_services), _context);
            Step();
        }

        // Tom bana med golv på rad 13 och nedåt.
        private void LoadMap(string name, bool boss = false)
        {
            const int width = 36, height = 16, floor = 13;
            var map = new Map { IsBossArena = boss };
            map.Create(new CreateObj
            {
                name = name,
                levelObj = new LevelObj
                {
                    Width = width, Height = height, TileIndex = new int[width * height],
                    AttributeIndex = Enumerable.Range(0, width * height).Select(i => i / width >= floor ? 1 : 0).ToArray(),
                },
            });
            _context.CurrentLevel = map;
            _context.Player!.px = 10f;
            _context.Player.py  = 12f;
            _context.ActiveObjects.Clear();
            _context.ActiveObjects.Add(_context.Player);
        }

        private void GoToAct4()
        {
            for (int i = 0; i < 3; i++) { _context.BossPhase!.TakeHit(999); Step(); }
            Assert.AreEqual(BossAct.Acceptance, _context.BossPhase!.CurrentAct);
        }

        private void Pause()
        {
            PressPause();
            Step();
            Assert.IsInstanceOfType(_states.Current, typeof(PauseState));
        }

        private void PressPause()
        {
            _input.ButtonsHasGoneIdle = true;
            _input.IsPausePressed = true;
            Step();
            _input.IsPausePressed = false;
        }

        private void Resume(string button = "p")
        {
            if (button == "p") _input.IsPausePressed = true;
            else if (button == "escape") _input.IsCancelPressed = true;
            else _input.IsConfirmPressed = true;
            Step();
            _input.IsPausePressed = _input.IsCancelPressed = _input.IsConfirmPressed = false;
            Step();
        }

        private void QuitToMap()
        {
            _input.IsDownPressed = true;    Step(); _input.IsDownPressed = false;
            _input.IsConfirmPressed = true; Step(); _input.IsConfirmPressed = false;
            Step();
        }

        private void Step(int frames = 1)
        {
            for (int i = 0; i < frames; i++) _states.Update(_context, Frame);
        }

        private static int SecondsToFrames(float seconds) => (int)Math.Round(seconds / Frame);
        private int Plays(string sound) => _audio.PlayCalls.Count(s => s == sound);
        private List<string> PlayingMusic() => Music.Where(_audio.IsPlaying).ToList();
    }
}
