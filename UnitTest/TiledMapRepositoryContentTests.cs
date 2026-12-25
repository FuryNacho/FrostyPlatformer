#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Global;
using FrostyPlatformer.Models;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;

namespace UnitTest
{
    /// <summary>
    /// En banfil som är giltig JSON men har fel innehåll räknas som trasig, så att den aldrig kraschar spelet.
    /// Att reservkopian tar över och att filen läggs undan testas i <see cref="TiledMapRepositorySafetyTests"/>.
    /// </summary>
    [TestClass]
    public class TiledMapRepositoryContentTests
    {
        private const int MaxSide = GameConstants.MaxMapSide, MaxObjects = GameConstants.MaxMapObjects;

        private static string Json(int width, int height, int tiles, string? collision = null, string objects = "")
        {
            string solid = collision == null ? "" : $", {{\"name\":\"Collision\"{collision}}}";
            return $"{{\"width\":{width},\"height\":{height},\"layers\":[{{\"name\":\"Tiles\",\"data\":[{Numbers(tiles)}]}}{solid}, " +
                   $"{{\"name\":\"Objects\",\"type\":\"objectgroup\",\"objects\":[{objects}]}}]}}";
        }

        private static string Numbers(int count) => string.Join(',', Enumerable.Repeat(1, count));

