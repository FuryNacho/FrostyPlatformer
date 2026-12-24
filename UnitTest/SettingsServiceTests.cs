#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FrostyPlatformer.Core;
using FrostyPlatformer.Models;
using FrostyPlatformer.Systems;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// Den riktiga SettingsService mot en egen tillfällig mapp: vad den läser, exakt vilken text den sparar,
    /// vad som händer när filen är trasig, och när loggen slås på.
    /// </summary>
    [TestClass]
    public class SettingsServiceTests
    {
        // Exakt så här ser filen ut på disken. Ändras texten kan spelarens gamla filer sluta fungera.
        private const string SavedText = """
            {
              "ActivePlayer": {
                "DateTime": "2020-01-01T00:00:00",
                "Time": "00:00:00",
                "IsUsed": false,
                "HeroEnergi": 7,
                "StageCompleted": 0,
                "SpawnAtWorldMap": 1,
                "ShowEnd": true,
                "EnergiCollected": []
              },
              "AudioOn": false,
              "EditorAudioOn": true,
              "SaveSlotsObjs": {
                "SlotOne": {
                  "DateTime": "2020-01-02T03:04:05",
                  "Time": "00:12:34",
                  "IsUsed": true,
                  "HeroEnergi": 5,
                  "StageCompleted": 8,
                  "SpawnAtWorldMap": 6,
                  "ShowEnd": false,
                  "EnergiCollected": [
                    1,
                    93
                  ]
                },
                "SlotTwo": {
                  "DateTime": "2020-01-01T00:00:00",
                  "Time": "00:00:00",
                  "IsUsed": false,
                  "HeroEnergi": 7,
                  "StageCompleted": 0,
                  "SpawnAtWorldMap": 1,
                  "ShowEnd": false,
                  "EnergiCollected": []
                },
                "SlotThree": {
                  "DateTime": "2020-01-01T00:00:00",
                  "Time": "00:00:00",
                  "IsUsed": false,
                  "HeroEnergi": 7,
                  "StageCompleted": 0,
                  "SpawnAtWorldMap": 1,
                  "ShowEnd": false,
                  "EnergiCollected": []
                }
              },
              "Log": false,
              "Mute": false,
              "ScreenMode": 0
            }
            """;

        private const string OldTextWithoutNewerFields = """
            { "ActivePlayer": { "StageCompleted": 4 }, "AudioOn": false, "SaveSlotsObjs": { "SlotTwo": { "IsUsed": true, "HeroEnergi": 3 } } }
            """;

        private const string CutText = """{ "AudioOn": fal""";

        private TemporarySettingsFolder _folder = null!;

        [TestInitialize]
        public void CreateFolder() => _folder = new TemporarySettingsFolder();

        [TestCleanup]
        public void DeleteFolder() => _folder.Dispose();

        // ── Läsa och spara ───────────────────────────────────────────────────

        [TestMethod]
        public void Load_ReadsEveryValue()
        {
            WriteFile(SavedText);

            var settings = _folder.StartGame();

            Assert.IsFalse(settings.AudioOn);
            Assert.IsTrue(settings.EditorAudioOn);
            Assert.AreEqual((ScreenMode)0, settings.ScreenMode);
            Assert.IsTrue(settings.ActivePlayer.ShowEnd);
            var slot = settings.SaveSlots.SlotOne;
            Assert.IsTrue(slot.IsUsed);
            Assert.AreEqual(new DateTime(2020, 1, 2, 3, 4, 5), slot.DateTime);
            Assert.AreEqual(new TimeSpan(0, 12, 34), slot.Time);
            Assert.AreEqual(5, slot.HeroEnergi);
            Assert.AreEqual(8, slot.StageCompleted);
            Assert.AreEqual(6, slot.SpawnAtWorldMap);
            CollectionAssert.AreEqual(new[] { 1, 93 }, slot.EnergiCollected);
        }

        [TestMethod]
        public void Load_OldFileWithoutNewerFields_UsesDefaultsForThem()
        {
            WriteFile(OldTextWithoutNewerFields);

            var settings = _folder.StartGame();

            Assert.IsFalse(settings.AudioOn);
            Assert.AreEqual(4, settings.ActivePlayer.StageCompleted);
            Assert.AreEqual(3, settings.SaveSlots.SlotTwo.HeroEnergi);
            Assert.IsTrue(settings.EditorAudioOn);
            Assert.IsNull(settings.ScreenMode);
            Assert.IsFalse(settings.SaveSlots.SlotOne.IsUsed);
        }

        [TestMethod]
        public void Save_WritesExactlyTheSameText()
        {
            WriteFile(SavedText);

            _folder.StartGame().Save();

            AssertFileIs(SavedText);
        }

        [TestMethod]
        public void Save_EverythingSetInCode_WritesExactlyTheExpectedText()
        {
            var settings = _folder.StartGame();
            settings.AudioOn = false;
            settings.ScreenMode = (ScreenMode)0;
            settings.ActivePlayer = new SaveSlot { DateTime = new DateTime(2020, 1, 1), ShowEnd = true };
            settings.SaveSlots.SlotOne = new SaveSlot
            {
                DateTime = new DateTime(2020, 1, 2, 3, 4, 5), Time = new TimeSpan(0, 12, 34), IsUsed = true,
                HeroEnergi = 5, StageCompleted = 8, SpawnAtWorldMap = 6, EnergiCollected = new List<int> { 1, 93 },
            };
            settings.SaveSlots.SlotTwo.DateTime = settings.SaveSlots.SlotThree.DateTime = new DateTime(2020, 1, 1);

            settings.Save();

            AssertFileIs(SavedText);
        }

        [TestMethod]
        public void SetValues_ReachTheDiskOnlyWhenSaved()
        {
            WriteFile(SavedText);
            var settings = _folder.StartGame();

            settings.AudioOn = true;
            settings.EditorAudioOn = false;
            settings.ActivePlayer = new SaveSlot { StageCompleted = 2 };
            AssertFileIs(SavedText);
            settings.Save();

            var afterRestart = _folder.StartGame();
            Assert.IsTrue(afterRestart.AudioOn);
            Assert.IsFalse(afterRestart.EditorAudioOn);
            Assert.AreEqual(2, afterRestart.ActivePlayer.StageCompleted);
        }

        // ── Saknad, trasig eller konstig fil ─────────────────────────────────

        [TestMethod]
        public void MissingFile_GivesDefaultsAndCanBeSaved()
        {
            var settings = _folder.StartGame();

            AssertDefaults(settings);
            settings.AudioOn = false;
            settings.Save();
            Assert.IsFalse(_folder.StartGame().AudioOn);
        }

        [TestMethod]
        [DataRow(CutText, DisplayName = "trasig")]
        [DataRow("",      DisplayName = "tom")]
        [DataRow("null",  DisplayName = "null")]
        public void UnusableFile_WithoutBackup_GivesDefaults(string text)
        {
            WriteFile(text);

            AssertDefaults(_folder.StartGame());
        }

        [TestMethod]
        [DataRow(CutText, DisplayName = "trasig")]
        [DataRow("",      DisplayName = "tom")]
        [DataRow("null",  DisplayName = "null")]
        public void UnusableFile_WithBackup_UsesBackup(string text)
        {
            WriteFile(text);
            WriteBackup(SavedText);

            Assert.AreEqual(8, _folder.StartGame().SaveSlots.SlotOne.StageCompleted);
        }

        [TestMethod]
        public void Save_CutFile_KeepsTheCutTextAndTheBackup()
        {
            WriteFile(CutText);
            WriteBackup(SavedText);

            _folder.StartGame().Save();

            AssertFileIs(SavedText);
            Assert.AreEqual(CutText, File.ReadAllText(_folder.File + ".trasig"));
            CollectionAssert.AreEqual(TemporarySettingsFolder.ToBytes(SavedText), File.ReadAllBytes(_folder.BackupFile));
        }

        // Spelet hittar inte på något i stället för null. Det har det aldrig gjort.
        [TestMethod]
        public void NullInsideTheFile_StaysNull()
        {
            WriteFile("""{ "ActivePlayer": null, "SaveSlotsObjs": null }""");

            var settings = _folder.StartGame();

            Assert.IsNull(settings.ActivePlayer);
            Assert.IsNull(settings.SaveSlots);
        }

        // ── Loggen ───────────────────────────────────────────────────────────

        [TestMethod]
        public void LogOn_UsedBackupIsLoggedOnce()
        {
            WriteFile(CutText);
            WriteBackup(WithLogOn(SavedText));

            _folder.StartGame();

            Assert.AreEqual(1, LogLines("Använder reservkopian"), "bara den andra läsningen ska synas");
        }

        [TestMethod]
        public void LogOn_WholeFile_LogsWhatIsReadAfterwards()
        {
            WriteFile(WithLogOn(SavedText));
            var readWrite = _folder.CreateReadWrite();
            _ = new SettingsService(readWrite);
            Assert.IsFalse(File.Exists(_folder.LogFile), "en hel fil ger inget att logga");

            ReadMissingHighScore(readWrite);

            Assert.AreNotEqual(0, LogLines("highscore.json"));
        }

        [TestMethod]
        public void LogOff_NothingIsLogged()
        {
            WriteFile(CutText);
            WriteBackup(SavedText);
            var readWrite = _folder.CreateReadWrite();
            _ = new SettingsService(readWrite);

            ReadMissingHighScore(readWrite);

            Assert.IsFalse(File.Exists(_folder.LogFile));
        }

        // ── Sparplatser ──────────────────────────────────────────────────────

        [TestMethod]
        [DataRow(1, 0, 2, 3)]
        [DataRow(2, 1, 0, 3)]
        [DataRow(3, 1, 2, 0)]
        [DataRow(4, 1, 2, 3, DisplayName = "okänt nummer rör ingenting")]
        public void ClearSaveSlot_ClearsOnlyThatSlot(int slot, int one, int two, int three)
        {
            var settings = _folder.StartGame();
            var slots = settings.SaveSlots;
            slots.SlotOne.StageCompleted = 1;
            slots.SlotTwo.StageCompleted = 2;
            slots.SlotThree.StageCompleted = 3;

            settings.ClearSaveSlot(slot);

            CollectionAssert.AreEqual(new[] { one, two, three },
                new[] { slots.SlotOne.StageCompleted, slots.SlotTwo.StageCompleted, slots.SlotThree.StageCompleted });
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────

        private void WriteFile(string text)   => File.WriteAllBytes(_folder.File, TemporarySettingsFolder.ToBytes(text));
        private void WriteBackup(string text) => File.WriteAllBytes(_folder.BackupFile, TemporarySettingsFolder.ToBytes(text));

        private static string WithLogOn(string text) => text.Replace("\"Log\": false", "\"Log\": true");

        private int LogLines(string text) => File.ReadLines(_folder.LogFile).Count(line => line.Contains(text));

        private static void ReadMissingHighScore(ReadWrite readWrite)
            => readWrite.ReadJson<List<HighScoreObj>>(@"\Resources\Settings", @"\highscore", ".json");

        private void AssertFileIs(string expected)
        {
            byte[] actual = File.ReadAllBytes(_folder.File);
            Assert.AreEqual(expected.ReplaceLineEndings(), Encoding.UTF8.GetString(actual));
            CollectionAssert.AreEqual(TemporarySettingsFolder.ToBytes(expected), actual);
        }

        private static void AssertDefaults(SettingsService settings)
        {
            Assert.IsTrue(settings.AudioOn);
            Assert.IsTrue(settings.EditorAudioOn);
            Assert.IsNull(settings.ScreenMode);
            Assert.AreEqual(0, settings.ActivePlayer.StageCompleted);
            Assert.IsFalse(settings.SaveSlots.SlotOne.IsUsed);
        }
    }
}
