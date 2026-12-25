#nullable enable
using FrostyPlatformer.Core;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Läser Tiled JSON-kartfiler från disk och konverterar dem till LevelObj.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Repository + Adapter
    ///
    /// MOTIVERING:
    /// Implementerar IMapRepository för Tiled JSON-formatet. Konverterar Tiled's
    /// lager-struktur och GID-offset (+1) till ett vanligt LevelObj med TileIndex och
    /// AttributeIndex. Resten av spelet (TileMapRenderer, CollisionSystem, CameraSystem)
    /// ser bara ett LevelObj och är okänsligt för kartformat.
    ///
    /// ANVÄNDNING:
    /// GameAssets och Program.LoadContent skapar var sin för spelets banor (MapData/Tiled/), och
    /// Program.LoadContent en till för egna banor (MapData/UserMaps/).
    /// Kartfiler genereras av Tools/ConvertMaps eller sparas direkt av in-game-editorn.
    /// Filerna läses och skrivs genom SafeFile, så att ett avbrott mitt i en sparning inte förstör banan.
    /// Saknas banans fil finns banan inte, även om en reservkopia ligger kvar: den hör till en borttagen bana.
    /// Det som skiljer de inbyggda banorna åt (hal mark, bannummer, energins nummer) sköter <see cref="TiledProperties"/>.
    /// ParseTiledJson är internal för att kunna testas utan fil-I/O via InternalsVisibleTo.
    /// </remarks>
    public class TiledMapRepository : IMapRepository
    {
        private readonly string _basePath;
        private readonly bool   _scanDirectory;
        private readonly SafeFile _files = new();

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private static readonly string[] KnownMapIds =
        {
            MapName.WorldMap,
            MapName.MapOne,   MapName.MapTwo,   MapName.MapThree,
            MapName.MapFour,  MapName.MapFive,  MapName.MapSix,
            MapName.MapSeven, MapName.MapEight
        };

        /// <summary>
        /// Initierar repositoryt med sökvägen till mappen med Tiled JSON-kartor.
        /// </summary>
        /// <param name="basePath">Sökväg till kartmappen.</param>
        /// <param name="scanDirectory">
        /// True = <see cref="GetAvailableMapIds"/> skannar filsystemet istället för
        /// att returnera den hårdkodade listan. Används för UserMaps/ där innehållet
        /// varierar beroende på vad användaren har sparat.
        /// </param>
        public TiledMapRepository(string basePath, bool scanDirectory = false)
        {
            _basePath      = basePath;
            _scanDirectory = scanDirectory;
        }

        /// <summary>För tester: se <see cref="SafeFile.BeforeDiskChange"/>.</summary>
        internal Action<string>? BeforeDiskChange
        {
            get => _files.BeforeDiskChange;
            set => _files.BeforeDiskChange = value;
        }

        /// <summary>
        /// Laddar och konverterar en Tiled JSON-kartfil till LevelObj. Är filen trasig, eller har den fel innehåll,
        /// läses reservkopian.
        /// Returnerar null om filen saknas eller om ingen av dem går att läsa. Ändrar aldrig något på disken.
        /// </summary>
        public LevelObj? Load(string mapId)
        {
            string path = PathTo(mapId);
            return File.Exists(path) ? _files.Read(path, ParseOrNull) : null;
        }

        private string PathTo(string mapId) => Path.Combine(_basePath, mapId + ".json");

        // En bana är hel om den går att läsa och har rimligt innehåll. Vilket fel det än är i en trasig fil är svaret null.
        private static LevelObj? ParseOrNull(string json)
        {
            try { return ParseTiledJson(json); }
            catch { return null; }
        }

        /// <summary>
        /// Returnerar samtliga kart-ID:n. Om <c>scanDirectory</c> är satt skannas
        /// filsystemet efter .json-filer; annars returneras den hårdkodade listan.
        /// </summary>
        public IEnumerable<string> GetAvailableMapIds()
        {
            if (!_scanDirectory) return KnownMapIds;
            if (!Directory.Exists(_basePath)) return Array.Empty<string>();
            return Directory.GetFiles(_basePath, "*.json")
                .Select(Path.GetFileNameWithoutExtension)!;
        }

        // ── Konverteringslogik (internal för enhetstestning) ──────────────────

        /// <summary>
        /// Parsar en Tiled JSON-sträng och konverterar till LevelObj.
        /// Förväntar sig lagret "Tiles" (obligatoriskt) och "Collision" (valfritt).
        /// Returnerar null om "Tiles"-lagret saknas eller om innehållet inte går att spela, se HasValidContent.
        /// Är texten inte en bana i JSON kastas ett fel.
        /// </summary>
        internal static LevelObj? ParseTiledJson(string json)
        {
            var map = JsonSerializer.Deserialize<TiledMapDto>(json, JsonOptions);
            if (map == null) return null;

            var tilesLayer     = map.Layers.FirstOrDefault(l => l.Name == "Tiles");
            var collisionLayer = map.Layers.FirstOrDefault(l => l.Name == "Collision");
            var objectsLayer   = map.Layers.FirstOrDefault(l => l.Type == "objectgroup" && l.Name == "Objects");

            // "Tiles"-lagret är obligatoriskt — utan det kan inget renderas
            if (tilesLayer == null) return null;
            if (!HasValidContent(map, tilesLayer, collisionLayer, objectsLayer)) return null;

            // firstgid är offset som Tiled lägger till alla GID:n; subtrahera för
            // att komma tillbaka till sprite-sheet-index som spelet förväntar sig
            int firstGid = map.Tilesets.Count > 0 ? map.Tilesets[0].FirstGid : 1;

            var level = new LevelObj
            {
                Width          = map.Width,
                Height         = map.Height,
                TileIndex      = ConvertTileData(tilesLayer.Data, firstGid),
                AttributeIndex = collisionLayer?.Data ?? new int[map.Width * map.Height],
                TilesetSource  = map.Tilesets.Count > 0 ? map.Tilesets[0].Source : "spring.tsx"
            };
            ReadMapProperties(level, map.Properties);

            if (objectsLayer != null)
            {
                var spawn = objectsLayer.Objects.FirstOrDefault(
                    o => o.Name == "PlayerSpawn");
                if (spawn != null)
                {
                    level.SpawnX = (int)(spawn.X / GameConstants.TileSize);
                    level.SpawnY = (int)(spawn.Y / GameConstants.TileSize);
                }

                foreach (var obj in objectsLayer.Objects)
                {
                    if (IsPlaced(obj)) level.Objects.Add(ToPlacedObject(obj));
                }
            }

            return level;
        }

        // Det här skulle annars krascha eller låsa spelet när banan ritas eller spelas.
        private static bool HasValidContent(TiledMapDto map, TiledLayerDto tiles, TiledLayerDto? collision, TiledLayerDto? objects)
        {
            // Storleken först: större än så här kan bredd gånger höjd slå runt eller ta slut på minnet.
            if (map.Width  is < 1 or > GameConstants.MaxMapSide) return false;
            if (map.Height is < 1 or > GameConstants.MaxMapSide) return false;

            // Kollisionen får saknas helt, då är inget fast.
            int tileCount = map.Width * map.Height;
            if (tiles.Data?.Length != tileCount) return false;
            if (collision?.Data != null && collision.Data.Length != tileCount) return false;

            // En tom text är okej, till exempel har en korsning på världskartan inget namn. Men null i filen är det inte.
            if (objects == null) return true;
            return objects.Objects != null
                && objects.Objects.TrueForAll(o => o is { Name: not null, Type: not null } && IsNearMap(o.X) && IsNearMap(o.Y))
                && objects.Objects.Count(IsPlaced) <= GameConstants.MaxMapObjects;
        }

        // Lite utanför banan är okej. Långt bort slår uträkningen av platsen på skärmen runt.
        // Fråga om platsen är innanför, inte om den är utanför: då stoppas även oändligheten och NaN.
        private static bool IsNearMap(float pixels) => Math.Abs(pixels / GameConstants.TileSize) <= GameConstants.MaxMapSide;

        // Starten är ingen vanlig sak på banan, och utan typ går det inte att veta vad föremålet är.
        private static bool IsPlaced(TiledObjectDto obj) => obj.Name != "PlayerSpawn" && !string.IsNullOrEmpty(obj.Type);

        private static void ReadMapProperties(LevelObj level, JsonElement json)
        {
            var properties    = TiledProperties.Read(json);
            level.IsIcy       = properties.Bool(TiledProperties.IsIcy);
            level.IsBossArena = properties.Bool(TiledProperties.IsBossArena);
            level.StageNumber = properties.Int(TiledProperties.StageNumber);
        }

        private static PlacedObject ToPlacedObject(TiledObjectDto obj)
        {
            var properties = TiledProperties.Read(obj.Properties);
            return new PlacedObject
            {
                ObjectType = obj.Type,
                SubType    = obj.Name,
                X          = obj.X / GameConstants.TileSize,
                Y          = obj.Y / GameConstants.TileSize,
                CoinId     = properties.Int(TiledProperties.CoinId),
                FromCor    = properties.Int(TiledProperties.FromCor),
                ToCor      = properties.Int(TiledProperties.ToCor),
                TargetX    = properties.Float(TiledProperties.TargetX),
                TargetY    = properties.Float(TiledProperties.TargetY)
            };
        }

        /// <summary>
        /// Sparar ett LevelObj till disk i Tiled JSON-format.
        /// Skapar målmappen automatiskt om den inte finns.
        /// Går något fel kastas felet och den gamla banan är orörd.
        /// </summary>
        public void Save(string mapId, LevelObj level)
        {
            Directory.CreateDirectory(_basePath);
            string path = PathTo(mapId);
            byte[] json = new UTF8Encoding(false).GetBytes(BuildTiledJson(level));

            // En ensam reservkopia hör till en borttagen bana och får inte bli den nya banans reservkopia.
            if (!File.Exists(path)) _files.DeleteBackup(path);
            _files.Write(path, json, ParseOrNull);
        }

        /// <summary>
        /// Tar bort kartfilen för angiven kart-ID och dess extrafiler. Gör inget om filen saknas.
        /// </summary>
        public void Delete(string mapId) => _files.Delete(PathTo(mapId));

        // ── Konverteringslogik (internal för enhetstestning) ──────────────────

        /// <summary>
        /// Konverterar ett LevelObj till en Tiled JSON-sträng.
        /// Omvänd operation mot ParseTiledJson — lägger tillbaka GID-offset.
        /// </summary>
        internal static string BuildTiledJson(LevelObj level)
        {
            var layers = new JsonArray();
            layers.Add(BuildTileLayer("Tiles",     level.Width, level.Height,
                level.TileIndex.Select(id => id > 0 ? id + 1 : 0).ToArray()));
            layers.Add(BuildTileLayer("Collision", level.Width, level.Height,
                level.AttributeIndex));

            if (level.HasSpawn || level.Objects.Count > 0)
                layers.Add(BuildObjectsLayer(level));

            var root = new JsonObject
            {
                ["width"]      = level.Width,
                ["height"]     = level.Height,
                ["tilewidth"]  = GameConstants.TileSize,
                ["tileheight"] = GameConstants.TileSize
            };
            TiledProperties.Write(root,
                (TiledProperties.StageNumber, level.StageNumber),
                (TiledProperties.IsIcy,       level.IsIcy),
                (TiledProperties.IsBossArena, level.IsBossArena));
            root["tilesets"] = new JsonArray
            {
                new JsonObject { ["firstgid"] = 1, ["source"] = level.TilesetSource }
            };
            root["layers"] = layers;

            return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
        }

        private static JsonObject BuildTileLayer(string name, int width, int height, int[] data)
        {
            var arr = new JsonArray();
            foreach (var v in data) arr.Add(JsonValue.Create(v));
            return new JsonObject
            {
                ["name"]   = name,
                ["type"]   = "tilelayer",
                ["width"]  = width,
                ["height"] = height,
                ["data"]   = arr
            };
        }

        private static JsonObject BuildObjectsLayer(LevelObj level)
        {
            var objects = new JsonArray();

            if (level.HasSpawn)
            {
                objects.Add(new JsonObject
                {
                    ["name"]   = "PlayerSpawn",
                    ["x"]      = level.SpawnX * GameConstants.TileSize,
                    ["y"]      = level.SpawnY * GameConstants.TileSize,
                    ["width"]  = GameConstants.TileSize,
                    ["height"] = GameConstants.TileSize
                });
            }

            foreach (var obj in level.Objects) objects.Add(BuildObject(obj));

            return new JsonObject
            {
                ["name"]    = "Objects",
                ["type"]    = "objectgroup",
                ["objects"] = objects
            };
        }

        private static JsonObject BuildObject(PlacedObject obj)
        {
            var json = new JsonObject
            {
                ["name"]   = obj.SubType,
                ["type"]   = obj.ObjectType,
                ["x"]      = ToPixels(obj.X),
                ["y"]      = ToPixels(obj.Y),
                ["width"]  = GameConstants.TileSize,
                ["height"] = GameConstants.TileSize
            };
            TiledProperties.Write(json,
                (TiledProperties.CoinId,  obj.CoinId),
                (TiledProperties.FromCor, obj.FromCor),
                (TiledProperties.ToCor,   obj.ToCor),
                (TiledProperties.TargetX, obj.TargetX),
                (TiledProperties.TargetY, obj.TargetY));
            return json;
        }

        // Oändlighet går inte att skriva i JSON. En orimligt stor plats i filen blir det, och sparas som 0.
        private static float ToPixels(float tiles)
            => float.IsFinite(tiles) ? tiles * GameConstants.TileSize : 0f;

        /// <summary>
        /// Subtraherar GID-offset från varje tile-värde.
        /// GID 0 betyder "ingen tile" i Tiled och mappas till sprite-index 0 (lufttile).
        /// </summary>
        private static int[] ConvertTileData(int[] data, int firstGid)
            => data.Select(gid => gid > 0 ? gid - firstGid : 0).ToArray();

        // ── Tiled JSON-DTOs (interna, används bara vid deserialisering) ────────

        private sealed class TiledMapDto
        {
            public int Width    { get; set; }
            public int Height   { get; set; }
            public List<TiledLayerDto>   Layers   { get; set; } = new();
            public List<TiledTilesetDto> Tilesets { get; set; } = new();
            public JsonElement Properties { get; set; }
        }

        private sealed class TiledLayerDto
        {
            public string Name { get; set; } = "";
            public string Type { get; set; } = "tilelayer";
            public int[]  Data { get; set; } = Array.Empty<int>();
            public List<TiledObjectDto> Objects { get; set; } = new();
        }

        private sealed class TiledObjectDto
        {
            public string Name   { get; set; } = "";
            public string Type   { get; set; } = "";
            public float  X      { get; set; }
            public float  Y      { get; set; }
            public JsonElement Properties { get; set; }
        }

        private sealed class TiledTilesetDto
        {
            public int    FirstGid { get; set; } = 1;
            public string Source   { get; set; } = "";
        }
    }
}
