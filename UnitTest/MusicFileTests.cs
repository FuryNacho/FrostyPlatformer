#nullable enable
using System.IO;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Core;

namespace UnitTest
{
    /// <summary>Vilken fil en låt läses från: ogg i de vanliga paketen, wav i ett paket som är byggt med det.</summary>
    [TestClass]
    public class MusicFileTests
    {
        private string _folder = null!;

        [TestInitialize]
        public void CreateFolder() => _folder = Directory.CreateTempSubdirectory("frosty-musik").FullName;

        [TestCleanup]
        public void DeleteFolder() => Directory.Delete(_folder, recursive: true);

        [TestMethod]
        [DataRow("song.ogg", "song.ogg")]
        [DataRow("song.wav", "song.wav")]
        [DataRow("song.ogg song.wav", "song.ogg")]
        public void Song_UsesOggIfItExists_OtherwiseWav(string files, string expected)
        {
            foreach (string file in files.Split(' ')) File.WriteAllText(Path.Combine(_folder, file), "");

            Assert.AreEqual(Path.Combine(_folder, expected), MusicFile.Find(_folder, "song.ogg"));
        }

        [TestMethod]
        public void MissingSong_IsAnErrorThatNamesTheFile()
        {
            var error = Assert.ThrowsExactly<FileNotFoundException>(() => MusicFile.Find(_folder, "song.ogg"));

            StringAssert.Contains(error.Message, "song.ogg");
        }

        // Korta ljud heter .wav och byts aldrig mot något annat.
        [TestMethod]
        public void WavSound_KeepsItsOwnFile()
        {
            File.WriteAllText(Path.Combine(_folder, "jump.ogg"), "");

            Assert.AreEqual(Path.Combine(_folder, "jump.wav"), MusicFile.Find(_folder, "jump.wav"));
        }
    }
}
