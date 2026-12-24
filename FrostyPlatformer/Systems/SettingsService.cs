#nullable enable
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;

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
        private const string Folder = $@"\{MapPath.Resources}\{MapPath.Settings}";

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
        public void Save() => _readWrite.WriteJson(Folder, DataFile.Settings, FileExt.Json, _settings);

        private SettingsObj? Read() => _readWrite.ReadJson<SettingsObj>(Folder, DataFile.Settings, FileExt.Json);
    }
}
