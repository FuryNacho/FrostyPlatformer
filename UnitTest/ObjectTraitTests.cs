#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Models.Items;
using FrostyPlatformer.Models.Objects;

namespace UnitTest
{
    /// <summary>
    /// Vad varje sorts objekt svarar på spelloopens frågor. Tabellen ska ha med alla klasser:
    /// en ny klass gör testet rött tills någon har bestämt vad den ska svara.
    /// Vad svaren leder till testas i ObjectCollisionTests, och där testas även OnDealtDamage.
    /// </summary>
    [TestClass]
    public class ObjectTraitTests
    {
        private static readonly Dictionary<Type, (bool stopsAtWalls, bool turnsBack, bool hurtsFromAbove, bool indestructible)> Expected = new()
        {
            [typeof(DynamicGameObject)]            = (true,  false, false, false),
            [typeof(DynamicItem)]                  = (true,  false, false, false),
            [typeof(Teleport)]                     = (true,  false, false, false),
            [typeof(DynamicCreatureHero)]          = (true,  false, false, false),
            [typeof(DynamicCreatureEnemyPenguin)]  = (true,  false, false, false),
            [typeof(DynamicCreatureEnemyWalrus)]   = (true,  true,  false, false),
            [typeof(DynamicCreatureEnemyFrost)]    = (false, true,  false, false),
            [typeof(DynamicCreatureEnemyWind)]     = (true,  false, false, false),
            [typeof(DynamicCreatureMirrorScarlet)] = (true,  false, false, false),
            [typeof(DynamicCreatureSwarmCopy)]     = (true,  false, false, false),
            [typeof(DynamicCreatureGiant)]         = (true,  false, false, false),
            [typeof(DynamicCreatureGiantArm)]      = (true,  false, false, false),
            [typeof(DynamicCreatureBossIcicle)]    = (true,  false, true,  true),
        };

        [TestMethod]
        public void Table_HasEveryObjectClassInTheGame()
        {
            var inGame = typeof(DynamicGameObject).Assembly.GetTypes()
                .Where(t => !t.IsAbstract && typeof(DynamicGameObject).IsAssignableFrom(t)).ToList();

            CollectionAssert.AreEquivalent(inGame, Expected.Keys.ToList());
        }

        [TestMethod]
        [DynamicData(nameof(ExpectedTypes))]
        public void Object_AnswersAsInTable(Type type)
        {
            var obj = Create(type);

            Assert.AreEqual(Expected[type],
                (obj.StopsAtWalls, obj.TurnsBackFromEnemies, obj.HurtsFromAbove, obj.IsIndestructible));
        }

        private static IEnumerable<object[]> ExpectedTypes() => Expected.Keys.Select(t => new object[] { t });

        private static DynamicGameObject Create(Type type)
        {
            if (type == typeof(DynamicItem)) return new DynamicItem(0f, 0f, null!, new Random(1));
            if (type == typeof(Teleport))    return new Teleport(0f, 0f, "", 0f, 0f, new Random(1));
            return (DynamicGameObject)Activator.CreateInstance(type)!;
        }
    }
}
