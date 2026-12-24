#nullable enable
using System;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;

namespace UnitTest
{
    /// <summary>
    /// Hur en bilds tid delas i logiksteg. Hopphöjden som uppdelningen finns till för prövas i JumpRulesTests.
    /// </summary>
    [TestClass]
    public class FrameStepsTests
    {
        private const float LongestFrame = 1f / 20f;   // samma tak som Program.MaxFrameElapsed

        [TestMethod]
        [DataRow(1.0 / 45)]
        [DataRow(1.0 / 50)]
        [DataRow(0.018)]          // 60 Hz som går ojämnt
        [DataRow(0.016)]
        [DataRow(1.0 / 59.94)]
        [DataRow(1.0 / 60)]
        [DataRow(1.0 / 75)]
        [DataRow(1.0 / 144)]
        [DataRow(1.0 / 240)]
        public void ShortFrame_IsOneStep_WithExactlyTheSameTime(double seconds)
        {
            // Samma omräkning som i Program: MonoGame mäter i TimeSpan.
            float elapsed = (float)TimeSpan.FromSeconds(seconds).TotalSeconds;

            var steps = new FrameSteps(elapsed);

            Assert.AreEqual(1, steps.Count);
            Assert.AreEqual(elapsed, steps.Elapsed);
            Assert.AreEqual(TimeSpan.FromSeconds(elapsed), steps.ClockTime(0));
        }

        [TestMethod]
        [DataRow(1f / 44f, 2)]
        [DataRow(1f / 30f, 2)]
        [DataRow(1f / 25f, 2)]
        [DataRow(LongestFrame, 3)]
        public void LongFrame_IsSplitIntoEqualShortSteps(float elapsed, int count)
        {
            var steps = new FrameSteps(elapsed);

            Assert.AreEqual(count, steps.Count);
            Assert.IsTrue(steps.Elapsed <= FrameSteps.LongestStep);
            Assert.AreEqual(elapsed, steps.Elapsed * steps.Count, 0.000001f);
        }

        // 1/29 och 1/20 går inte jämnt upp i klockans minsta enhet. Inget får försvinna, annars går speltiden för sakta.
        [TestMethod]
        [DataRow(1f / 144f)]
        [DataRow(1f / 44f)]
        [DataRow(1f / 29f)]
        [DataRow(LongestFrame)]
        [DataRow(0.0400001f)]
        public void Clock_OnlyMovesForward_AndEndsExactlyAtTheFrameTime(float elapsed)
        {
            var steps = new FrameSteps(elapsed);
            var clock = Enumerable.Range(0, steps.Count).Select(steps.ClockTime).ToList();

            Assert.IsTrue(clock.All(time => time > TimeSpan.Zero));
            Assert.AreEqual(TimeSpan.FromSeconds(elapsed), clock.Aggregate(TimeSpan.Zero, (sum, time) => sum + time));
        }

        [TestMethod]
        [DataRow(0f)]
        [DataRow(-0.01f)]
        public void NoTimeOrBackwards_IsOneUnchangedStep(float elapsed)
        {
            var steps = new FrameSteps(elapsed);

            Assert.AreEqual(1, steps.Count);
            Assert.AreEqual(elapsed, steps.Elapsed);
            Assert.AreEqual(TimeSpan.FromSeconds(elapsed), steps.ClockTime(0));
        }
    }
}
