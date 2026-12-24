#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Items;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.Core
{
    public class Aggregate : IAssets
    {
        private static readonly object padlock = new object();
        private static Aggregate? instance = null;
        Aggregate()
        {
        }
        public static Aggregate Instance
        {
            get
            {
                lock (padlock)
                {
                    if (instance == null)
                    {
                        instance = new Aggregate();
                    }
                    return instance;
                }
            }
        }
        /// <summary>Sätts i Load() — null! före dess (garanterat initierat via Load).</summary>
        private ReadWrite ReadWrite { get; set; } = null!;
        private Dictionary<string, string> MapSpritePaths { get; set; } = new Dictionary<string, string>();
        private Dictionary<string, Map> MapMaps { get; set; } = new Dictionary<string, Map>();
        private Dictionary<string, Item> MapItems { get; set; } = new Dictionary<string, Item>();
        private FrostyPlatformer.Systems.IMapRepository MapRepository { get; set; } = null!;
        private string PathSprites => $@"\{MapPath.Resources}\{MapPath.Assets}\{MapPath.Sprites}";

        /// <param name="effectsRandom">Slumpen som portaler och energi delar med snön.</param>
        /// <param name="script">Kön där portalerna lägger kartbyten.</param>
        /// <param name="progress">Får veta när en bana är klarad.</param>
        internal void Load(ReadWrite readWrite, Random effectsRandom, IScriptSystem script, IStageProgress progress)
        {
            ReadWrite = readWrite;

            string tiledMapPath = Path.Combine(ReadWrite.GetRoot, MapPath.Resources, MapPath.Assets, MapPath.MapData, MapPath.Tiled);
            MapRepository = new FrostyPlatformer.Systems.TiledMapRepository(tiledMapPath);
            LoadSprites();
            LoadMaps(effectsRandom, script, progress);
            LoadItems();
        }

        private void LoadSprites()
        {
            // Sprite-filnamnet matchar alltid nyckeln — lokal helper eliminerar upprepningen.
            void Spr(string key) => LoadSprite(key, PathSprites, @"\" + key, FileExt.Png);

            Spr(SpriteRef.TileSheetSpring);
            Spr(SpriteRef.TileSheetSummer);
            Spr(SpriteRef.TileSheetFall);
            Spr(SpriteRef.TileSheetWinter);
            Spr(SpriteRef.TileSheetBoss);
            Spr(SpriteRef.TileSheetCustom);
            Spr(SpriteRef.TileSheetWorldMap);
            Spr(SpriteRef.Font);
            Spr(SpriteRef.Hero);
            Spr(SpriteRef.Items);
            Spr(SpriteRef.EnemyPenguin);
            Spr(SpriteRef.EnemyWalrus);
            Spr(SpriteRef.EnemyFrost);
            Spr(SpriteRef.MirrorScarlet);
            Spr(SpriteRef.SwarmCopy);
            Spr(SpriteRef.GiantBody);
            Spr(SpriteRef.GiantArm);
            Spr(SpriteRef.GiantWeakPoint);
            Spr(SpriteRef.GiantHazard);
            Spr(SplashScreenRef.Start);
            Spr(SplashScreenRef.End);
            Spr(SpriteRef.EndArt);
        }

        private void LoadSprite(string FriendlyName, string FilePath, string FileName, string FileExtension)
        {
            var fullDirectory = ReadWrite.CreateIfNotExists(FilePath, FileName, FileExtension, false);
            if (!string.IsNullOrEmpty(fullDirectory))
            {
                MapSpritePaths.Add(FriendlyName, fullDirectory);
            }
            else
            {
                ReadWrite.WriteToLog(String.Format("LoadSprite - Could not load resource. FriendlyName: {0}. Root: {1}. Path: {2}. FileName: {3}. FileExtension: {4}",
                    FriendlyName, ReadWrite.GetRoot, FilePath, FileName, FileExtension));
                throw new FileLoadException("Could not Load resource");
            }
        }

        // De inbyggda banorna. Världskartan har en egen klass.
        private static readonly string[] LevelNames =
        {
            MapName.MapOne,   MapName.MapTwo,   MapName.MapThree,
            MapName.MapFour,  MapName.MapFive,  MapName.MapSix,
            MapName.MapSeven, MapName.MapEight, MapName.MapTen,
        };

        private void LoadMaps(Random effectsRandom, IScriptSystem script, IStageProgress progress)
        {
            var enemyFactory = new EnemyFactory();
            var itemFactory  = new ItemFactory(effectsRandom);

            var wm = new WorldMap(this, enemyFactory, itemFactory);
            MapMaps.Add(MapName.WorldMap, wm);

            foreach (var name in LevelNames)
                MapMaps.Add(name, new LevelMap(name, this, enemyFactory, itemFactory, effectsRandom, script, progress));
        }

        private void LoadItems()
        {
            var e = new ItemEnergi();
            MapItems.Add(ItemRef.Energi, e);
        }

        public LevelObj? GetMapData(string name) => MapRepository.Load(name);

        /// <summary>
        /// Returnerar den fullständiga filsökvägen till en laddad sprite.
        /// Används av RaylibRenderContext.RegisterSprite för att ladda sprites motor-agnostiskt.
        /// </summary>
        public string? GetSpritePath(string name) =>
            MapSpritePaths.TryGetValue(name, out var path) ? path : null;

        public Item? GetItem(string name) =>
            MapItems.TryGetValue(name, out var item) ? item : null;

        public Map? GetMap(string name) =>
            MapMaps.TryGetValue(name, out var map) ? map : null;
    }
}
