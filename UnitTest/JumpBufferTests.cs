#nullable enable
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// Ett hopptryck strax före landning ska minnas och ge ett hopp vid landningen, ett tidigare tryck ska glömmas.
    /// Med riktiga knappar hinner spelet alltid hoppa på ett annat sätt (JumpButtonDownRelease), så PlayTest når inte hit.
    /// Kör det riktiga GameplayState med fejkade knappar.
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
                dialog: new FakeDialogSystem(), quests: null!, items: null!, worldMap: new FakeWorldMapSystem(),
                saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: null!,
                changeMap: (_, _, _) => { }, reset: null!, exitGame: null!, setScreenMode: null!,
                checkAndClearSwitchedState: () => false, clearSwitchedState: () => { });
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
