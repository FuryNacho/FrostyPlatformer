#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Items;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.Core
{
    /// <summary>
    /// Spelets bilder, föremål och bandata, hämtade ur Resources-mappen.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Repository
    ///
    /// MOTIVERING:
    /// Den som ska rita en bild eller bygga en bana frågar efter ett namn och behöver inte veta
    /// var filen ligger. Saknas en bild märks det när spelet startar, inte mitt i en bana.
    ///
    /// ANVÄNDNING:
    /// Skapas en gång i Program.Initialize, före BuiltInMaps. States når den genom GameServices.Assets.
    /// </remarks>
    public class GameAssets : IAssets
    {
        private const string SpriteFolder = $@"\{MapPath.Resources}\{MapPath.Assets}\{MapPath.Sprites}";

        // Namnet på bilden är också filens namn. EnemyWind är inte med: fienden finns inte på någon bana.
        private static readonly string[] SpriteNames =
        {
            SpriteRef.TileSheetSpring, SpriteRef.TileSheetSummer, SpriteRef.TileSheetFall, SpriteRef.TileSheetWinter,
            SpriteRef.TileSheetBoss,   SpriteRef.TileSheetCustom, SpriteRef.TileSheetWorldMap,
            SpriteRef.Font,            SpriteRef.Hero,            SpriteRef.Items,
            SpriteRef.EnemyPenguin,    SpriteRef.EnemyWalrus,     SpriteRef.EnemyFrost,
            SpriteRef.MirrorScarlet,   SpriteRef.SwarmCopy,
            SpriteRef.GiantBody,       SpriteRef.GiantArm,        SpriteRef.GiantWeakPoint,  SpriteRef.GiantHazard,
            SplashScreenRef.Start,     SplashScreenRef.End,       SpriteRef.EndArt,
        };

        private readonly Dictionary<string, string> _spritePaths;
        private readonly Dictionary<string, Item> _items = new() { [ItemRef.Energi] = new ItemEnergi() };
        private readonly TiledMapRepository _maps;

        /// <summary>Letar upp alla bilder. Bandata läses först när någon frågar efter den.</summary>
        /// <exception cref="FileLoadException">En bild saknas. Vilken det är står i loggen, om den är på.</exception>
        public GameAssets(ReadWrite readWrite)
        {
            _spritePaths = SpriteNames.ToDictionary(name => name, name => FindSprite(readWrite, name));
            _maps = new TiledMapRepository(
                Path.Combine(readWrite.GetRoot, MapPath.Resources, MapPath.Assets, MapPath.MapData, MapPath.Tiled));
        }

        /// <inheritdoc/>
        public string? GetSpritePath(string name) => _spritePaths.GetValueOrDefault(name);

        /// <inheritdoc/>
        public Item? GetItem(string name) => _items.GetValueOrDefault(name);

        /// <inheritdoc/>
        public LevelObj? GetMapData(string name) => _maps.Load(name);

        private static string FindSprite(ReadWrite readWrite, string name)
        {
            string fileName = @"\" + name;
            string path = readWrite.CreateIfNotExists(SpriteFolder, fileName, FileExt.Png, CreateFile: false);
            if (path != "") return path;

            readWrite.WriteToLog($"LoadSprite - Could not load resource. FriendlyName: {name}. Root: {readWrite.GetRoot}. " +
                                 $"Path: {SpriteFolder}. FileName: {fileName}. FileExtension: {FileExt.Png}");
            throw new FileLoadException("Could not Load resource");
        }
    }
}
