using System.Linq;
using FrostyPlatformer;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace UnitTest
{
    /// <summary>
    /// Tester för GameRandom: låst slump ska upprepa sig exakt, och ägarna ska inte störa varandra.
    /// </summary>
    [TestClass]
    public class GameRandomTests
    {
        [TestCleanup]
        public void Cleanup() => GameRandom.UseRealRandomness();

        private static int[] Draw(string owner)
        {
            var rng = GameRandom.Create(owner);
            return Enumerable.Range(0, 10).Select(_ => rng.Next()).ToArray();
        }

        [TestMethod]
        public void SameSeed_RepeatsTheSameNumbers()
        {
            GameRandom.UseSeed(1);
            int[] first = Draw("A");
            GameRandom.UseSeed(1);
            CollectionAssert.AreEqual(first, Draw("A"));
        }

        [TestMethod]
        public void DifferentSeeds_GiveDifferentNumbers()
        {
            GameRandom.UseSeed(1);
            int[] first = Draw("A");
            GameRandom.UseSeed(2);
            CollectionAssert.AreNotEqual(first, Draw("A"));
        }

        [TestMethod]
        public void SecondGeneratorForSameOwner_GetsItsOwnNumbers()
        {
            GameRandom.UseSeed(1);
            CollectionAssert.AreNotEqual(Draw("A"), Draw("A"));
        }

        [TestMethod]
        public void NewOwner_DoesNotDisturbOtherOwners()
        {
            GameRandom.UseSeed(1);
            int[] alone = Draw("A");
            GameRandom.UseSeed(1);
            Draw("B");
            CollectionAssert.AreEqual(alone, Draw("A"));
        }

        [TestMethod]
        public void WithoutSeed_RandomnessIsReal()
        {
            GameRandom.UseRealRandomness();
            CollectionAssert.AreNotEqual(Draw("A"), Draw("A"));
        }
    }
}
