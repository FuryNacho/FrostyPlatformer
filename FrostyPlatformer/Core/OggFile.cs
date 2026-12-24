#nullable enable
using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using NVorbis;

namespace FrostyPlatformer.Core
{
    /// <summary>Ett avkodat ljud: 16 bitar per prov, kanalerna om vartannat.</summary>
    internal sealed record PcmSound(byte[] Data, int Channels, int SampleRate)
    {
        /// <summary>Antal ramar. En ram är ett prov från varje kanal.</summary>
        public int Frames => Data.Length / (Channels * sizeof(short));
    }

    /// <summary>
    /// Läser en ogg-fil: hur lång den är, eller hela ljudet avkodat.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Adapter runt NVorbis.
    ///
    /// MOTIVERING:
    /// NVorbis kan lämna några ramar för mycket i slutet (448 i bossong.ogg). Det skulle bli en glipa
    /// varje gång låten börjar om. Därför har svaret alltid exakt den längd som står i filen.
    /// Klassen rör varken MonoGame eller ljudkortet, så testerna kan jämföra med originalen.
    ///
    /// ANVÄNDNING:
    /// MonoGameAudioSystem avkodar på en egen tråd, för en låt tar några tiondels sekunder.
    /// En fil som inte går att läsa ger ett undantag, som anroparen tar hand om. Är bara en bit i mitten
    /// skadad kan låten i stället sluta där.
    /// </remarks>
    internal static class OggFile
    {
        private const int   ChunkFrames = 4096;     // så ofta kan avkodningen avbrytas
        private const float FullScale   = 32768f;   // samma skala som när originalet gjordes om till ogg

        public static TimeSpan ReadDuration(string path)
        {
            using var file   = File.OpenRead(path);
            using var reader = new VorbisReader(file, closeOnDispose: false);
            return reader.TotalTime;
        }

        /// <summary>Avkodar hela filen. Avbryts den kastas OperationCanceledException.</summary>
        public static PcmSound Decode(string path, CancellationToken cancel)
        {
            using var file   = File.OpenRead(path);
            using var reader = new VorbisReader(file, closeOnDispose: false);

            var data   = new byte[checked((int)(reader.TotalSamples * reader.Channels * sizeof(short)))];
            var target = MemoryMarshal.Cast<byte, short>(data.AsSpan());
            var chunk  = new float[ChunkFrames * reader.Channels];

            while (target.Length > 0)
            {
                cancel.ThrowIfCancellationRequested();
                int read = reader.ReadSamples(chunk, 0, Math.Min(chunk.Length, target.Length));
                if (read == 0) throw new InvalidDataException($"Ljudet tar slut för tidigt: {path}");

                for (int i = 0; i < read; i++) target[i] = ToInt16(chunk[i]);
                target = target[read..];
            }
            return new PcmSound(data, reader.Channels, reader.SampleRate);
        }

        private static short ToInt16(float sample)
            => (short)Math.Clamp(MathF.Round(sample * FullScale), short.MinValue, short.MaxValue);
    }
}
