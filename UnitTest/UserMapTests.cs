#nullable enable
using System.Collections.Generic;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Items;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Systems;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// Egna banor: vilka objekt som skapas ur filen, och att värdena som bara de inbyggda
    /// banorna använder inte påverkar dem.
    /// </summary>
    [TestClass]
    public class UserMapTests
    {
        private const string Objects = @"
            { ""name"": ""PlayerSpawn"", ""x"": 16, ""y"": 16 },
            { ""name"": ""Energy"", ""type"": ""Pickup"", ""x"": 24, ""y"": 40, ""properties"": [{ ""name"": ""coinId"", ""type"": ""int"", ""value"": 7 }] },
            { ""name"": ""Frost"", ""type"": ""Enemy"", ""x"": 32, ""y"": 16, ""properties"": [
                { ""name"": ""fromCor"", ""type"": ""int"", ""value"": 1 }, { ""name"": ""toCor"", ""type"": ""int"", ""value"": 3 }] },
            { ""name"": ""Penguin"", ""type"": ""Enemy"", ""x"": 40, ""y"": 16 },
            { ""name"": ""MirrorScarlet"", ""type"": ""Enemy"", ""x"": 32, ""y"": 16 },
            { ""name"": ""Banana"", ""type"": ""Pickup"", ""x"": 32, ""y"": 16 },
            { ""name"": ""Rock"", ""type"": ""Decoration"", ""x"": 32, ""y"": 16 },
            { ""name"": ""Energy"", ""type"": ""Pickup"", ""x"": 32, ""y"": 32 },
            { ""name"": ""Goal"", ""type"": ""Goal"", ""x"": 56, ""y"": 40, ""properties"": [
                { ""name"": ""targetX"", ""type"": ""float"", ""value"": 9 }, { ""name"": ""targetY"", ""type"": ""float"", ""value"": 9 }] }";

        [TestMethod]
        public void PopulateDynamics_IgnoresValuesForBuiltInMaps()
        {
            var expected = new[]
            {
                "DynamicItem pickup 1,2 mynt 1000",
                "DynamicCreatureEnemyFrost frost 2,1 går 0-0",
                "DynamicCreatureEnemyPenguin penguin 2,1 går 0-0",
                "DynamicItem pickup 2,2 mynt 1001",
                "Teleport Teleport 3,2 till worldmap 2,3",
            };

            CollectionAssert.AreEqual(expected, ObjectsOn(CreateMap()).Select(Describe).ToArray());
        }

        [TestMethod]
        public void Constructor_MapSaysIcyAndBossArena_IsNeither()
        {
            var map = CreateMap();

            Assert.IsFalse(map.IsIcy);
            Assert.IsFalse(map.IsBossArena);
            Assert.AreEqual(Season.Winter, map.MapSeason);
        }

        // Portalen ska lägga kartbytet i kön en gång, och inget annat ska göra det.
        [TestMethod]
        public void OnInteraction_OnlyThePortalQueuesTheMapChange()
        {
            var map = CreateMap();
            var objects = ObjectsOn(map);

            foreach (var obj in objects) map.OnInteraction(objects, obj, FrostyPlatformer.Enum.NATURE.WALK);

            CollectionAssert.AreEqual(new[] { (MapName.WorldMap, 2f, 3f) }, _script.QueuedMapChanges);
        }

        private readonly FakeScriptSystem _script = new();

        private UserMap CreateMap()
        {
            string json = $@"{{ ""width"": 4, ""height"": 4,
                ""properties"": [
                    {{ ""name"": ""isIcy"", ""type"": ""bool"", ""value"": true }},
                    {{ ""name"": ""isBossArena"", ""type"": ""bool"", ""value"": true }},
                    {{ ""name"": ""stageNumber"", ""type"": ""int"", ""value"": 3 }}],
                ""tilesets"": [{{ ""firstgid"": 1, ""source"": ""tilesheetwinter.tsx"" }}],
                ""layers"": [
                    {{ ""name"": ""Tiles"", ""type"": ""tilelayer"", ""data"": [1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1] }},
                    {{ ""name"": ""Objects"", ""type"": ""objectgroup"", ""objects"": [{Objects}] }}] }}";
            return new UserMap(TiledMapRepository.ParseTiledJson(json)!, "slot1", new FakeAssets(), new System.Random(1), _script);
        }

        private static List<DynamicGameObject> ObjectsOn(Map map)
        {
            var objects = new List<DynamicGameObject>();
            map.PopulateDynamics(objects);
            return objects;
        }

        private static string Describe(DynamicGameObject obj)
        {
            string start = $"{obj.GetType().Name} {obj.Name} {obj.px},{obj.py}";
            return obj switch
            {
                Teleport portal => $"{start} till {portal.MapName} {portal.MapPosX},{portal.MapPosY}",
                DynamicItem     => $"{start} mynt {obj.CoinId}",
                _               => $"{start} går {obj.FromCor}-{obj.ToCor}",
            };
        }
    }
}
