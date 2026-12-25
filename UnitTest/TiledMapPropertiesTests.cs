#nullable enable
using System;
using System.Globalization;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Models;
using FrostyPlatformer.Systems;

namespace UnitTest
{
    /// <summary>
    /// Banfilernas egna värden ("properties") och halva rutor: att de läses och sparas,
    /// att konstiga värden inte stoppar banan, och att en bana utan dem sparas som förut.
    /// </summary>
    [TestClass]
    public class TiledMapPropertiesTests
    {
        // Så här sparades banan innan "properties" fanns. Ändra aldrig texten.
        private const string SavedBeforeProperties = """
{
  "width": 2,
  "height": 1,
  "tilewidth": 16,
  "tileheight": 16,
  "tilesets": [
    {
      "firstgid": 1,
      "source": "tilesheetfall.tsx"
    }
  ],
  "layers": [
    {
      "name": "Tiles",
      "type": "tilelayer",
      "width": 2,
      "height": 1,
      "data": [
        0,
        6
      ]
    },
    {
      "name": "Collision",
      "type": "tilelayer",
      "width": 2,
      "height": 1,
      "data": [
        0,
        1
      ]
    },
    {
      "name": "Objects",
      "type": "objectgroup",
      "objects": [
        {
          "name": "PlayerSpawn",
          "x": 0,
          "y": 0,
          "width": 16,
          "height": 16
        },
        {
          "name": "Goal",
          "type": "Goal",
          "x": 16,
          "y": 0,
          "width": 16,
          "height": 16
        },
        {
          "name": "Energy",
          "type": "Pickup",
          "x": 6128,
          "y": 784,
          "width": 16,
          "height": 16
        },
        {
          "name": "Frost",
          "type": "Enemy",
          "x": 0,
          "y": 0,
          "width": 16,
          "height": 16
        }
      ]
    }
  ]
}
""";

        [TestMethod]
        public void BuildTiledJson_NothingNewIsSet_SameTextAsBefore()
        {
            var level = CreateLevel();
            level.Objects.Add(new PlacedObject { ObjectType = "Goal", SubType = "Goal", TileX = 1, TileY = 0 });
            level.Objects.Add(new PlacedObject { ObjectType = "Pickup", SubType = "Energy", TileX = 383, TileY = 49 });
            level.Objects.Add(new PlacedObject { ObjectType = "Enemy", SubType = "Frost", TileX = 0, TileY = 0 });

            Assert.AreEqual(SavedBeforeProperties.ReplaceLineEndings(Environment.NewLine), TiledMapRepository.BuildTiledJson(level));
        }

        // ── Läsa och spara ───────────────────────────────────────────────────────

