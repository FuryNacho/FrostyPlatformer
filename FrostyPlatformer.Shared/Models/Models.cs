#nullable enable
using System;
using System.Collections.Generic;

namespace FrostyPlatformer.Models
{
    /// <summary>
    /// Representerar ett placerat objekt på kartan (mål, fiende, pickup).
    /// Serialiseras till Tiled JSON Objects-lagret via TiledMapRepository.
    /// </summary>
    public class PlacedObject
    {
        /// <summary>Objektkategori: "Goal", "Pickup" eller "Enemy".</summary>
        public string ObjectType { get; set; } = "";

        /// <summary>Specifik typ inom kategorin, t.ex. "Penguin" för Enemy.</summary>
        public string SubType    { get; set; } = "";

        /// <summary>Exakt plats i sidled, i rutor. Får vara en halv ruta, t.ex. 57.5.</summary>
        public float  X          { get; set; }

        /// <summary>Exakt plats i höjdled, i rutor.</summary>
        public float  Y          { get; set; }

        /// <summary>Rutan i sidled som objektet står i: <see cref="X"/> utan decimaler.</summary>
        public int    TileX      { get => (int)X; set => X = value; }

        /// <summary>Rutan i höjdled som objektet står i: <see cref="Y"/> utan decimaler.</summary>
        public int    TileY      { get => (int)Y; set => Y = value; }

        // Värdena nedan används bara på de inbyggda banorna. Null = står inte i banfilen.

        /// <summary>Energins nummer i sparfilen, 1–93.</summary>
        public int?   CoinId     { get; set; }

        /// <summary>Rutan längst till vänster där en Frost går.</summary>
        public int?   FromCor    { get; set; }

        /// <summary>Rutan längst till höger där en Frost går.</summary>
        public int?   ToCor      { get; set; }

        /// <summary>Var på världskartan portalen släpper av hjälten, i sidled.</summary>
        public float? TargetX    { get; set; }

        /// <summary>Var på världskartan portalen släpper av hjälten, i höjdled.</summary>
        public float? TargetY    { get; set; }
    }


    public class CreateObj
    {
        public string   fileData        { get; set; } = "";
        public string?  spritePath      { get; set; }
        public string   name            { get; set; } = "";
        public string   fileDataJsonPath { get; set; } = "";
        public LevelObj? levelObj       { get; set; }
    }

    public class LevelObj
    {
        public int[] TileIndex      { get; set; } = System.Array.Empty<int>();
        public int[] AttributeIndex { get; set; } = System.Array.Empty<int>();
        public int   Width          { get; set; }
        public int   Height         { get; set; }

        /// <summary>Hjältens startposition X i tile-koordinater. -1 = ej satt.</summary>
        public int SpawnX { get; set; } = -1;

        /// <summary>Hjältens startposition Y i tile-koordinater. -1 = ej satt.</summary>
        public int SpawnY { get; set; } = -1;

        /// <summary>True om en spawn-punkt är satt (SpawnX och SpawnY är giltiga).</summary>
        public bool HasSpawn => SpawnX >= 0 && SpawnY >= 0;

        /// <summary>Relativ sökväg till tileset-filen (.tsx) som refereras i Tiled JSON.</summary>
        public string TilesetSource { get; set; } = "tilesheetspring.tsx";

        /// <summary>Placerade objekt (mål, fiender, pickups) i kartan.</summary>
        public List<PlacedObject> Objects { get; set; } = new List<PlacedObject>();

        /// <summary>True om kartan har ett mål-/portal-objekt.</summary>
        public bool HasGoal => Objects.Exists(o => o.ObjectType == PlacedObjectNames.Goal);

        // Värdena nedan används bara på de inbyggda banorna. Egna banor bryr sig inte om dem.

        /// <summary>Sant om marken är hal.</summary>
        public bool IsIcy { get; set; }

        /// <summary>Sant om banan är en bossarena.</summary>
        public bool IsBossArena { get; set; }

        /// <summary>Banans nummer, 1–8, som portalen skriver i sparfilen. Null = banan har inget nummer.</summary>
        public int? StageNumber { get; set; }
    }


    public class SettingsObj
    {
        public SaveSlot ActivePlayer { get; set; } = new SaveSlot();

        public bool AudioOn { get; set; } = true;

        public bool EditorAudioOn { get; set; } = true;

        public SaveSlotMainObj SaveSlotsObjs { get; set; } = new SaveSlotMainObj();

        public bool Log { get; set; } = false;
        public bool Mute { get; set; } = false;

        /// <summary>
        /// Valt fönsterläge. Null = inget val gjort → spelet faller tillbaka på
        /// WindowManager.DefaultScreenMode vid uppstart.
        /// </summary>
        public ScreenMode? ScreenMode { get; set; } = null;
    }

    public class SaveSlotMainObj
    {
        public SaveSlot SlotOne { get; set; } = new SaveSlot();
        public SaveSlot SlotTwo { get; set; } = new SaveSlot();
        public SaveSlot SlotThree { get; set; } = new SaveSlot();
    }
    public class SaveSlot
    {
        public DateTime DateTime { get; set; } = DateTime.Now;
        public TimeSpan Time { get; set; }
        public bool IsUsed { get; set; } = false;
        public int HeroEnergi { get; set; } = 7;

        public int StageCompleted { get; set; } = 0;
        public int SpawnAtWorldMap { get; set; } = 1;
        public bool ShowEnd { get; set; } = false;

        public List<int> EnergiCollected { get; set; } = new List<int>();
    }

    /// <summary>Bästa genomspelning av ett user map-slot.</summary>
    public class UserMapScore
    {
        public string   SlotId   { get; set; } = "";
        public string   Handle   { get; set; } = "";
        public TimeSpan BestTime { get; set; }
        public DateTime SetAt    { get; set; }
    }

    public class HighScoreObj
    {
        public string Handle { get; set; } = "";
        public TimeSpan TimeSpan { get; set; }
        public DateTime DateTime { get; set; }


        public int Percent { get; set; }

    }

    public class HighScoreEnterName
    {
        public string letter      = "";
        public string MyProperty  { get; set; } = "";
    }

    public class OptionsObj
    {
        public string Display { get; set; } = "";
        public bool OptionIsBack { get; set; }

        public bool OptionIsSlotOne { get; set; }
        public bool OptionIsSlotTwo { get; set; }
        public bool OptionIsSlotThree { get; set; }

        public bool SlotIsUsed { get; set; }

        // Generiskt slot-ID för menyer som arbetar mot godtyckliga slots (t.ex.
        // user maps "slot1".."slotN"), istället för de tre fasta save-slot-flaggorna.
        public string SlotId { get; set; } = "";
    }


    public class KonamiObj
    {
        public void nope()
        {
            up = upUp = down = downDown = left = right = leftLeft = rightRight = AB = A = B = false;
        }

        public bool up { get; set; }
        public bool upUp { get; set; }
        public bool down { get; set; }
        public bool downDown { get; set; }
        public bool left { get; set; }
        public bool right { get; set; }
        public bool leftLeft { get; set; }
        public bool rightRight { get; set; }
        public bool AB { get; set; }

        public bool A { get; set; }

        public bool B { get; set; }

    }


    public class EnergiRainObject
    {
        public bool  MakeItRain       { get; set; }
        public int   RemainingToSpawn { get; set; }
        public float StartPosX        { get; set; }
        public float StartPosY        { get; set; }
    }


}
