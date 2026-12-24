#nullable enable
using FrostyPlatformer.Models;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Läser och skriver sparslottar och aktiv spelarsession hos ISettingsService.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Repository (Adapter)
    ///
    /// MOTIVERING:
    /// SaveLoadSystem behöver bara läsa och skriva sparplatser efter nummer, inte resten av
    /// inställningarna. Här finns ingen egen kopia: allt läses och skrivs direkt i ISettingsService.
    ///
    /// ANVÄNDNING:
    /// Skapas en gång i Program.Initialize och skickas till SaveLoadSystem. Det som skrivs hamnar
    /// på disken först när ISettingsService.Save anropas.
    /// </remarks>
    public class SaveGameRepository : ISaveGameRepository
    {
        private readonly ISettingsService _settings;

        public SaveGameRepository(ISettingsService settings) => _settings = settings;

        /// <summary>Läser spardata för slot 1–3. Okänt slot-nummer returnerar slot 1.</summary>
        public SaveSlot ReadSlot(int slot)
        {
            var slots = _settings.SaveSlots;
            if (slot == 3) return slots.SlotThree;
            if (slot == 2) return slots.SlotTwo;
            return slots.SlotOne;
        }

        /// <summary>
        /// Skriver spardata till slot 1–3. Okänt slot-nummer skriver till slot 1.
        /// </summary>
        public void WriteSlot(int slot, SaveSlot data)
        {
            var slots = _settings.SaveSlots;
            if (slot == 3)       slots.SlotThree = data;
            else if (slot == 2)  slots.SlotTwo   = data;
            else                 slots.SlotOne   = data;
        }

        /// <summary>Returnerar den aktiva spelarens spardata.</summary>
        public SaveSlot ReadActivePlayer() => _settings.ActivePlayer;

        /// <summary>Byter ut den aktiva spelarens spardata.</summary>
        public void WriteActivePlayer(SaveSlot data) => _settings.ActivePlayer = data;
    }
}
