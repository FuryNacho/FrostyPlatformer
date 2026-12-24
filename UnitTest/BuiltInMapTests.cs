#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Commands;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Items;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Systems;

namespace UnitTest
{
    /// <summary>
    /// Jämför allt på varje inbyggd bana med ett facit i Data/Maps, en rad per objekt.
    /// Skiljer något skrivs det testet fick till ActualMaps i testets bin-mapp. Facit skapades
    /// genom att de filerna kopierades till Data/Maps för hand, när banorna låg i Map.cs.
    /// </summary>
    [TestClass]
    [DoNotParallelize] // Portalerna skriver i Aggregate.Instance, som alla delar.
    public class BuiltInMapTests
    {
        private const int LastStage = 9;
        private const int NoSpawn = 0;
        private const string EndOfFile = "(slut på filen)";

        private static readonly string[] MapNames =
        {
            MapName.WorldMap, MapName.MapOne, MapName.MapTwo, MapName.MapThree, MapName.MapFour,
            MapName.MapFive, MapName.MapSix, MapName.MapSeven, MapName.MapEight, MapName.MapTen,
        };

        // Den aktiva spelaren som banorna frågar efter. Touch byter ut objektet varje gång, precis som spelet gör
        // när ett spel börjar om eller laddas, så en bana som håller fast i ett gammalt objekt upptäcks.
        private static SaveSlot _activePlayer = new();

        private ScriptProcessor _savedScript = null!;
        private bool _savedSwitchedState;

        [TestInitialize]
        public void SaveSharedState()
        {
            _savedScript = Aggregate.Instance.Script;
            _savedSwitchedState = Aggregate.Instance.HasSwitchedState;
        }

        [TestCleanup]
        public void RestoreSharedState()
        {
            Aggregate.Instance.Script = _savedScript;
            Aggregate.Instance.HasSwitchedState = _savedSwitchedState;
        }

        [TestMethod]
        [DynamicData(nameof(AllMaps))]
        public void Map_MatchesExpectedFile(string name)
        {
            AssertSameLines(name, ReadExpected(name), DescribeMap(CreateMap(name)));
        }

        // Spelet har kvar samma banobjekt när spelaren går in på banan igen.
        [TestMethod]
        [DynamicData(nameof(AllMaps))]
        public void PopulateDynamics_SecondVisit_GivesUntouchedNewObjects(string name)
        {
            var map = CreateMap(name);
            var firstVisit = ObjectsOn(map);
            firstVisit.ForEach(LeaveTraces);

            var secondVisit = ObjectsOn(map);

            Assert.AreEqual(firstVisit.Count, secondVisit.Count);
            Assert.IsFalse(secondVisit.Intersect(firstVisit, ReferenceEqualityComparer.Instance).Any(), $"{name} återanvänder objekt.");
            AssertSameLines(name, ReadExpected(name), DescribeMap(map, secondVisit));
        }

        [TestMethod]
        [DynamicData(nameof(AllMaps))]
        public void OnInteraction_NotAPortal_NothingHappens(string name)
        {
            var map = CreateMap(name);
            var others = ObjectsOn(map).Where(o => o is not Teleport).Append(new DynamicCreatureEnemyWalrus());

            foreach (var other in others)
                Assert.AreEqual(DescribeProgress(stage: 0, NoSpawn, switchedState: false, "inget"), Touch(map, other, stage: 0));
        }

        [TestMethod]
        [DataRow(MapName.MapOne, 1, 4)]
        [DataRow(MapName.MapTwo, 5, 12)]
        [DataRow(MapName.MapThree, 13, 20)]
        [DataRow(MapName.MapFour, 21, 31)]
        [DataRow(MapName.MapFive, 32, 39)]
        [DataRow(MapName.MapSix, 40, 55)]
        [DataRow(MapName.MapSeven, 56, 77)]
        [DataRow(MapName.MapEight, 78, 93)]
        public void CoinId_EachMap_HasItsOwnNumbers(string name, int first, int last)
        {
            CollectionAssert.AreEqual(Enumerable.Range(first, last - first + 1).ToList(), CoinIdsOn(name));
        }

        [TestMethod]
        public void CoinId_AllMaps_EveryNumberExactlyOnce()
        {
            var all = MapNames.SelectMany(CoinIdsOn).Order().ToList();

            CollectionAssert.AreEqual(Enumerable.Range(1, GameConstants.TotalEnergiCount).ToList(), all);
        }

