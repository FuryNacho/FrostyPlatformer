#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;
using Actions = FrostyPlatformer.Enum.Actions;

namespace UnitTest
{
    /// <summary>
    /// Frosten ska bete sig likadant på en 60-, 144- och 240-skärm, och exakt som förut vid 60.
    /// Kör det riktiga GameplayState (riktig fysik, kollision och ordning) på en liten bana.
    /// </summary>
    [TestClass]
    public class FrostFrameRateTests
    {
        private const float Seconds = 30f;
        private const float StuckHopVelocity = -2f;
        private const float BigJumpVelocity = -5f;      // under detta är det ett stort hopp
        private const float SameHopSeconds = 0.1f;      // samma skutt sätter farten flera bilder i rad

        private sealed record Run(int[] JumpFrames, int StuckHops, ulong Fingerprint);

        // ── Olika bildfrekvenser ─────────────────────────────────────────────────

        [TestMethod]
        [DataRow(30f)]
        [DataRow(45f)]
        [DataRow(59.94f)]
        [DataRow(60f)]
        [DataRow(75f)]
        [DataRow(120f)]
        [DataRow(144f)]
        [DataRow(165f)]
        [DataRow(240f)]
        public void SteadyRate_SameNumberOfJumpsAndNoFalseHops(float fps)
            => AssertLikeSixty(Simulate(Open, _ => 1f / fps), $"{fps}");

        [TestMethod]
        [DataRow(60f)]
        [DataRow(144f)]
        [DataRow(240f)]
        public void UnevenRate_SameNumberOfJumpsAndNoFalseHops(float fps)
            => AssertLikeSixty(Simulate(Open, Jitter(fps, 0.3f)), $"{fps} ojämnt");

        [TestMethod]
        public void LongHitches_DoNotCauseExtraJumpsOrHops()
        {
            // Spelet kapar en bild vid 1/20 sekund (Program.MaxFrameElapsed).
            AssertLikeSixty(Simulate(Open, i => i % 50 == 0 ? 1f / 20f : 1f / 144f), "144 med hack");
        }

        [TestMethod]
        [DataRow(30f)]
        [DataRow(60f)]
        [DataRow(144f)]
        [DataRow(240f)]
        public void ReallyStuck_StillHopsAsOften(float fps)
        {
            var run = Simulate(Stuck, _ => 1f / fps);
            Console.WriteLine($"{fps} fast: skutt={run.StuckHops}");
            Assert.AreEqual(30, run.StuckHops, 1);
        }

        private static void AssertLikeSixty(Run run, string name)
        {
            Console.WriteLine($"{name}: stora hopp={run.JumpFrames.Length} falska skutt={run.StuckHops}");
            Assert.AreEqual(32, run.JumpFrames.Length, 2, $"{name}: stora hopp på 30 sekunder");
            Assert.AreEqual(0, run.StuckHops, $"{name}: falska skutt");
        }

        // ── 60 låst, uppmätt på koden före ändringen ─────────────────────────────

        // Bilden för varje stort hopp, antal skutt och ett kontrollvärde för läge och fart på varje bild.
        [TestMethod]
        [DataRow("open", 60f, 0f, "9 66 123 180 237 294 351 408 465 522 579 636 693 750 807 864 921 978 1035 1092 1149 1206 1263 1320 1377 1434 1491 1548 1605 1662 1719 1776", 0, 0x8E8A3673A6CAD5FBul)]
        [DataRow("open", 59.94f, 0f, "9 66 123 180 237 294 351 408 465 522 579 636 693 750 807 864 921 978 1035 1092 1149 1206 1263 1320 1377 1434 1491 1548 1605 1662 1719 1776", 0, 0x389AE7A1CE1CBC4Ful)]
        [DataRow("open", 60f, 0.05f, "9 66 123 180 237 294 351 408 465 521 577 634 691 747 803 860 917 973 1030 1087 1144 1201 1258 1315 1372 1429 1486 1543 1599 1655 1712 1769", 0, 0x9A8771B341106A3Ful)]
        [DataRow("walls", 60f, 0f, "9 66 123 180 237 318 375 432 489 546 603 660", 18, 0xE88FDE3A9C319299ul)]
        [DataRow("walls", 59.94f, 0f, "9 66 123 180 237 318 375 432 489 546 603 660", 18, 0xD4BED78271ED7FCul)]
        [DataRow("walls", 60f, 0.05f, "9 66 123 180 237 318 375 431 488 545 601 658 715 771 828 885 942 998 1055 1112 1169 1226 1283 1340 1397 1454 1511 1568", 3, 0x7D5F3707D57683C5ul)]
        [DataRow("stuck", 60f, 0f, "", 30, 0xA95302B13AE62035ul)]
        [DataRow("stuck", 59.94f, 0f, "", 30, 0xBB4C93DC365F64D7ul)]
        [DataRow("stuck", 60f, 0.05f, "", 30, 0x9BE87530985F874Aul)]
        public void SixtyHz_IsExactlyAsBefore(string level, float fps, float jitter, string jumpFrames, int hops, ulong fingerprint)
        {
            var run = Simulate(level switch { "open" => Open, "walls" => Walls, _ => Stuck }, Jitter(fps, jitter));
            Assert.AreEqual(jumpFrames, string.Join(" ", run.JumpFrames), "Hoppen ska komma på samma bilder som förut.");
            Assert.AreEqual(hops, run.StuckHops);
            Assert.AreEqual(fingerprint, run.Fingerprint, "Läge och fart ska vara exakt som förut på varje bild.");
        }

