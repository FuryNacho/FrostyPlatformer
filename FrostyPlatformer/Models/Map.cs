#nullable enable
using FrostyPlatformer.Commands;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Systems;
using System.Collections.Generic;

namespace FrostyPlatformer.Models
{
    public class Map : IMapData
    {
        public int Width { get; set; }
        public int Height { get; set; }
        public string Name { get; set; }
        public string? SpritePath { get; set; }

        /// <summary>
        /// Explicit årstid för parallax-bakgrunden. Sätts av användarbanor utifrån
        /// vald tileset. Null för inbyggda banor — då härleds årstiden ur kartnamnet.
        /// </summary>
        public Season? MapSeason { get; set; }

        /// <summary>
        /// Sant om banan är en boss-arena. Ersätter spridda jämförelser av
        /// banans namn så att boss-beteende styrs av en egenskap, inte ett magiskt namn.
        /// MÖNSTER: Tillståndsflagga (ersätter typ-/namn-switchande).
        /// MOTIVERING: OCP/DIP — nya boss-banor kan flaggas utan att röra konsumerande kod.
        /// ANVÄNDNING: Sätts i kartans konstruktor; läses i GameplayState m.fl.
        /// </summary>
        public bool IsBossArena { get; set; }

        /// <summary>
        /// Sant om marken är hal, så att hjälten glider längre. Sätts i banans konstruktor.
        /// Egna banor är aldrig hala, inte ens med vinterutseende.
        /// </summary>
        public bool IsIcy { get; set; }

        /// <summary>
        /// Plural for index
        /// </summary>
        private int[]? Indices { get; set; }
        private bool[]? Solids { get; set; }

        protected IAssets? Assets { get; set; }
        protected IEnemyFactory? EnemyFactory { get; set; }
        protected IItemFactory? ItemFactory { get; set; }

        public static ScriptProcessor Script { get { return Core.Aggregate.Instance.Script;} }

        public Map()
        {
            Width = 0;
            Height = 0;
            Name = "";
            SpritePath = null;
        }

        public virtual bool PopulateDynamics(List<DynamicGameObject> listDynamicObjs)
        {
            return false;
        }
        public virtual bool OnInteraction(List<DynamicGameObject> listDynamicObjs, DynamicGameObject target, Enum.NATURE nature)
        {
            return false;
        }

        public int GetIndex(int x, int y)
        {
            if (x >= 0 && x < Width && y >= 0 && y < Height)
                return Indices![y * Width + x];
            else
                return 0;
        }

        public bool GetSolid(int x, int y)
        {
            if (x >= 0 && x < Width && y >= 0 && y < Height)
            {
                return Solids![y * Width + x];
            }
            else
            {
                 return true;
            }
        }

        public void Create(CreateObj createObj)
        {
            Name = createObj.name;
            SpritePath = createObj.spritePath!;
            Height = createObj.levelObj!.Height;
            Width = createObj.levelObj.Width;
            Indices = createObj.levelObj.TileIndex;

            Solids = new bool[Width * Height];
            var length = createObj.levelObj.AttributeIndex.Length;
            for (int i = 0; i < length; i++)
            {
                if (createObj.levelObj.AttributeIndex[i].Equals(0))
                    Solids[i] = false;
                else
                    Solids[i] = true;
            }
        }
    }
}
