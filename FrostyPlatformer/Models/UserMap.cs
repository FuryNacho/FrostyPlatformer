#nullable enable
using System;
using System.Collections.Generic;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models.Items;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.Models
{
    /// <summary>
    /// En spelbar karta byggd från en LevelObj — används vid preview (F5) och
    /// My Maps-spelning. Spawnar portal, pickups och fiender ur LevelObj.Objects.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Template Method (specialisering av Map)
    ///
    /// MOTIVERING:
    /// Egna banor och inbyggda banor (LevelMap) läser sina objekt ur samma sorts fil,
    /// men reglerna skiljer. En egen bana får aldrig hindra spelaren: okända objekt hoppas
    /// över, energin numreras här, portalen leder alltid till samma ruta, objekten står på
    /// hela rutor, och banan är aldrig hal och aldrig en bossarena, vad filen än säger.
    ///
    /// EnemyFactory och ItemFactory skapas internt eftersom de inte har något eget tillstånd.
    ///
    /// ANVÄNDNING:
    /// Skapas av EditorState.HandlePreviewPlay() vid F5-tryck och av UserMapsState.StartMap().
    /// Slumpen och kommandokön ska vara spelets egna, ur GameServices.
    /// context.CurrentLevel sätts till den skapade instansen innan
    /// övergång till GameplayState.
    /// </remarks>
    public class UserMap : Map
    {
        private readonly LevelObj _level;
        private readonly Random _random;
        private readonly IScriptSystem _script;

        /// <summary>
        /// Skapar en spelbar Map från en editorladdad LevelObj.
        /// </summary>
        /// <param name="level">Kartdata — tiles, kollision och placerade objekt.</param>
        /// <param name="mapName">Kartans namn (t.ex. "slot1"). Måste skilja sig från "worldmap".</param>
        /// <param name="assets">Speltillgångar — sprites och items.</param>
        /// <param name="random">Slumpen för portalens flimmer och energin. Delas med snön.</param>
        /// <param name="script">Kön där portalen lägger kartbytet.</param>
        public UserMap(LevelObj level, string mapName, IAssets assets, Random random, IScriptSystem script)
        {
            _random      = random;
            _script      = script;
            Assets       = assets;
            EnemyFactory = new EnemyFactory();
            ItemFactory  = new ItemFactory(random);
            _level       = level;

            string? spritePath = assets.GetSpritePath(SpriteRef.TileSheetForTileset(level.TilesetSource));
            MapSeason = SeasonHelper.FromTilesetSource(level.TilesetSource);

            Create(new CreateObj
            {
                levelObj   = level,
                spritePath = spritePath,
                name       = mapName,
            });
        }

        /// <summary>
        /// Spawnar portal, pickups och fiender ur LevelObj.Objects.
        /// Fiende-ID:n startar på 1000 för att inte krocka med inbyggda kartors ID:n.
        /// </summary>
        public override bool PopulateDynamics(List<DynamicGameObject> list)
        {
            int nextId = 1000;

            foreach (var obj in _level.Objects)
            {
                switch (obj.ObjectType)
                {
                    case PlacedObjectNames.Goal:
                        list.Add(new Teleport(obj.TileX, obj.TileY, MapName.WorldMap, 2f, 3f, _random));
                        break;

                    case PlacedObjectNames.Pickup when obj.SubType == PlacedObjectNames.Energy:
                        list.Add(ItemFactory!.Create(ItemType.Energi, obj.TileX, obj.TileY, Assets!, id: nextId++));
                        break;

                    case PlacedObjectNames.Enemy:
                        EnemyType? type = PlacedObjectNames.ToEnemyType(obj.SubType);
                        if (type.HasValue)
                        {
                            var enemy = EnemyFactory!.Create(type.Value, Assets!);
                            enemy.px   = obj.TileX;
                            enemy.py   = obj.TileY;
                            enemy.Name = obj.SubType.ToLower();
                            list.Add(enemy);
                        }
                        break;
                }
            }
            return true;
        }

        /// <summary>
        /// Triggar teleport-kommando när spelaren rör portalen.
        /// I preview-läge fångas den resulterande worldmap-transitionn av GameplayState.
        /// </summary>
        public override bool OnInteraction(List<DynamicGameObject> list, DynamicGameObject target, Enum.NATURE nature)
        {
            if (target is Teleport portal)
                _script.QueueMapChange(portal.MapName, portal.MapPosX, portal.MapPosY);
            return false;
        }
    }
}
