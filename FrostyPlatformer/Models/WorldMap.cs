#nullable enable
using System.Collections.Generic;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.Models
{
    /// <summary>
    /// Världskartan, där hjälten går mellan banorna.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Template Method (specialisering av Map)
    ///
    /// MOTIVERING:
    /// Världskartan är ingen LevelMap, av två skäl. Den ritas alltid med tilesheetwm fast
    /// banfilen säger tilesheetspring, och dess objekt är stoppunkter för navigeringen
    /// (IWorldMapSystem) som inte ska bli spelobjekt.
    ///
    /// ANVÄNDNING:
    /// Skapas i Aggregate.LoadMaps.
    /// </remarks>
    public class WorldMap : Map
    {
        public WorldMap(IAssets assets, IEnemyFactory enemyFactory, IItemFactory itemFactory)
        {
            Assets       = assets;
            EnemyFactory = enemyFactory;
            ItemFactory  = itemFactory;

            Create(new CreateObj
            {
                levelObj   = assets.GetMapData(MapName.WorldMap),
                spritePath = assets.GetSpritePath(SpriteRef.TileSheetWorldMap),
                name       = MapName.WorldMap,
            });
        }

        /// <summary>Lägger inte ut något: på världskartan finns bara hjälten.</summary>
        public override bool PopulateDynamics(List<DynamicGameObject> list) => true;
    }
}