        // Som i spelet: går banan inte att läsa, av vilket skäl som helst, är svaret null.
        private static LevelObj? Read(string json)
        {
            string folder = Path.Combine(Path.GetTempPath(), "FrostyMaps_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            try
            {
                File.WriteAllText(Path.Combine(folder, "slot1.json"), json);
                return new TiledMapRepository(folder).Load("slot1");
            }
            finally { Directory.Delete(folder, recursive: true); }
        }

        // ── Storlek ──────────────────────────────────────────────────────────────

        [TestMethod]
        [DataRow(0, 1, 0)]
        [DataRow(1, 0, 0)]
        [DataRow(0, 0, 0)]
        [DataRow(-1, -1, 1)]
        [DataRow(-2, 1, 2)]
        [DataRow(MaxSide + 1, 1, MaxSide + 1)]
        [DataRow(1, MaxSide + 1, MaxSide + 1)]
        [DataRow(65536, 65536, 0,               DisplayName = "slår runt till 0")]
        [DataRow(65537, 65537, 131073,          DisplayName = "slår runt till ett litet tal")]
        [DataRow(int.MaxValue, int.MaxValue, 1, DisplayName = "slår runt till 1")]
        public void Size_OutsideTheLimits_IsBroken(int width, int height, int tiles)
            => Assert.IsNull(Read(Json(width, height, tiles)));

        [TestMethod]
        [DataRow(1, 1)]
        [DataRow(MaxSide, 1)]
        [DataRow(1, MaxSide)]
        [DataRow(MaxSide, MaxSide)]
        public void Size_AtTheLimits_IsRead(int width, int height)
        {
            var map = Read(Json(width, height, width * height))!;

            Assert.AreEqual((width, height), (map.Width, map.Height));
            Assert.AreEqual(width * height, map.AttributeIndex.Length);
        }

        [TestMethod]
        public void Size_IsCheckedBeforeAnyMemoryIsUsed()
        {
            string json = Json(12000, 12000, 0);
            long before = GC.GetAllocatedBytesForCurrentThread();

            Assert.IsNull(TiledMapRepository.ParseTiledJson(json));

            Assert.IsTrue(GC.GetAllocatedBytesForCurrentThread() - before < 1_000_000);
        }

        // ── Rutor och kollision ──────────────────────────────────────────────────

        [TestMethod]
        [DataRow(0)]
        [DataRow(5)]
        [DataRow(7)]
        public void Tiles_WrongLength_IsBroken(int tiles) => Assert.IsNull(Read(Json(3, 2, tiles)));

        [TestMethod]
        [DataRow(",\"data\":[]",              DisplayName = "tom")]
        [DataRow("",                          DisplayName = "lagret finns men har ingen data")]
        [DataRow(",\"data\":[0,1,0,0,1]",     DisplayName = "en för lite")]
        [DataRow(",\"data\":[0,1,0,0,1,0,0]", DisplayName = "en för mycket")]
        public void Collision_WrongLength_IsBroken(string collision) => Assert.IsNull(Read(Json(3, 2, 6, collision)));

        [TestMethod]
        public void Collision_RightLength_IsRead()
            => CollectionAssert.AreEqual(new[] { 0, 1, 0, 0, 1, 0 }, Read(Json(3, 2, 6, ",\"data\":[0,1,0,0,1,0]"))!.AttributeIndex);

        /// <summary>Utan kollision är inget fast. Så var det förut också.</summary>
        [TestMethod]
        [DataRow(null,             DisplayName = "inget lager")]
        [DataRow(",\"data\":null", DisplayName = "data är null")]
        public void Collision_Missing_NothingIsSolid(string? collision)
            => CollectionAssert.AreEqual(new int[6], Read(Json(3, 2, 6, collision))!.AttributeIndex);

        // ── Föremål ──────────────────────────────────────────────────────────────

        [TestMethod]
        [DataRow("null")]
        [DataRow("{\"name\":null,\"type\":\"Enemy\"}")]
        [DataRow("{\"name\":\"Frost\",\"type\":null}")]
        [DataRow("{\"name\":\"PlayerSpawn\",\"type\":null}")]
        public void Object_Null_IsBroken(string broken)
        {
            const string Goal = "{\"name\":\"Goal\",\"type\":\"Goal\"}";

            Assert.IsNull(Read(Json(3, 2, 6, objects: broken)));
            Assert.IsNull(Read(Json(3, 2, 6, objects: $"{Goal},{broken},{Goal}")));
        }

        [TestMethod]
        [DataRow("{\"name\":\"PlayerSpawn\",\"x\":16,\"y\":0}",             0)]
        [DataRow("{\"name\":\"\",\"type\":\"StopPoint\",\"x\":16,\"y\":0}", 1)]
        [DataRow("{\"type\":\"Enemy\"}",                                    1)]
        [DataRow("{\"name\":\"Frost\",\"type\":\"\"}",                      0)]
        [DataRow("{}",                                                      0)]
        [DataRow("{\"name\":\"Okänd\",\"type\":\"Okänd\",\"x\":-16}",       1)]
        public void Object_EmptyOrMissingText_IsReadAsBefore(string obj, int expected)
            => Assert.AreEqual(expected, Read(Json(3, 2, 6, objects: obj))!.Objects.Count);

        [TestMethod]
        [DataRow(MaxObjects,     true)]
        [DataRow(MaxObjects + 1, false)]
        public void Objects_LimitDoesNotCountTheSpawn(int count, bool isRead)
        {
            var objects = Enumerable.Repeat("{\"name\":\"Frost\",\"type\":\"Enemy\"}", count).Prepend("{\"name\":\"PlayerSpawn\"}");

            Assert.AreEqual(isRead ? count : -1, Read(Json(3, 2, 6, objects: string.Join(',', objects)))?.Objects.Count ?? -1);
        }

        // ── Plats ────────────────────────────────────────────────────────────────

        private const int Edge = MaxSide * GameConstants.TileSize;   // i pixlar, som i filen

        private const string Start = "\"PlayerSpawn\"", Portal = "\"Goal\",\"type\":\"Goal\"",
                             Frost = "\"Frost\",\"type\":\"Enemy\"", Energy = "\"Energy\",\"type\":\"Pickup\"";

        private static LevelObj? ReadWithObjectAt(string nameAndType, string x, string y)
            => Read(Json(3, 2, 6, objects: $"{{\"name\":{nameAndType},\"x\":{x},\"y\":{y}}}"));

        /// <summary>En portal långt bort kraschade spelet när den ritades, och en start långt bort gick att spela från.</summary>
        [TestMethod]
        [DataRow(Start)]
        [DataRow(Portal)]
        [DataRow(Frost)]
        [DataRow(Energy)]
        public void Object_FarAway_IsBroken(string nameAndType)
        {
            // 1e39 får inte plats i en float och blir oändligheten.
            string[] tooFar = { "1e30", "-1e30", "1e39", "-1e39", $"{Edge + 1}", $"{-Edge - 1}" };

            var read = tooFar.SelectMany(far => new[] { (X: far, Y: "0"), (X: "0", Y: far) })
                             .Where(at => ReadWithObjectAt(nameAndType, at.X, at.Y) != null);

            Assert.AreEqual("", string.Join(" ", read));
        }

        [TestMethod]
        [DataRow(Edge, Edge)]
        [DataRow(-Edge, -Edge)]
        [DataRow(-16, -16,  DisplayName = "strax utanför till vänster och uppåt")]
        [DataRow(3 * 16, 2 * 16, DisplayName = "strax utanför till höger och nedåt")]
        public void Object_OutsideTheMapButNotFarAway_IsRead(int x, int y)
        {
            foreach (string nameAndType in new[] { Portal, Frost, Energy })
            {
                var obj = ReadWithObjectAt(nameAndType, $"{x}", $"{y}")!.Objects.Single();
                Assert.AreEqual((x / 16f, y / 16f), (obj.X, obj.Y));
            }

            var map = ReadWithObjectAt(Start, $"{x}", $"{y}")!;
            Assert.AreEqual((x / 16, y / 16), (map.SpawnX, map.SpawnY));
        }

        // ── Det som ska fungera som förut ────────────────────────────────────────

        [TestMethod]
        public void LargestEditorMap_Full_SurvivesSaveAndLoad()
        {
            var map = EditorMap.CreateNew("slot1", 256, 256, "tilesheetfall.tsx").Level;
            for (int i = 0; i < MaxObjects; i++)
                map.Objects.Add(new PlacedObject { ObjectType = "Enemy", SubType = "Frost", TileX = i % 256, TileY = i / 256 });
            map.TileIndex[^1] = 7;

            var read = Read(TiledMapRepository.BuildTiledJson(map))!;

            Assert.AreEqual((256, 256, 1, 1), (read.Width, read.Height, read.SpawnX, read.SpawnY));
            CollectionAssert.AreEqual(map.TileIndex, read.TileIndex);
            Assert.AreEqual(MaxObjects, read.Objects.Count);
        }

        /// <summary>Vad som ligger på banorna jämförs i <see cref="BuiltInMapTests"/>. Här gäller det varje fil i mappen.</summary>
        [TestMethod]
        [DynamicData(nameof(BuiltInFiles))]
        public void BuiltInMap_IsRead(string mapId)
        {
            var map = new TiledMapRepository(BuiltInFolder).Load(mapId)!;

            Assert.AreEqual(map.Width * map.Height, map.TileIndex.Length);
            Assert.AreEqual(map.TileIndex.Length, map.AttributeIndex.Length);
        }

        private static readonly string BuiltInFolder = Path.Combine(AppContext.BaseDirectory, "Resources", "Assets", "MapData", "Tiled");

        private static IEnumerable<object[]> BuiltInFiles()
            => Directory.GetFiles(BuiltInFolder, "*.json").Select(file => new object[] { Path.GetFileNameWithoutExtension(file) });
    }
}