        // Windows struntar i stora och små bokstäver i filnamn, men det gör inte Linux.
        [TestMethod]
        public void MapFiles_EveryMapName_HasFileWithExactlyThatName()
        {
            var files = Directory.GetFiles(MapFileAssets.Folder).Select(Path.GetFileName)
                .ToHashSet(StringComparer.Ordinal);
            // MapNine är bara namnet på en nod på världskartan, ingen egen bana.
            var missing = typeof(MapName).GetFields().Select(field => (string)field.GetValue(null)!)
                .Where(name => name != MapName.MapNine && !files.Contains(name + ".json"))
                .ToList();

            Assert.AreEqual("", string.Join(", ", missing), "Banor utan fil med exakt samma namn.");
        }

        // ── Banorna ──────────────────────────────────────────────────────────────

        private static IEnumerable<object[]> AllMaps() => MapNames.Select(name => new object[] { name });

        private static Map CreateMap(string name) => CreateMap(name, new MapFileAssets());

        // Enda stället som vet hur en inbyggd bana skapas. Används också av IcyMapTests.
        internal static Map CreateMap(string name, IAssets assets)
        {
            var enemies = new EnemyFactory();
            var items = new ItemFactory();
            return name == MapName.WorldMap
                ? new WorldMap(assets, enemies, items)
                : new LevelMap(name, assets, enemies, items, () => _activePlayer);
        }

        private static List<DynamicGameObject> ObjectsOn(Map map)
        {
            var objects = new List<DynamicGameObject>();
            map.PopulateDynamics(objects);
            return objects;
        }

        private static List<int> CoinIdsOn(string name)
            => ObjectsOn(CreateMap(name)).Select(o => o.CoinId).Where(id => id != 0).Order().ToList();

        // Ändrar det som ett besök på banan kan ändra.
        private static void LeaveTraces(DynamicGameObject obj)
        {
            obj.px++;
            obj.py++;
            obj.CoinId++;
            obj.FromCor++;
            obj.ToCor++;
            obj.Redundant = true;
            if (obj is Creature creature) creature.Health = 0;
            if (obj is DynamicItem item) item.Collected = true;
            if (obj is Teleport portal) portal.MapPosY++;
        }

        // ── Från bana till text ──────────────────────────────────────────────────

        private static List<string> DescribeMap(Map map) => DescribeMap(map, ObjectsOn(map));

        private static List<string> DescribeMap(Map map, List<DynamicGameObject> objects)
        {
            var lines = DescribeValues(map);
            lines.Add($"Antal objekt={objects.Count}");
            lines.AddRange(objects.Select(o => DescribeObject(o, map)));
            lines.AddRange(objects.OfType<Teleport>().SelectMany(portal => DescribePortal(map, portal)));
            return lines;
        }

        private static List<string> DescribeValues(Map map) => new()
        {
            $"Name={map.Name}",
            $"SpritePath={map.SpritePath}",
            $"Width={map.Width}",
            $"Height={map.Height}",
            $"IsIcy={map.IsIcy}",
            $"IsBossArena={map.IsBossArena}",
            $"MapSeason={Format(map.MapSeason, map)}",
            $"Årstid i spelet={Format(map.MapSeason ?? SeasonHelper.FromMapName(map.Name), map)}",
            $"GetIndex={Checksum(map, map.GetIndex)}",
            $"GetSolid={Checksum(map, map.GetSolid)}",
        };

