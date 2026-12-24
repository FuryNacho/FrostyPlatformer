#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models.Items;

namespace UnitTest
{
    /// <summary>
    /// Bilder, föremål och bandata ur de riktiga resurserna, som ligger i testets bin-mapp.
    /// </summary>
    [TestClass]
    public class GameAssetsTests
    {
        private const string Unknown = "finns inte";

        private readonly GameAssets _assets = new(new ReadWrite());

        // Går igenom alla namn, så att en ny bild som inte har lagts in i GameAssets syns här.
        // Stora och små bokstäver ska stämma, för Linux skiljer på dem.
        [TestMethod]
        [DynamicData(nameof(SpriteNames))]
        public void GetSpritePath_EveryName_IsAFileWithExactlyThatName(string name)
        {
            string path = _assets.GetSpritePath(name)!;

            Assert.IsNotNull(path);
            string[] files = Directory.GetFiles(Path.GetDirectoryName(path)!).Select(file => Path.GetFileName(file)).ToArray();
            CollectionAssert.Contains(files, name + ".png");
        }

        // Fienden Wind finns inte på någon bana, och Program hoppar över bilden.
        [TestMethod]
        [DataRow(SpriteRef.EnemyWind)]
        [DataRow(Unknown)]
        public void GetSpritePath_NotLoaded_IsNull(string name) => Assert.IsNull(_assets.GetSpritePath(name));

        [TestMethod]
        public void GetItem_Energy_IsTheSameObjectEveryTime()
        {
            Assert.IsInstanceOfType<ItemEnergi>(_assets.GetItem(ItemRef.Energi));
            Assert.AreSame(_assets.GetItem(ItemRef.Energi), _assets.GetItem(ItemRef.Energi));
        }

        [TestMethod]
        public void UnknownItemAndMap_AreNull()
        {
            Assert.IsNull(_assets.GetItem(Unknown));
            Assert.IsNull(_assets.GetMapData(Unknown));
        }

        [TestMethod]
        public void Constructor_SpriteIsMissing_LogsWhichOneAndThrows()
        {
            string root = Path.Combine(Path.GetTempPath(), "FrostyAssets_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var error = Assert.ThrowsExactly<FileLoadException>(() => new GameAssets(new ReadWrite(root, enableWriteToLog: true)));

                Assert.AreEqual("Could not Load resource", error.Message);
                StringAssert.Contains(File.ReadAllText(Path.Combine(root, "Log", "log.txt")),
                    $@"LoadSprite - Could not load resource. FriendlyName: {SpriteRef.TileSheetSpring}. Root: {root}. " +
                    $@"Path: \Resources\Assets\Sprites. FileName: \{SpriteRef.TileSheetSpring}. FileExtension: .png");
            }
            finally { Directory.Delete(root, recursive: true); }
        }

        // Ett objekt som ligger i ett statiskt fält på sin egen klass går att nå överallt ifrån, och då syns det
        // inte vem som använder det. Program ska skapa objekten och skicka dem vidare i stället.
        [TestMethod]
        public void Game_HasNoSingletons()
        {
            var singletons = typeof(GameAssets).Assembly.GetTypes()
                .Where(type => type.IsClass && !type.IsDefined(typeof(CompilerGeneratedAttribute)))
                .Where(type => type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                    .Any(field => field.FieldType == type))
                .Select(type => type.Name);

            Assert.AreEqual("", string.Join(", ", singletons));
        }

        private static IEnumerable<object[]> SpriteNames()
            => new[] { typeof(SpriteRef), typeof(SplashScreenRef) }
                .SelectMany(names => names.GetFields(BindingFlags.Public | BindingFlags.Static))
                .Select(field => (string)field.GetValue(null)!)
                .Where(name => name != SpriteRef.EnemyWind)
                .Select(name => new object[] { name });
    }
}
