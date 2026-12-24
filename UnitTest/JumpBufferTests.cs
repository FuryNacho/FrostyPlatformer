#nullable enable
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// Ett hopptryck strax före landning ska minnas och ge ett hopp vid landningen, ett tidigare tryck ska glömmas.
    /// Kör det riktiga GameplayState med fejkade knappar. JumpRulesTests prövar samma sak med den riktiga knappläsningen.
    /// </summary>
    [TestClass]
    public class JumpBufferTests
    {
        private const float Frame = 1f / 60f;
        private const float Ground = 12f;

        [TestMethod]
        [DataRow(2, true)]
        [DataRow(15, false)]
        public void PressBeforeLanding_JumpsOnlyWhenClose(int framesBefore, bool jumps)
        {
            int landing = FramesToLand(pressAt: -1, out _);

            FramesToLand(pressAt: landing - framesBefore, out bool jumped);

            Assert.AreEqual(jumps, jumped);
        }

        // Exakt på gränsen räknas trycket, en bild senare inte. Avrundningen får inte avgöra.
        [TestMethod]
        [DataRow(60)]
        [DataRow(72)]
        [DataRow(120)]
        [DataRow(144)]
        [DataRow(240)]
        [DataRow(960)]
        public void Press_CountsUpToAndIncludingTheLimit_AtAnyFrameRate(int fps)
        {
            var buffer = new JumpBuffer();
            buffer.Press();
            for (int i = 0; i < (int)System.Math.Round(GameConstants.JumpBufferSeconds * fps); i++) buffer.Advance(1f / fps);
            Assert.IsTrue(buffer.HasRecentPress);

            buffer.Advance(1f / fps);
            Assert.IsFalse(buffer.HasRecentPress);
        }

        [TestMethod]
        public void NoPress_OrForgottenPress_DoesNotCount()
        {
            var buffer = new JumpBuffer();
            Assert.IsFalse(buffer.HasRecentPress);

            buffer.Press();
            buffer.Forget();
            Assert.IsFalse(buffer.HasRecentPress);
        }

        /// <summary>Släpper hjälten från tre rutors höjd. Trycker på hopp en gång och håller knappen nere.</summary>
        private static int FramesToLand(int pressAt, out bool jumped)
        {
            var input   = new FakeInputProvider();
            var states  = new GameStateManager();
            var context = new GameContext { Player = new DynamicCreatureHero { px = 10f, py = Ground - 3f }, CurrentLevel = FlatMap() };
            context.ActiveObjects.Add(context.Player);
            var services = new GameServices(
                input: input, camera: new CameraSystem(), tileRenderer: null!, renderContext: new FakeRenderContext(),
                stateManager: states, audio: new FakeAudioSystem(), score: null!, script: new FakeScriptSystem(),
                settings: new FakeSettingsService(), assets: null!, gameMaps: null!, userMaps: null!,
                dialog: new FakeDialogSystem(), worldMap: new FakeWorldMapSystem(),
                saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: null!,
                changeMap: (_, _, _) => { }, reset: null!, exitGame: null!, setScreenMode: null!,
                stageProgress: new StageProgress(new FakeSettingsService()), effectsRandom: new System.Random(1));
            states.SetInitial(new GameplayState(services), context);

            int landed = 0;
            for (int i = 1; i <= 60 && landed == 0; i++)
            {
                input.IsJumpDown = pressAt > 0 && i >= pressAt;
                states.Update(context, Frame);
                if (context.Player.Grounded) landed = i;
            }
            states.Update(context, Frame);
            jumped = context.Player.vy < -5f;
            return landed;
        }

        private static Map FlatMap()
        {
            const int width = 20, height = 16;
            var map = new Map();
            map.Create(new CreateObj
            {
                name = "testbana",
                levelObj = new LevelObj
                {
                    Width = width, Height = height, TileIndex = new int[width * height],
                    AttributeIndex = Enumerable.Range(0, width * height).Select(i => i / width > Ground ? 1 : 0).ToArray(),
                },
            });
            return map;
        }
    }
}
