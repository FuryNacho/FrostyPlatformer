using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Models.Objects;

namespace UnitTest
{
    /// <summary>
    /// Enhetstester för fiendehierarkin — verifierar att typbaserad dispatch
    /// och IsIndestructible fungerar korrekt utan spelmotor eller hårdvara.
    ///
    /// Objekt skapas utan argument — sprites hanteras nu av SpriteId-enumet och
    /// PixelEngineRenderContext, inte av konstruktorparametrar. Inga DLL-laddningar.
    /// </summary>
    [TestClass]
    public class EnemyTypeTests
    {

        // ─────────────────────────────────────────────
        // IsIndestructible — oförstörbarhetsflagga
        // ─────────────────────────────────────────────

        [TestMethod]
        public void DynamicCreatureBossIcicle_IsIndestructible_IsTrue()
        {
            var icicle = new DynamicCreatureBossIcicle();
            Assert.IsTrue(icicle.IsIndestructible,
                "Istappen i akt 3 ska vara oförstörbar — hoppspark ska inte döda den.");
        }

        [TestMethod]
        public void DynamicCreatureEnemyWalrus_IsIndestructible_IsFalse()
        {
            var walrus = new DynamicCreatureEnemyWalrus();
            Assert.IsFalse(walrus.IsIndestructible);
        }

        [TestMethod]
        public void DynamicCreatureEnemyFrost_IsIndestructible_IsFalse()
        {
            var frost = new DynamicCreatureEnemyFrost();
            Assert.IsFalse(frost.IsIndestructible);
        }

        [TestMethod]
        public void DynamicCreatureEnemyPenguin_IsIndestructible_IsFalse()
        {
            var penguin = new DynamicCreatureEnemyPenguin();
            Assert.IsFalse(penguin.IsIndestructible);
        }

        // ─────────────────────────────────────────────
        // Typhierarki — är subklasser korrekt arvade?
        // ─────────────────────────────────────────────

        [TestMethod]
        public void DynamicCreatureEnemyWalrus_IsCreature()
        {
            var walrus = new DynamicCreatureEnemyWalrus();
            Assert.IsInstanceOfType(walrus, typeof(Creature));
        }

        [TestMethod]
        public void DynamicCreatureEnemyFrost_IsCreature()
        {
            var frost = new DynamicCreatureEnemyFrost();
            Assert.IsInstanceOfType(frost, typeof(Creature));
        }
    }
}
