#nullable enable
using System;
using System.IO;
using System.Text;
using FrostyPlatformer.Core;
using FrostyPlatformer.Systems;

namespace UnitTest.Fakes
{
    /// <summary>
    /// En egen tillfällig spelmapp för settings.json och highscore.json, så att de riktiga klasserna kan testas
    /// mot disk utan att röra spelarens filer. Mappen tas bort efteråt.
    /// </summary>
    internal sealed class TemporarySettingsFolder : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "FrostySettings_" + Guid.NewGuid().ToString("N"));

        public string File       { get; }
        public string BackupFile => File + ".bak";
        public string HighScoreFile => Path.Combine(Path.GetDirectoryName(File)!, "highscore.json");
        public string LogFile    => Path.Combine(_root, "Log", "log.txt");

        public TemporarySettingsFolder()
        {
            File = Path.Combine(_root, "Resources", "Settings", "settings.json");
            Directory.CreateDirectory(Path.GetDirectoryName(File)!);
        }

        /// <summary>Loggen är av, precis som när spelet startar.</summary>
        public ReadWrite CreateReadWrite() => new(_root);

        /// <summary>Läser filen på nytt, som när spelet startas om.</summary>
        public SettingsService StartGame() => new(CreateReadWrite());

        /// <summary>Skriver text med systemets radbrytningar och utan BOM, som spelet gör.</summary>
        public static byte[] ToBytes(string text) => new UTF8Encoding(false).GetBytes(text.ReplaceLineEndings());

        public void Dispose() => Directory.Delete(_root, recursive: true);
    }
}
