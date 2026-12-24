#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using FrostyPlatformer.Commands;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models.Items;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.Models
{
    /// <summary>
    /// En av spelets inbyggda banor. Allt som skiljer banorna åt står i banfilen:
    /// objekten, hal mark, bossarena och bannummer.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Template Method (specialisering av Map)
    ///
    /// MOTIVERING:
    /// En klass räcker till alla inbyggda banor, och en bana ändras i sin fil i stället för i kod.
    /// Reglerna är strängare än för egna banor (UserMap): saknas något i filen kastas ett fel som
    /// säger vad och var, för annars skulle spelaren tyst få en bana som är fel.
    ///
    /// ANVÄNDNING:
    /// Skapas i Aggregate.LoadMaps med banans namn. Objekten läggs ut i samma ordning som i filen.
    /// Ändra inte ordningen: den avgör vilket objekt som får vilket slumptal.
    /// </remarks>
    public class LevelMap : Map
    {
        private readonly LevelObj _level;
        private readonly Func<SaveSlot> _activePlayer;

        /// <summary>Läser banfilen med det namnet och bygger banan.</summary>
        /// <param name="mapName">Banans namn ur <see cref="MapName"/>. Samma som filens namn.</param>
        /// <param name="activePlayer">
        /// Hämtar den aktiva spelarens framsteg. Frågas varje gång: objektet byts ut när ett spel börjar eller laddas.
        /// </param>
        /// <exception cref="InvalidDataException">Banfilen saknas eller är trasig.</exception>
        public LevelMap(string mapName, IAssets assets, IEnemyFactory enemyFactory, IItemFactory itemFactory,
                        Func<SaveSlot> activePlayer)
        {
            _activePlayer = activePlayer;
            Assets       = assets;
            EnemyFactory = enemyFactory;
            ItemFactory  = itemFactory;
            _level       = assets.GetMapData(mapName)
                           ?? throw new InvalidDataException($"Banan {mapName}: filen saknas eller är trasig.");
            IsIcy        = _level.IsIcy;
            IsBossArena  = _level.IsBossArena;

            Create(new CreateObj
            {
                levelObj   = _level,
                spritePath = assets.GetSpritePath(SpriteRef.TileSheetForTileset(_level.TilesetSource)),
                name       = mapName,
            });
        }

        /// <summary>Lägger ut banans objekt, nya varje gång.</summary>
        /// <exception cref="InvalidDataException">Ett objekt är okänt eller saknar något det behöver.</exception>
        public override bool PopulateDynamics(List<DynamicGameObject> list)
        {
            foreach (var obj in _level.Objects) list.Add(CreateObject(obj));
            return true;
        }

        /// <summary>Portalen sparar att banan är klarad och för hjälten till världskartan.</summary>
        public override bool OnInteraction(List<DynamicGameObject> list, DynamicGameObject target, Enum.NATURE nature)
        {
            if (target is not Teleport portal) return false;

            SaveProgress(RequireStageNumber());
            Script.AddCommand(new CommandChangeMap(portal.MapName, portal.MapPosX, portal.MapPosY));
            return false;
        }

        private void SaveProgress(int stage)
        {
            var player = _activePlayer();
            if (player.StageCompleted < stage)
            {
                player.StageCompleted = stage;
                // Ber GameplayState att en gång till ta bort energi som redan är plockad.
                if (stage == GameConstants.LastStageBeforeBoss) Aggregate.Instance.HasSwitchedState = true;
            }
            player.SpawnAtWorldMap = stage;
        }

        // ── Från banfilens objekt till spelets ───────────────────────────────────

        private DynamicGameObject CreateObject(PlacedObject obj) => (obj.ObjectType, obj.SubType) switch
        {
            (PlacedObjectNames.Goal, _)                                => CreatePortal(obj),
            (PlacedObjectNames.Pickup, PlacedObjectNames.Energy)       => CreateEnergy(obj),
            (PlacedObjectNames.Enemy, PlacedObjectNames.MirrorScarlet) => new DynamicCreatureMirrorScarlet { px = obj.X, py = obj.Y, Arena = this },
            (PlacedObjectNames.Enemy, _)                               => CreateEnemy(obj),
            _                                                          => throw Unknown(obj),
        };

        private Teleport CreatePortal(PlacedObject obj)
        {
            RequireStageNumber();
            return new Teleport(obj.X, obj.Y, MapName.WorldMap,
                Require(obj, obj.TargetX, TiledProperties.TargetX),
                Require(obj, obj.TargetY, TiledProperties.TargetY));
        }

        private DynamicItem CreateEnergy(PlacedObject obj)
            => ItemFactory!.Create(ItemType.Energi, obj.X, obj.Y, Assets!, id: Require(obj, obj.CoinId, TiledProperties.CoinId));

        private Creature CreateEnemy(PlacedObject obj)
        {
            EnemyType type = PlacedObjectNames.ToEnemyType(obj.SubType) ?? throw Unknown(obj);
            var enemy  = EnemyFactory!.Create(type, Assets!);
            enemy.px   = obj.X;
            enemy.py   = obj.Y;
            enemy.Name = EnemyName(type);
            if (type == EnemyType.Frost)
            {
                enemy.FromCor = Require(obj, obj.FromCor, TiledProperties.FromCor);
                enemy.ToCor   = Require(obj, obj.ToCor,   TiledProperties.ToCor);
            }
            return enemy;
        }

        private static string EnemyName(EnemyType type)
            => type == EnemyType.Penguin ? "BadPeng" : type.ToString().ToLowerInvariant();

        // ── När något saknas i filen ─────────────────────────────────────────────

        private int RequireStageNumber()
            => _level.StageNumber ?? throw new InvalidDataException($"Banan {Name} har en portal men saknar {TiledProperties.StageNumber}.");

        private T Require<T>(PlacedObject obj, T? value, string property) where T : struct
            => value ?? throw new InvalidDataException($"Banan {Name}: {Describe(obj)} saknar {property}.");

        private InvalidDataException Unknown(PlacedObject obj)
            => new($"Banan {Name}: {Describe(obj)} är en okänd sort.");

        private static string Describe(PlacedObject obj) => $"{obj.ObjectType} {obj.SubType} på ruta {obj.TileX},{obj.TileY}";
    }
}
