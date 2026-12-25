#nullable enable
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using System;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Äger spelets inställningar, den aktiva spelaren och sparplatserna, och läser och sparar dem i settings.json.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Repository
    ///
    /// MOTIVERING:
    /// Innehållet i settings.json finns bara här. Alla som behöver det frågar samma objekt,
    /// så det kan aldrig finnas två versioner av spelarens framsteg.
    ///
    /// ANVÄNDNING:
    /// Skapas en gång i Program.Initialize, före allt annat som läser filer: står Log på i filen
    /// slås loggen på i den ReadWrite som alla delar.
    /// </remarks>
    public class SettingsService : ISettingsService
    {
        // Längre har ingen spelat. Speltiden räknas vidare från den sparade och får inte bli större än en TimeSpan rymmer.
        private static readonly TimeSpan LongestPlayTime = TimeSpan.FromDays(3650);

        private readonly ReadWrite   _readWrite;
        private readonly SettingsObj _settings;

        /// <summary>Läser settings.json. Går varken den eller reservkopian att läsa gäller standardvärdena.</summary>
        public SettingsService(ReadWrite readWrite)
        {
            _readWrite = readWrite;
            _settings  = Read() ?? new SettingsObj();
            if (!_settings.Log) return;

            _readWrite.EnableLog();
            // Loggen var av vid första läsningen. Läs igen, så att en använd reservkopia syns i loggen.
            _settings = Read() ?? _settings;
        }

        /// <inheritdoc/>
        public bool AudioOn
        {
            get => _settings.AudioOn;
            set => _settings.AudioOn = value;
        }

        /// <inheritdoc/>
        public bool EditorAudioOn
        {
            get => _settings.EditorAudioOn;
            set => _settings.EditorAudioOn = value;
        }

        /// <inheritdoc/>
        public ScreenMode? ScreenMode
        {
            get => _settings.ScreenMode;
            set => _settings.ScreenMode = value;
        }

        /// <inheritdoc/>
        public SaveSlot ActivePlayer
        {
            get => _settings.ActivePlayer;
            set => _settings.ActivePlayer = value;
        }

        /// <inheritdoc/>
        public SaveSlotMainObj SaveSlots => _settings.SaveSlotsObjs;

        /// <inheritdoc/>
        public void ClearSaveSlot(int slot)
        {
            var slots = _settings.SaveSlotsObjs;
            if (slot == 1)      slots.SlotOne   = new SaveSlot();
            else if (slot == 2) slots.SlotTwo   = new SaveSlot();
            else if (slot == 3) slots.SlotThree = new SaveSlot();
        }

        /// <inheritdoc/>
        public void Save() => _readWrite.WriteJson(DataFile.Folder, DataFile.Settings, FileExt.Json, _settings);

        private SettingsObj? Read()
        {
            var settings = _readWrite.ReadJson<SettingsObj>(DataFile.Folder, DataFile.Settings, FileExt.Json);
            if (settings != null) Repair(settings);
            return settings;
        }

        // Den äldsta versionen av spelet kunde spara null. Bara det som är null byts ut, så att spelarens framsteg blir kvar.
        private static void Repair(SettingsObj settings)
        {
            settings.ActivePlayer  = Repaired(settings.ActivePlayer);
            settings.SaveSlotsObjs ??= new SaveSlotMainObj();

            var slots = settings.SaveSlotsObjs;
            slots.SlotOne   = Repaired(slots.SlotOne);
            slots.SlotTwo   = Repaired(slots.SlotTwo);
            slots.SlotThree = Repaired(slots.SlotThree);
        }

        private static SaveSlot Repaired(SaveSlot? slot)
        {
            slot ??= new SaveSlot();
            slot.EnergiCollected ??= new();
            slot.Time = TimeSpan.FromTicks(Math.Clamp(slot.Time.Ticks, 0, LongestPlayTime.Ticks));
            return slot;
        }
    }
}
