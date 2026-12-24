#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Global.GlobalNamespace;

namespace UnitTest
{
    /// <summary>
    /// Ljudfilerna som spelet använder. Läses ur projektets mapp och inte ur bin,
    /// för där ligger borttagna filer kvar tills någon städar.
    /// </summary>
    [TestClass]
    public class SoundFileTests
    {
        private const double LongestSilentEnd = 0.05;   // sekunder
        private const int ByteRateOffset = 8;           // var bytes per sekund står i delen "fmt "

        // Musiken får sluta tyst: den spelas inte om i snabb följd, och i editorns två låtar
        // är tystnaden pausen före nästa låt.
        private static readonly string[] Music =
        {
            SoundRef.BGSoundWorld, SoundRef.BGSoundGame, SoundRef.BGSoundFinalStage,
            SoundRef.BGSoundAcceptance, SoundRef.BGSoundAcceptanceIntro,
            SoundRef.BGSoundEnd, SoundRef.BGNearPerfectEnd, SoundRef.BGPerfectEnd,
            SoundRef.EditorMusicMain, SoundRef.EditorMusicMiddle,
        };

        // Ett ljud som redan spelas startar inte om. Slutar filen med tystnad blir därför nästa likadana ljud tyst.
        // Hjälper: python Tools/trim_silence.py <filen>
        [TestMethod]
        [DynamicData(nameof(ShortSounds))]
        public void ShortSound_DoesNotEndWithSilence(string name)
        {
            double silence = SilentEndSeconds(Path.Combine(SoundFolder(), name));

            Assert.IsTrue(silence <= LongestSilentEnd, $"{name} slutar med {silence:0.000} s tystnad.");
        }

        // Stora och små bokstäver ska stämma, för Linux skiljer på dem.
        [TestMethod]
        [DynamicData(nameof(AllSounds))]
        public void EveryName_IsAFileWithExactlyThatName(string name)
            => CollectionAssert.Contains(FileNames(), name);

        [TestMethod]
        public void LandingSound_IsTheNewThud()
        {
            CollectionAssert.Contains(Names().ToArray(), "land_thud.wav");
            CollectionAssert.Contains(FileNames(), "land_thud.wav");
            CollectionAssert.DoesNotContain(FileNames(), "PAA landa.wav");
        }

        private static IEnumerable<string> Names()
            => typeof(SoundRef).GetFields(BindingFlags.Public | BindingFlags.Static)
                .Select(field => (string)field.GetValue(null)!);

        private static IEnumerable<object[]> AllSounds() => Names().Select(name => new object[] { name });

        private static IEnumerable<object[]> ShortSounds() => Names().Except(Music).Select(name => new object[] { name });

        private static string[] FileNames()
            => Directory.GetFiles(SoundFolder()).Select(file => Path.GetFileName(file)).ToArray();

        private static string SoundFolder([CallerFilePath] string thisFile = "")
            => Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "FrostyPlatformer",
                MapPath.Resources, MapPath.Assets, "Sound");

        // Räknar bakifrån hur länge alla kanaler är exakt 0.
        private static double SilentEndSeconds(string path)
        {
            byte[] file = File.ReadAllBytes(path);
            int bytesPerSecond = BitConverter.ToInt32(Chunk(file, "fmt ").Slice(ByteRateOffset));
            ReadOnlySpan<byte> data = Chunk(file, "data");
            int silentBytes = data.Length - data.TrimEnd((byte)0).Length;
            return (double)silentBytes / bytesPerSecond;
        }

        // En wav-fil består av delar: fyra bokstäver, längden och sedan innehållet.
        private static ReadOnlySpan<byte> Chunk(byte[] file, string name)
        {
            for (int start = 12; start + 8 <= file.Length;)
            {
                int length = BitConverter.ToInt32(file, start + 4);
                if (Encoding.ASCII.GetString(file, start, 4) == name) return file.AsSpan(start + 8, length);
                start += 8 + length + length % 2;
            }
            throw new InvalidDataException($"Delen \"{name}\" saknas.");
        }
    }
}
