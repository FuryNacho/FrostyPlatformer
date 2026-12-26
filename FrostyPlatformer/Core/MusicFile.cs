#nullable enable
using System;
using System.IO;

namespace FrostyPlatformer.Core
{
    /// <summary>
    /// Väljer vilken fil en låt ska läsas från: ogg om den finns, annars wav med samma namn.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Ren filregel utan motor.
    ///
    /// MOTIVERING:
    /// Paketen har musiken som ogg, men det går att bygga ett paket med originalen i wav för en svag dator.
    /// Det bestäms när paketet byggs (MusicFormat i FrostyPlatformer.csproj). Spelet tittar bara på
    /// vilken fil som finns och behöver inte veta vilken dator det kör på.
    ///
    /// ANVÄNDNING:
    /// Program.RegisterSounds frågar här om varje ljud. Namnet i SoundRef är detsamma i båda fallen.
    /// Ett ljud som inte heter .ogg får alltid sin egen fil.
    /// </remarks>
    internal static class MusicFile
    {
        private const string Ogg = ".ogg";
        private const string Wav = ".wav";

        /// <summary>Sökvägen till ljudets fil. Finns varken ogg eller wav kastas FileNotFoundException.</summary>
        public static string Find(string folder, string soundRef)
        {
            string file = Path.Combine(folder, soundRef);
            if (!IsOgg(file) || File.Exists(file)) return file;

            string wav = Path.ChangeExtension(file, Wav);
            if (File.Exists(wav)) return wav;
            throw new FileNotFoundException($"Låten saknas, både som ogg och wav: {file}", file);
        }

        public static bool IsOgg(string path) => path.EndsWith(Ogg, StringComparison.OrdinalIgnoreCase);
    }
}
