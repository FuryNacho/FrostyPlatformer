#nullable enable
using System;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.States
{
    /// <summary>Vad ett klick på banan gör.</summary>
    internal enum EditorMode { Tiles, Collision, Spawn, Goal, Pickup, Enemy, StopPoint }

    /// <summary>
    /// Verktyget som är valt (läge, sort, tile, undo) och vad det gör med rutan under markören.
    /// En ny fiendesort läggs till i EnemyTypes, och behöver sedan finnas i PlacedObjectNames för att gå att spela.
    /// </summary>
    internal sealed class EditorTools
    {
        private static readonly string[] None        = Array.Empty<string>();
        private static readonly string[] PickupTypes = { PlacedObjectNames.Energy };
        private static readonly string[] EnemyTypes  = { PlacedObjectNames.Penguin, PlacedObjectNames.Walrus, PlacedObjectNames.Frost };

        // Tom sträng = korsning, alltså en stoppunkt utan bana.
        private static readonly string[] StopPointTypes =
        {
            "",
            MapName.MapOne, MapName.MapTwo,   MapName.MapThree,
            MapName.MapFour, MapName.MapFive,  MapName.MapSix,
            MapName.MapSeven, MapName.MapEight, MapName.MapNine, MapName.MapTen
        };

        private readonly EditorMessage _message;
        private int _subType;   // plats i SubTypes, börjar om på 0 i varje nytt läge

        /// <param name="message">Där det syns om något inte får plats på banan.</param>
        public EditorTools(EditorMessage message) => _message = message;

        public EditorMode Mode         { get; private set; } = EditorMode.Tiles;
        public int        SelectedTile { get; set; }

        /// <summary>Vänster knapp tar bort i stället för att lägga till.</summary>
        public bool Undo { get; private set; }

        /// <summary>Sant om läget har flera sorter att välja mellan.</summary>
        public bool HasSubTypes => SubTypes.Length > 1;

        /// <summary>Den valda sortens namn på skärmen. Fråga bara i lägen som har sorter.</summary>
        public string SubTypeLabel => SubType.Length > 0 ? SubType : "junction";

        private string SubType => SubTypes[_subType];

        private string[] SubTypes => Mode switch
        {
            EditorMode.Pickup    => PickupTypes,
            EditorMode.Enemy     => EnemyTypes,
            EditorMode.StopPoint => StopPointTypes,
            _                    => None
        };

        // ── Välja ────────────────────────────────────────────────────────────────

        /// <summary>Byter läge. Är det redan valt behålls sorten.</summary>
        public void Select(EditorMode mode)
        {
            if (Mode == mode) return;
            Mode     = mode;
            _subType = 0;
        }

        /// <summary>Går till nästa (+1) eller förra (-1) sorten, runt i ändarna.</summary>
        public void CycleSubType(int step)
            => _subType = (_subType + step + SubTypes.Length) % SubTypes.Length;

        public void HandleKeys(IInputProvider input)
        {
            if (input.IsEditorToggleCollision) Toggle(EditorMode.Collision);
            if (input.IsEditorToggleSpawn)     Toggle(EditorMode.Spawn);
            if (input.IsEditorToggleGoal)      Toggle(EditorMode.Goal);
            if (input.IsEditorTogglePickup)    Toggle(EditorMode.Pickup);
            if (input.IsEditorToggleEnemy)     NextEnemy();
            if (input.IsEditorToggleStopPoint && DevConfig.WorldMapEditor) Toggle(EditorMode.StopPoint);

            // Fienderna väljs med sin egen tangent, inte med pilarna.
            if (Mode is EditorMode.Pickup or EditorMode.StopPoint)
            {
                if (input.IsLeftPressed)  CycleSubType(-1);
                if (input.IsRightPressed) CycleSubType(+1);
            }

            if (input.IsEditorUndoPressed) Undo = !Undo;
        }

        private void Toggle(EditorMode mode) => Select(Mode == mode ? EditorMode.Tiles : mode);

        // Fiendetangenten går genom sorterna och efter den sista tillbaka till att rita.
        private void NextEnemy()
        {
            if      (Mode != EditorMode.Enemy)           Select(EditorMode.Enemy);
            else if (_subType == EnemyTypes.Length - 1)  Select(EditorMode.Tiles);
            else                                         _subType++;
        }

        // ── Använda ──────────────────────────────────────────────────────────────

        /// <summary>Använder verktyget på en ruta, om någon knapp är nere. Rutan får ligga utanför banan.</summary>
        public void Use(EditorMap map, EditorCursor cursor, int x, int y)
        {
            // Rutor målas så länge knappen hålls. Föremål kräver ett nytt tryck för varje.
            bool painting  = Mode is EditorMode.Tiles or EditorMode.Collision;
            bool primary   = painting ? cursor.PrimaryDown   : cursor.PrimaryPressed;
            bool secondary = painting ? cursor.SecondaryDown : cursor.SecondaryPressed;

            bool place = primary && !Undo;
            bool clear = secondary || (primary && Undo);
            if (!place && !clear) return;

            bool changed = Mode switch
            {
                EditorMode.Tiles     => PaintTile(map, x, y, place),
                EditorMode.Collision => PaintCollision(map, x, y, place),
                EditorMode.Spawn     => EditSpawn(map, x, y, clear),
                EditorMode.Goal      => EditGoal(map, x, y, clear),
                EditorMode.Pickup    => EditSingle(map, PlacedObjectNames.Pickup, x, y, clear),
                EditorMode.Enemy     => EditSingle(map, PlacedObjectNames.Enemy, x, y, clear),
                _                    => EditStopPoint(map, x, y, place)
            };
            if (changed) map.MarkChanged();
        }

        // Metoderna nedan svarar om banan ska räknas som ändrad. Är båda knapparna nere samtidigt vinner
        // place när man målar och sätter stoppunkter, och clear för allt annat.

        // Utanför banan händer inget, men banan räknas ändå som ändrad.
        private bool PaintTile(EditorMap map, int x, int y, bool place)
        {
            map.Tiles.SetTile(x, y, place ? SelectedTile : 0);
            return true;
        }

        private static bool PaintCollision(EditorMap map, int x, int y, bool place)
        {
            map.Tiles.SetSolid(x, y, place);
            return true;
        }

        // Starten tas bort var man än klickar. Fanns det ingen räknas banan inte som ändrad.
        private static bool EditSpawn(EditorMap map, int x, int y, bool clear)
        {
            if (clear)
            {
                bool hadSpawn = map.Level.HasSpawn;
                map.Level.SpawnX = map.Level.SpawnY = -1;
                return hadSpawn;
            }
            if (!map.Contains(x, y)) return false;

            map.Level.SpawnX = x;
            map.Level.SpawnY = y;
            return true;
        }

        // Banan har högst ett mål. Det tas bort var man än klickar, och flyttar när det läggs ut igen.
        private bool EditGoal(EditorMap map, int x, int y, bool clear)
        {
            if (!clear && !map.Contains(x, y)) return false;

            map.RemoveObjects(PlacedObjectNames.Goal);
            return clear || TryAdd(map, PlacedObjectNames.Goal, PlacedObjectNames.Goal, x, y);
        }

        // Energi och fiender: högst en av varje på en ruta. Den som redan ligger där behålls.
        private bool EditSingle(EditorMap map, string type, int x, int y, bool clear)
        {
            if (!map.Contains(x, y)) return false;

            if (!clear) return !map.HasObject(type, x, y) && TryAdd(map, type, SubType, x, y);

            map.RemoveObject(type, x, y);
            return true;
        }

        // Stoppunkter: den nya ersätter den som ligger på rutan.
        private bool EditStopPoint(EditorMap map, int x, int y, bool place)
        {
            if (!map.Contains(x, y)) return false;

            map.RemoveObject(EditorMap.StopPoint, x, y);
            return !place || TryAdd(map, EditorMap.StopPoint, SubType, x, y);
        }

        private bool TryAdd(EditorMap map, string type, string subType, int x, int y)
        {
            if (map.IsFull)
            {
                _message.Show("Map is full - remove something first");
                return false;
            }
            map.AddObject(type, subType, x, y);
            return true;
        }
    }
}