        private static string Checksum<T>(Map map, Func<int, int, T> valueAt)
        {
            var values = from y in Enumerable.Range(0, map.Height)
                         from x in Enumerable.Range(0, map.Width)
                         select valueAt(x, y);
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join(",", values))));
        }

        // Klassens egna värden skrivs alltid. Ärvda skrivs bara när banan har ändrat dem.
        private static string DescribeObject(DynamicGameObject obj, Map map)
        {
            var untouched = CreateUntouched(obj);
            var rest = obj.GetType().GetProperties()
                .Where(p => p.CanRead && !IsAlwaysFirst(p))
                .Where(p => IsOwn(p, obj) || !Equals(p.GetValue(obj), p.GetValue(untouched)))
                .OrderBy(p => p.Name, StringComparer.Ordinal)
                .Select(p => $" {p.Name}={Format(p.GetValue(obj), map)}");
            return $"{obj.GetType().Name} px={Format(obj.px, map)} py={Format(obj.py, map)} CoinId={obj.CoinId}{string.Concat(rest)}";
        }

        private static bool IsAlwaysFirst(PropertyInfo property)
            => property.Name is nameof(DynamicGameObject.px) or nameof(DynamicGameObject.py) or nameof(DynamicGameObject.CoinId);

        private static bool IsOwn(PropertyInfo property, DynamicGameObject obj)
            => property.GetMethod!.GetBaseDefinition().DeclaringType == obj.GetType();

        private static DynamicGameObject CreateUntouched(DynamicGameObject obj) => obj switch
        {
            Teleport         => new Teleport(0, 0, "", 0, 0),
            DynamicItem item => new DynamicItem(0, 0, item.item),
            _                => (DynamicGameObject)Activator.CreateInstance(obj.GetType())!,
        };

        private static string Format(object? value, Map map) => value switch
        {
            null             => "null",
            string text      => text,
            bool yes         => yes.ToString(),
            float number     => number.ToString("R", CultureInfo.InvariantCulture),
            IFormattable any => any.ToString(null, CultureInfo.InvariantCulture),
            Item item        => item.GetType().Name,
            IMapData arena   => ReferenceEquals(arena, map) ? "banan själv" : "en annan bana",
            _                => throw new NotSupportedException($"Testet vet inte hur {value.GetType()} skrivs."),
        };

        // ── När hjälten rör något ────────────────────────────────────────────────

        private static IEnumerable<string> DescribePortal(Map map, Teleport portal)
            => Enumerable.Range(0, LastStage + 1).Select(stage => $"Portal vid StageCompleted={stage}: {Touch(map, portal, stage)}");

        private static string Touch(Map map, DynamicGameObject target, int stage)
        {
            var player = _activePlayer = new SaveSlot { StageCompleted = stage, SpawnAtWorldMap = NoSpawn };
            var script = new RecordingScript();
            Aggregate.Instance.Script = script;
            Aggregate.Instance.HasSwitchedState = false;

            map.OnInteraction(new List<DynamicGameObject> { target }, target, FrostyPlatformer.Enum.NATURE.WALK);

            return DescribeProgress(player.StageCompleted, player.SpawnAtWorldMap,
                Aggregate.Instance.HasSwitchedState, DescribeCommands(script.Commands, map));
        }

        private static string DescribeProgress(int stage, int spawn, bool switchedState, string command)
            => $"StageCompleted={stage} SpawnAtWorldMap={spawn} HasSwitchedState={switchedState} kommando={command}";

        private static string DescribeCommands(List<Command> commands, Map map)
            => commands.Count == 0 ? "inget" : string.Join(", ", commands.Cast<CommandChangeMap>()
                .Select(c => $"{c.MapName} {Format(c.MapPosX, map)} {Format(c.MapPosY, map)}"));

        // ── Jämförelsen med facit ────────────────────────────────────────────────

        private static string[] ReadExpected(string name)
            => File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Data", "Maps", name + ".txt"));

        private static void AssertSameLines(string name, IReadOnlyList<string> expected, IReadOnlyList<string> actual)
        {
            for (int i = 0; i < Math.Max(expected.Count, actual.Count); i++)
            {
                string expectedLine = expected.ElementAtOrDefault(i) ?? EndOfFile;
                string actualLine = actual.ElementAtOrDefault(i) ?? EndOfFile;
                if (expectedLine == actualLine) continue;

                Assert.Fail($"{name}, rad {i + 1}\nFörväntat: {expectedLine}\nFick:      {actualLine}\nAllt testet fick: {SaveActual(name, actual)}");
            }
        }

        private static string SaveActual(string name, IEnumerable<string> lines)
        {
            string folder = Path.Combine(AppContext.BaseDirectory, "ActualMaps");
            Directory.CreateDirectory(folder);
            string path = Path.Combine(folder, name + ".txt");
            File.WriteAllLines(path, lines);
            return path;
        }

        // ── Testversioner ────────────────────────────────────────────────────────

        // Riktiga banfiler och riktig energi. Bildens nyckel får stå som sökväg.
        internal sealed class MapFileAssets : IAssets
        {
            public static readonly string Folder = Path.Combine(AppContext.BaseDirectory,
                MapPath.Resources, MapPath.Assets, MapPath.MapData, MapPath.Tiled);

            private readonly TiledMapRepository _maps = new(Folder);

            public string? GetSpritePath(string name) => name;
            public Item? GetItem(string name) => name == ItemRef.Energi ? new ItemEnergi() : null;
            public LevelObj? GetMapData(string name)
                => _maps.Load(name) ?? throw new FileNotFoundException($"Banfilen {name} saknas eller är trasig.");
        }

        private sealed class RecordingScript : ScriptProcessor
        {
            public List<Command> Commands { get; } = new();
            public override void AddCommand(Command cmd) => Commands.Add(cmd);
        }
    }
}