        // ── Simulering ───────────────────────────────────────────────────────────

        private sealed record Level(int From, int To, int LeftWall, int RightWall);
        private static readonly Level Open  = new(10, 30, 0, 59);
        private static readonly Level Walls = new(0, 59, 15, 24);
        private static readonly Level Stuck = new(0, 59, 19, 21);   // inklämd mellan två väggar

        private static Func<int, float> Jitter(float fps, float amount)
        {
            var random = new Random(1);
            return _ => (1f + amount * (2f * (float)random.NextDouble() - 1f)) / fps;
        }

        private static Run Simulate(Level level, Func<int, float> elapsed)
        {
            var frost = new DynamicCreatureEnemyFrost
                { px = 20, py = 24, FromCor = level.From, ToCor = level.To, Patrol = Actions.Right };
            var context = new GameContext
            {
                CurrentLevel = CreateMap(level),
                Player = new DynamicCreatureHero { px = 55, py = 24 },
                ScreenWidth = 480, ScreenHeight = 270,
            };
            context.ActiveObjects.Add(context.Player);
            context.ActiveObjects.Add(frost);
            var state = new GameplayState(CreateServices());
            state.Enter(context);

            var jumps = new List<int>();
            int hops = 0;
            float time = 0f, lastHop = -1f, lastVy = 0f;
            ulong hash = 14695981039346656037;          // FNV-1a
            for (int frame = 0; time < Seconds; frame++)
            {
                float dt = elapsed(frame);
                time += dt;
                state.Update(context, dt);

                if (frost.vy < BigJumpVelocity && lastVy >= BigJumpVelocity) jumps.Add(frame);
                if (frost.vy == StuckHopVelocity)
                {
                    if (time - lastHop > SameHopSeconds) hops++;
                    lastHop = time;
                }
                lastVy = frost.vy;
                foreach (float value in new[] { frost.px, frost.py, frost.vx, frost.vy })
                    hash = unchecked((hash ^ BitConverter.SingleToUInt32Bits(value)) * 1099511628211);
            }
            return new Run(jumps.ToArray(), hops, hash);
        }

        private static Map CreateMap(Level level)
        {
            const int width = 60, height = 30, floor = 25;
            var solid = new int[width * height];
            for (int x = 0; x < width; x++)
                for (int y = 0; y < height; y++)
                    if (y >= floor || x == level.LeftWall || x == level.RightWall) solid[y * width + x] = 1;

            var map = new Map();
            map.Create(new CreateObj
            {
                name = "frost",
                levelObj = new LevelObj { Width = width, Height = height, TileIndex = new int[width * height], AttributeIndex = solid },
            });
            return map;
        }

        private static GameServices CreateServices() => new(
            input: new FakeInputProvider(), camera: new CameraSystem(), tileRenderer: null!, renderContext: new FakeRenderContext(),
            stateManager: new GameStateManager(), audio: new FakeAudioSystem(), score: null!, script: new FakeScriptSystem(),
            settings: new FakeSettingsService(), assets: null!, gameMaps: null!, userMaps: null!,
            dialog: new FakeDialogSystem(), quests: null!, items: null!, worldMap: new FakeWorldMapSystem(),
            saveLoad: null!, parallax: new ParallaxSystem(), userMapScores: null!,
            changeMap: (_, _, _) => { }, reset: null!, exitGame: null!, setScreenMode: null!,
            checkAndClearSwitchedState: () => false, clearSwitchedState: () => { },
            triggerBossCheck: null!, getBossObjectX: null!);
    }
}
