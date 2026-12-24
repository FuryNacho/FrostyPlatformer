#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;

namespace UnitTest
{
    /// <summary>
    /// Musiken som ogg jämförd med originalen i MusicOriginals, avkodad med samma kod som i spelet.
    /// Stämmer något inte: kör python Tools/convert_music.py.
    /// </summary>
    [TestClass]
    public class OggMusicTests
    {
        private const int    SilentLevel     = 32;      // av 32768. Under det är det bara brus från ogg.
        private const double LongerSilence   = 0.001;   // sekunder
        private const int    ComparedSamples = 1_000_000;   // i början och i slutet, så att en förskjuten låt syns
        private const double LowestLikeness  = 15;      // dB. En förskjuten låt hamnar nära 0.
        private const int    SomeBytes       = 4000;

        private static Dictionary<string, Task<PcmSound>> _decoded = null!;

        // Avkodningen är det som tar tid, så alla nio låtar avkodas samtidigt och bara en gång.
        [ClassInitialize]
        public static void DecodeAll(TestContext _)
            => _decoded = OggNames().ToDictionary(name => name, name => Task.Run(() => OggFile.Decode(Ogg(name), CancellationToken.None)));

        [ClassCleanup]
        public static void ForgetAll() => _decoded.Clear();

        [TestMethod]
        [DynamicData(nameof(Songs))]
        public void Song_HasSameLengthFormatAndSoundAsOriginal(string name)
        {
            var original = ReadWav(Original(name));
            var ogg      = _decoded[name].GetAwaiter().GetResult();

            Assert.AreEqual(original.Channels, ogg.Channels, "kanaler");
            Assert.AreEqual(original.SampleRate, ogg.SampleRate, "frekvens");
            Assert.AreEqual(original.Frames, ogg.Frames, "ramar");
            Assert.AreEqual((double)original.Frames / original.SampleRate, OggFile.ReadDuration(Ogg(name)).TotalSeconds, 0.0001, "längd");

            var before = MemoryMarshal.Cast<byte, short>(original.Data);
            var after  = MemoryMarshal.Cast<byte, short>(ogg.Data);
            int margin = (int)(LongerSilence * original.SampleRate) * original.Channels;
            Assert.IsTrue(SilentStart(after) <= SilentStart(before) + margin, "tystare i början");
            Assert.IsTrue(SilentEnd(after)   <= SilentEnd(before)   + margin, "tystare i slutet");
            AssertAlike(before[..ComparedSamples], after[..ComparedSamples], "början");
            AssertAlike(before[^ComparedSamples..], after[^ComparedSamples..], "slutet");
        }

        [TestMethod]
        public void NineSongs_AreOgg_AndNoneOfThemIsLeftAsWav()
        {
            string[] originals = Directory.GetFiles(OriginalFolder(), "*.wav").Select(file => Path.GetFileNameWithoutExtension(file)).ToArray();

            CollectionAssert.AreEquivalent(originals, OggNames().Select(name => Path.GetFileNameWithoutExtension(name)).ToArray());
            Assert.AreEqual(9, originals.Length);
            foreach (string name in originals)
                Assert.IsFalse(File.Exists(Path.Combine(SoundFolder(), name + ".wav")), name);
        }

        [TestMethod]
        public void Decode_StopsWhenCancelled()
            => Assert.ThrowsExactly<OperationCanceledException>(
                () => OggFile.Decode(Ogg(SoundRef.BGPerfectEnd), new CancellationToken(canceled: true)));

        [TestMethod]
        public void Decode_FileThatIsNotOgg_Throws()
            => WithFile(new byte[SomeBytes], path => Assert.Throws<Exception>(() => OggFile.Decode(path, CancellationToken.None)));

        // NVorbis ser skadan som slutet på låten. Det viktiga är att det varken kraschar eller hänger sig.
        [TestMethod]
        public void Decode_FileWithDamagedMiddle_EndsAtTheDamage()
        {
            byte[] file = File.ReadAllBytes(Ogg(SoundRef.BGSoundFinalStage));
            file.AsSpan(file.Length / 2, SomeBytes).Clear();

            WithFile(file, path =>
            {
                int frames = OggFile.Decode(path, CancellationToken.None).Frames;
                Assert.IsTrue(frames > 0 && frames < ReadWav(Original(SoundRef.BGSoundFinalStage)).Frames, $"{frames} ramar");
            });
        }

        private static void WithFile(byte[] content, Action<string> test)
        {
            string path = Path.GetTempFileName();
            try
            {
                File.WriteAllBytes(path, content);
                test(path);
            }
            finally { File.Delete(path); }   // går bara om avkodaren har stängt filen
        }

        private static IEnumerable<string> OggNames()
            => typeof(SoundRef).GetFields().Select(field => (string)field.GetValue(null)!).Where(MusicFile.IsOgg);

        private static IEnumerable<object[]> Songs() => OggNames().Select(name => new object[] { name });

        private static string Ogg(string name)      => Path.Combine(SoundFolder(), name);
        private static string Original(string name) => Path.Combine(OriginalFolder(), Path.ChangeExtension(name, ".wav"));

        private static string OriginalFolder([CallerFilePath] string thisFile = "")
            => Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "MusicOriginals");

        private static string SoundFolder([CallerFilePath] string thisFile = "")
            => Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "FrostyPlatformer", MapPath.Resources, MapPath.Assets, "Sound");

        private static int SilentStart(ReadOnlySpan<short> sound)
        {
            int count = 0;
            while (count < sound.Length && Math.Abs((int)sound[count]) <= SilentLevel) count++;
            return count;
        }

        private static int SilentEnd(ReadOnlySpan<short> sound)
        {
            int count = 0;
            while (count < sound.Length && Math.Abs((int)sound[^(count + 1)]) <= SilentLevel) count++;
            return count;
        }

        // Ljudets styrka delat med skillnadens styrka, i dB.
        private static void AssertAlike(ReadOnlySpan<short> before, ReadOnlySpan<short> after, string part)
        {
            long sound = 0, difference = 0;
            for (int i = 0; i < before.Length; i++)
            {
                int change = before[i] - after[i];
                sound      += before[i] * before[i];
                difference += (long)change * change;
            }
            double likeness = 10 * Math.Log10((double)sound / Math.Max(1, difference));
            Assert.IsTrue(likeness >= LowestLikeness, $"{part}: bara {likeness:0.0} dB likt originalet");
        }

        // Räknar inte med filens egen blockstorlek, för i uno.wav är den fel. Alla original har 16 bitar.
        private static PcmSound ReadWav(string path)
        {
            byte[] file = File.ReadAllBytes(path);
            int channels = 0, rate = 0;
            for (int start = 12; start + 8 <= file.Length;)
            {
                string name = Encoding.ASCII.GetString(file, start, 4);
                int length  = BitConverter.ToInt32(file, start + 4);
                if (name == "data") return new PcmSound(file.AsSpan(start + 8, length).ToArray(), channels, rate);
                if (name == "fmt ")
                {
                    channels = BitConverter.ToInt16(file, start + 10);
                    rate     = BitConverter.ToInt32(file, start + 12);
                }
                start += 8 + length + length % 2;
            }
            throw new InvalidDataException($"Inget ljud i {path}");
        }
    }
}
