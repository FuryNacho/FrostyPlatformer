#nullable enable
using System;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer;
using FrostyPlatformer.States;

namespace UnitTest
{
    /// <summary>
    /// Den gemensamma slumpserien och snön som dras ur den. Alla tal och kontrollsummor här är tagna
    /// ur koden som den var innan snön fick en egen klass, med slumpen låst till 1.
    /// </summary>
    [TestClass]
    public class SnowPatternTests
    {
        private const int Seed = 1;

        private Random _random = null!;

        [TestInitialize]
        public void LockRandomness()
        {
            GameRandom.UseSeed(Seed);
            _random = GameRandom.Create(GameRandom.EffectsSeries);
        }

        [TestCleanup]
        public void UnlockRandomness() => GameRandom.UseRealRandomness();

        // Talen räknas ur seriens namn, "Aggregate". Byts namnet blir det andra tal.
        [TestMethod]
        public void EffectsSeries_GivesTheOldNumbers()
            => CollectionAssert.AreEqual(new[] { 910, 987, 23, 398, 813 }, DrawFive());

        // Talet efter mönstret visar att lika många slumptal har dragits som förut.
        [TestMethod]
        public void Constructor_SameFlakesAndSameNumberOfDrawsAsBefore()
        {
            DrawFive();

            var splash = new SnowPattern(_random, 59);
            Assert.AreEqual("60710670CD1966D83D8E435E8C17710D817F45B211B6DBDA96B078A86F1B1823", Checksum(splash));
            Assert.AreEqual(127, _random.Next(0, 1000));

            var taller = new SnowPattern(_random, 224);
            Assert.AreEqual("84A352BA253C6E093A58EA4F36B7A0D2370AED079B060697980FF8847F09A45B", Checksum(taller));
            Assert.AreEqual(816, _random.Next(0, 1000));
        }

        [TestMethod]
        public void Rows_AsManyAsTheHeight_WithFlakesFromLeftToRight()
        {
            var snow = new SnowPattern(_random, 59);

            Assert.AreEqual(59, snow.Rows.Count);
            foreach (int[] row in snow.Rows) CollectionAssert.AreEqual(row.Order().ToArray(), row);
        }

        private int[] DrawFive() => Enumerable.Range(0, 5).Select(_ => _random.Next(0, 1000)).ToArray();

        private static string Checksum(SnowPattern snow)
        {
            string text = string.Join("\n", snow.Rows.Select(row => string.Join(",", row)));
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
        }
    }
}