        [TestMethod]
        public void ParseTiledJson_HalfTile_KeepsExactPosition()
        {
            var obj = ParseObject(@"""x"": 920, ""y"": 328");

            Assert.AreEqual(57.5f, obj.X);
            Assert.AreEqual(20.5f, obj.Y);
            Assert.AreEqual(57, obj.TileX);
            Assert.AreEqual(20, obj.TileY);
        }

        [TestMethod]
        public void ParseTiledJson_NoProperties_NothingIsSet()
        {
            var level = Parse("", @"""x"": 0, ""y"": 0");

            Assert.AreEqual("False False null", DescribeMap(level));
            Assert.AreEqual("null null null null null", DescribeObject(level.Objects.Single()));
        }

        [TestMethod]
        public void BuildTiledJson_EverythingIsSet_SameAfterReading()
        {
            var level = CreateLevel();
            level.IsIcy = level.IsBossArena = true;
            level.StageNumber = 8;
            level.Objects.Add(new PlacedObject { ObjectType = "Goal", X = 57.5f, Y = 20.25f, TargetX = 2f, TargetY = 5.5f });
            level.Objects.Add(new PlacedObject { ObjectType = "Pickup", X = 1f, Y = 2f, CoinId = 93 });
            level.Objects.Add(new PlacedObject { ObjectType = "Enemy", X = 3f, Y = 4f, FromCor = 0, ToCor = 28 });

            var read = TiledMapRepository.ParseTiledJson(TiledMapRepository.BuildTiledJson(level))!;

            Assert.AreEqual("True True 8", DescribeMap(read));
            CollectionAssert.AreEqual(
                new[] { "null null null 2 5.5", "93 null null null null", "null 0 28 null null" },
                read.Objects.Select(DescribeObject).ToArray());
            Assert.AreEqual(57.5f, read.Objects[0].X);
            Assert.AreEqual(20.25f, read.Objects[0].Y);
        }

        [TestMethod]
        public void BuildTiledJson_WritesPropertiesTheWayTiledDoes()
        {
            var level = CreateLevel();
            level.IsIcy = true;
            level.Objects.Add(new PlacedObject { ObjectType = "Pickup", SubType = "Energy", CoinId = 7, TargetX = 2.5f });

            string json = string.Concat(TiledMapRepository.BuildTiledJson(level).Where(c => !char.IsWhiteSpace(c)));

            StringAssert.Contains(json, @"""properties"":[{""name"":""isIcy"",""type"":""bool"",""value"":true}],""tilesets""");
            StringAssert.Contains(json, @"""properties"":[{""name"":""coinId"",""type"":""int"",""value"":7},{""name"":""targetX"",""type"":""float"",""value"":2.5}]");
        }

        // ── Konstiga värden ──────────────────────────────────────────────────────

        [TestMethod]
        [DataRow("null")]
        [DataRow("5")]
        [DataRow(@"""text""")]
        [DataRow("[]")]
        [DataRow("{}")]
        [DataRow(@"{ ""coinId"": 5, ""isIcy"": true, ""stageNumber"": 3 }")]              // gammalt Tiled-format
        [DataRow(@"[null, 5, ""text"", [], {}]")]
        [DataRow(@"[{ ""value"": 5 }, { ""name"": ""coinId"" }, { ""name"": null, ""value"": 5 }, { ""name"": 5, ""value"": 5 }]")]
        [DataRow(@"[{ ""name"": ""coinId"", ""type"": ""int"", ""value"": ""5"" }, { ""name"": ""isIcy"", ""type"": ""bool"", ""value"": ""true"" }]")]
        [DataRow(@"[{ ""name"": ""coinId"", ""value"": 5.5 }, { ""name"": ""stageNumber"", ""value"": 99999999999 }, { ""name"": ""isIcy"", ""value"": 1 }]")]
        [DataRow(@"[{ ""name"": ""targetX"", ""value"": 1e50 }, { ""name"": ""targetY"", ""value"": null }, { ""name"": ""fromCor"", ""value"": {} }]")]
        [DataRow(@"[{ ""name"": ""\ud800"", ""value"": 5 }, { ""\ud800"": 5 }, { ""name"": ""coinId"", ""value"": ""\ud800"" }]")]
        public void ParseTiledJson_StrangeProperties_MapIsReadWithoutThem(string properties)
        {
            string field = $@"""properties"": {properties}";

            var level = Parse(field + ",", $@"""x"": 16, ""y"": 0, {field}");

            Assert.AreEqual("False False null", DescribeMap(level));
            Assert.AreEqual("null null null null null", DescribeObject(level.Objects.Single()));
            Assert.AreEqual(1, level.Objects.Single().TileX);
            Assert.IsFalse(TiledMapRepository.BuildTiledJson(level).Contains("properties"));
        }

        [TestMethod]
        public void ParseTiledJson_OneStrangeProperty_TheOthersAreRead()
        {
            var obj = ParseObject(@"""properties"": [5, { ""name"": ""\ud800"", ""value"": 1 }, { ""name"": ""coinId"", ""value"": 7 }]");

            Assert.AreEqual(7, obj.CoinId);
        }

        [TestMethod]
        public void BuildTiledJson_PositionTooLargeForANumber_IsSavedAsZero()
        {
            var level = CreateLevel();
            level.Objects.Add(new PlacedObject { ObjectType = "Pickup", SubType = "Energy", X = float.PositiveInfinity, Y = 1f });

            var read = TiledMapRepository.ParseTiledJson(TiledMapRepository.BuildTiledJson(level))!;

            Assert.AreEqual(0f, read.Objects.Single().X);
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────────

        private static PlacedObject ParseObject(string fields) => Parse("", fields).Objects.Single();

        private static LevelObj Parse(string mapFields, string objectFields) => TiledMapRepository.ParseTiledJson($@"{{
            ""width"": 2, ""height"": 1, {mapFields}
            ""layers"": [
                {{ ""name"": ""Tiles"", ""data"": [1, 1] }},
                {{ ""name"": ""Objects"", ""type"": ""objectgroup"", ""objects"": [{{ ""name"": ""Energy"", ""type"": ""Pickup"", {objectFields} }}] }}] }}")!;

        private static string DescribeMap(LevelObj level) => Join(level.IsIcy, level.IsBossArena, level.StageNumber);

        private static string DescribeObject(PlacedObject obj) => Join(obj.CoinId, obj.FromCor, obj.ToCor, obj.TargetX, obj.TargetY);

        private static string Join(params object?[] values)
            => string.Join(" ", values.Select(value => value == null ? "null" : Convert.ToString(value, CultureInfo.InvariantCulture)));

        private static LevelObj CreateLevel() => new()
        {
            Width = 2, Height = 1, TileIndex = new[] { 0, 5 }, AttributeIndex = new[] { 0, 1 },
            SpawnX = 0, SpawnY = 0, TilesetSource = "tilesheetfall.tsx",
        };
    }
}
