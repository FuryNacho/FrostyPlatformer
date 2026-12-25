#nullable enable
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;

namespace FrostyPlatformer.States
{
    /// <summary>Banan som är öppen i editorn, vilken plats den hör till och om den är sparad.</summary>
    internal sealed class EditorMap
    {
        /// <summary>Sorten för världskartans stoppunkter. Finns bara när DevConfig.WorldMapEditor är på.</summary>
        public const string StopPoint = "StopPoint";

        public string             Id      { get; }
        public LevelObj           Level   { get; }
        public LevelObjMapAdapter Tiles   { get; }
        public bool               IsDirty { get; private set; }

        /// <summary>En sparad bana.</summary>
        public EditorMap(string id, LevelObj level)
        {
            Id    = id;
            Level = level;
            Tiles = new LevelObjMapAdapter(level);
        }

        /// <summary>En ny, tom bana. Räknas som osparad tills den sparas första gången.</summary>
        public static EditorMap CreateNew(string id, int width, int height, string tileset)
            => new(id, new LevelObj
            {
                Width          = width,
                Height         = height,
                TileIndex      = new int[width * height],
                AttributeIndex = new int[width * height],
                TilesetSource  = tileset,
                SpawnX         = 1,
                SpawnY         = 1
            }) { IsDirty = true };

        /// <summary>Världskartan har ingen start i filen. Sparfilen avgör var hjälten står.</summary>
        public bool NeedsSpawn => Id != MapName.WorldMap;

        /// <summary>Banans mål, eller null.</summary>
        public PlacedObject? Goal => Level.Objects.Find(o => o.ObjectType == PlacedObjectNames.Goal);

        public void MarkChanged() => IsDirty = true;
        public void MarkSaved()   => IsDirty = false;

        public bool Contains(int x, int y) => x >= 0 && x < Level.Width && y >= 0 && y < Level.Height;

        public int  Count(string type)                  => Level.Objects.FindAll(o => o.ObjectType == type).Count;
        public bool HasObject(string type, int x, int y) => Level.Objects.Exists(o => o.ObjectType == type && o.TileX == x && o.TileY == y);

        /// <summary>Banan har så många föremål att den inte går att läsa igen om det blir ett till.</summary>
        public bool IsFull => Level.Objects.Count >= GameConstants.MaxMapObjects;

        public void AddObject(string type, string subType, int x, int y)
            => Level.Objects.Add(new PlacedObject { ObjectType = type, SubType = subType, TileX = x, TileY = y });

        public void RemoveObjects(string type)              => Level.Objects.RemoveAll(o => o.ObjectType == type);
        public void RemoveObject(string type, int x, int y) => Level.Objects.RemoveAll(o => o.ObjectType == type && o.TileX == x && o.TileY == y);
    }
}
