#nullable enable
using FrostyPlatformer.Models;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Spelets inställningar, den aktiva spelaren och sparplatserna.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Dependency Inversion (Facade)
    ///
    /// MOTIVERING:
    /// States och SaveGameRepository behöver värdena men inte veta att de ligger i en fil.
    /// Testerna kan därför använda FakeSettingsService, utan disk.
    ///
    /// ANVÄNDNING:
    /// Program.Initialize skapar en SettingsService. States når den genom GameServices.Settings.
    /// </remarks>
    public interface ISettingsService
    {
        /// <summary>Anger om spelljudet är på. Ändring sparas inte automatiskt — anropa Save() efteråt.</summary>
        bool AudioOn { get; set; }

        /// <summary>Anger om level editor-musiken är på. Ändring sparas inte automatiskt — anropa Save() efteråt.</summary>
        bool EditorAudioOn { get; set; }

        /// <summary>Valt fönsterläge (null = inget val gjort). Ändring sparas inte automatiskt — anropa Save() efteråt.</summary>
        ScreenMode? ScreenMode { get; set; }

        /// <summary>
        /// Den aktiva spelarens spardata (stage, spawn, flaggor m.m.). Objektet byts ut när ett spel
        /// börjar om eller laddas, så hämta det varje gång i stället för att spara undan det.
        /// </summary>
        SaveSlot ActivePlayer { get; set; }

        /// <summary>Alla tre sparslottar.</summary>
        SaveSlotMainObj SaveSlots { get; }

        /// <summary>Nollställer en sparslot (1–3) till ett tomt tillstånd.</summary>
        void ClearSaveSlot(int slot);

        /// <summary>Sparar inställningar och sparslottar till disk.</summary>
        void Save();
    }
}
