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

namespace UnitTest
{
    /// <summary>
    /// Sparfilerna ska överleva strömavbrott, trasiga filer och låsta filer.
    /// Varje test har en egen tillfällig mapp, så spelarens riktiga filer rörs aldrig.
    /// </summary>
    [TestClass]
    public class ReadWriteSafetyTests
    {
        private const string Folder    = @"\Resources\Settings";
        private const string Name      = @"\settings";
        private const string Extension = ".json";

        private string _root = null!, _file = null!, _backup = null!;

        private string SettingsDir => Path.GetDirectoryName(_file)!;

        [TestInitialize]
        public void CreateFolder()
        {
            _root   = Path.Combine(Path.GetTempPath(), "FrostyReadWrite_" + Guid.NewGuid().ToString("N"));
            _file   = Path.Combine(_root, "Resources", "Settings", "settings.json");
            _backup = _file + ".bak";
            Directory.CreateDirectory(SettingsDir);
        }

        [TestCleanup]
        public void DeleteFolder() => Directory.Delete(_root, recursive: true);

        // ── Hjälpmetoder ──────────────────────────────────────────────────────

        // Varje anrop får en ny ReadWrite, som när spelet startas om.
        private SettingsObj? Read()          => new ReadWrite(_root).ReadJson<SettingsObj>(Folder, Name, Extension);
        private bool         Write(int stage) => Write(new ReadWrite(_root), stage);
        private static bool  Write(ReadWrite rw, int stage) => rw.WriteJson(Folder, Name, Extension, Progress(stage));

        private static SettingsObj Progress(int stage)
        {
            var settings = new SettingsObj();
            settings.SaveSlotsObjs.SlotOne.IsUsed         = true;
            settings.SaveSlotsObjs.SlotOne.StageCompleted = stage;
            // Fast datum, så att samma framsteg alltid ger exakt samma text.
            foreach (var slot in new[] { settings.ActivePlayer, settings.SaveSlotsObjs.SlotOne, settings.SaveSlotsObjs.SlotTwo, settings.SaveSlotsObjs.SlotThree })
                slot.DateTime = new DateTime(2020, 1, 1);
            return settings;
        }

        private static string Json(int stage)   => System.Text.Json.JsonSerializer.Serialize(Progress(stage));
        private static string Broken(int stage) => Json(stage)[..(Json(stage).Length / 2)];
        private static int    Stage(SettingsObj? settings) => settings?.SaveSlotsObjs.SlotOne.StageCompleted ?? -1;

        private static int StageIn(string path)
        {
            try { return Stage(System.Text.Json.JsonSerializer.Deserialize<SettingsObj>(File.ReadAllText(path))); }
            catch (Exception ex) when (ex is System.Text.Json.JsonException or IOException) { return -1; }
        }

        private string[] AllTexts()        => Directory.GetFiles(SettingsDir).Select(File.ReadAllText).ToArray();
        private string[] Files(string end) => Directory.GetFiles(SettingsDir).Where(f => Path.GetFileName(f).Contains(end)).ToArray();

        // ── Läsa ──────────────────────────────────────────────────────────────

        [TestMethod]
        public void Read_CutFileWithBackup_UsesBackup()
        {
            File.WriteAllText(_file, Broken(5));
            File.WriteAllText(_backup, Json(4));

            Assert.AreEqual(4, Stage(Read()));
        }

        [TestMethod]
        [DataRow(0,   DisplayName = "0 byte")]
        [DataRow(700, DisplayName = "bara nollbyte")]
        public void Read_EmptyFileWithBackup_UsesBackup(int zeroBytes)
        {
            File.WriteAllBytes(_file, new byte[zeroBytes]);
            File.WriteAllText(_backup, Json(4));

            Assert.AreEqual(4, Stage(Read()));
            Assert.IsTrue(Write(5));
            Assert.AreEqual(5, Stage(Read()));
            Assert.AreEqual(4, StageIn(_backup), "en tom huvudfil får inte tränga undan reservkopian");
            Assert.AreEqual(0, Files("trasig").Length, "en tom fil har inget att bevara");
        }

        [TestMethod]
        public void Read_FileSaysNull_UsesBackup()
        {
            File.WriteAllText(_file, "null");
            File.WriteAllText(_backup, Json(4));

            Assert.AreEqual(4, Stage(Read()));
        }

        [TestMethod]
        public void Read_MissingFileWithBackup_UsesBackupAndWritesToLog()
        {
            File.WriteAllText(_backup, Json(4));

            var settings = new ReadWrite(_root, enableWriteToLog: true).ReadJson<SettingsObj>(Folder, Name, Extension);

            Assert.AreEqual(4, Stage(settings));
            StringAssert.Contains(File.ReadAllText(Path.Combine(_root, "Log", "log.txt")), "settings.json.bak");
        }

        [TestMethod]
        public void Read_LogCannotBeWritten_StillReturnsBackup()
        {
            File.WriteAllText(_backup, Json(4));
            Directory.CreateDirectory(Path.Combine(_root, "Log", "log.txt"));   // en mapp där loggfilen skulle ligga

            var settings = new ReadWrite(_root, enableWriteToLog: true).ReadJson<SettingsObj>(Folder, Name, Extension);

            Assert.AreEqual(4, Stage(settings));
        }

        [TestMethod]
        [DataRow(false, DisplayName = "utan BOM")]
        [DataRow(true,  DisplayName = "med BOM")]
        public void Read_OldFile_WorksAsBefore(bool bom)
        {
            // Så här ser dagens fil ut: indragen, inga extrafiler bredvid.
            string json = System.Text.Json.JsonSerializer.Serialize(Progress(6), new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(_file, json, new UTF8Encoding(bom));

            Assert.AreEqual(6, Stage(Read()));
            Assert.AreEqual(1, Directory.GetFiles(SettingsDir).Length, "att läsa ska inte skapa några filer");
        }

        [TestMethod]
        public void Write_FormatIsUnchanged()
        {
            Assert.IsTrue(Write(3));

            string expected = System.Text.Json.JsonSerializer.Serialize(Read(), new System.Text.Json.JsonSerializerOptions { WriteIndented = true });
            CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(expected), File.ReadAllBytes(_file));   // även: ingen BOM
        }

        [TestMethod]
        public void NewInstallation_WorksWithoutExtraFiles()
        {
            Directory.Delete(SettingsDir);

            Assert.IsNull(Read());
            Assert.IsTrue(Write(1));

            Assert.AreEqual(1, Stage(Read()));
            CollectionAssert.AreEqual(new[] { _file }, Directory.GetFiles(SettingsDir));
        }

        // ── Skriva ────────────────────────────────────────────────────────────

        [TestMethod]
        public void Write_Twice_BackupIsThePreviousSave()
        {
            Assert.IsTrue(Write(1));
            Assert.IsTrue(Write(2));
            Assert.AreEqual(1, StageIn(_backup));

            Assert.IsTrue(Write(3));
            Assert.AreEqual(2, StageIn(_backup));
            Assert.AreEqual(3, Stage(Read()));
            Assert.AreEqual(2, Directory.GetFiles(SettingsDir).Length);
        }

        [TestMethod]
        public void Write_CutFileWithoutBackup_KeepsTheCutFile()
        {
            File.WriteAllText(_file, Broken(5));

            Assert.IsNull(Read());
            Assert.IsTrue(Write(0));
            Assert.IsTrue(Write(1));

            Assert.AreEqual(Broken(5), File.ReadAllText(_file + ".trasig"));
            Assert.AreEqual(1, Stage(Read()));
        }

        [TestMethod]
        public void Write_CutFile_KeepsTheGoodBackup()
        {
            File.WriteAllText(_file, Broken(5));
            File.WriteAllText(_backup, Json(4));

            Assert.IsTrue(Write(6));

            Assert.AreEqual(6, Stage(Read()));
            Assert.AreEqual(4, StageIn(_backup));
            Assert.AreEqual(Broken(5), File.ReadAllText(_file + ".trasig"));
        }

        [TestMethod]
        public void Write_BothCut_KeepsBoth()
        {
            File.WriteAllText(_file, Broken(5));
            File.WriteAllText(_backup, "{ trasig reservkopia");

            Assert.IsNull(Read());
            for (int stage = 1; stage <= 3; stage++) Assert.IsTrue(Write(stage));

            CollectionAssert.IsSubsetOf(new[] { Broken(5), "{ trasig reservkopia" }, AllTexts());
        }

        [TestMethod]
        public void Write_CutAgain_KeepsOlderCutFiles()
        {
            File.WriteAllText(_file + ".trasig", "gammal trasig");
            File.WriteAllText(_file, Broken(5));

            Assert.IsTrue(Write(6));

            CollectionAssert.IsSubsetOf(new[] { "gammal trasig", Broken(5) }, AllTexts());
        }

        [TestMethod]
        public void Write_CutManyTimes_NumberOfFilesIsLimited()
        {
            for (int i = 1; i <= 30; i++)
            {
                File.WriteAllText(_file, "{ trasig nummer " + i);
                Assert.IsTrue(Write(i));
            }

            string[] kept = Files("trasig").Select(File.ReadAllText).ToArray();
            Assert.AreEqual(9, kept.Length);
            for (int i = 1; i <= 8; i++) CollectionAssert.Contains(kept, "{ trasig nummer " + i, "de äldsta ska vara kvar");
            CollectionAssert.Contains(kept, "{ trasig nummer 30", "den senaste ska vara kvar");
        }

        [TestMethod]
        public void Write_SameCutFileManyTimes_IsKeptOnce()
        {
            for (int i = 1; i <= 5; i++)
            {
                File.WriteAllText(_file, Broken(5));
                Assert.IsTrue(Write(i));
            }

            Assert.AreEqual(1, Files("trasig").Length);
        }

        [TestMethod]
        public void LeftoverTemporaryFiles_DoNotDisturb()
        {
            File.WriteAllText(_file, Json(3));
            foreach (string leftover in new[] { _file + ".ny", _backup + ".ny", _file + ".trasig.ny" })
                File.WriteAllText(leftover, Broken(9) + new string(' ', 5000));   // längre än det som skrivs sedan

            Assert.AreEqual(3, Stage(Read()));
            Assert.IsTrue(Write(4));

            Assert.AreEqual(4, Stage(Read()));
            Assert.AreEqual(3, StageIn(_backup));
        }

        [TestMethod]
        public void Write_CannotCreateNewFile_LeavesOldFileUntouched()
        {
            File.WriteAllText(_file, Json(3));
            Directory.CreateDirectory(_file + ".ny");   // en mapp i vägen: den nya filen går inte att skapa

            Assert.IsFalse(Write(4));

            Assert.AreEqual(Json(3), File.ReadAllText(_file));
        }

        // ── Låst fil ──────────────────────────────────────────────────────────

        [TestMethod]
        public void LockedFile_IsNotTreatedAsBroken()
        {
            File.WriteAllText(_file, Json(5));
            var rw = new ReadWrite(_root);

            using (new FileStream(_file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Assert.IsNull(rw.ReadJson<SettingsObj>(Folder, Name, Extension));
                Assert.IsFalse(Write(rw, 0));
            }

            Assert.AreEqual(Json(5), File.ReadAllText(_file));
            Assert.AreEqual(0, Files("trasig").Length);
        }

        [TestMethod]
        public void LockedForAMoment_IsReadAnyway()
        {
            File.WriteAllText(_file, Json(5));
            var hold = new FileStream(_file, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            using var release = new System.Threading.Timer(_ => hold.Dispose(), null, 60, System.Threading.Timeout.Infinite);

            Assert.AreEqual(5, Stage(Read()));
        }

        [TestMethod]
        [DataRow(true,  DisplayName = "huvudfilen låst")]
        [DataRow(false, DisplayName = "huvudfilen borta, reservkopian låst")]
        public void LockedWhenRead_ThenSavedManyTimes_OldProgressIsKept(bool mainFile)
        {
            string locked = mainFile ? _file : _backup;
            File.WriteAllText(locked, Json(5));

            using (new FileStream(locked, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.IsNull(Read());

            // Spelet har nu börjat med tomma inställningar och sparar flera gånger, även med en ny ReadWrite.
            for (int i = 0; i < 4; i++) Assert.IsTrue(Write(0));

            Assert.AreEqual(1, Files("undanlagd").Length);
            Assert.AreEqual(5, StageIn(Files("undanlagd")[0]));
            Assert.AreEqual(0, Files("trasig").Length, "filen var hel, bara låst");
        }

        [TestMethod]
        public void LockedWhenRead_UsesOlderBackupButKeepsTheNewerFile()
        {
            File.WriteAllText(_file, Json(5));
            File.WriteAllText(_backup, Json(4));

            using (new FileStream(_file, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                Assert.AreEqual(4, Stage(Read()));
            for (int i = 0; i < 3; i++) Assert.IsTrue(Write(4));

            Assert.AreEqual(5, StageIn(_file + ".undanlagd"));
        }

        // ── Avbrott mitt i ────────────────────────────────────────────────────

        private sealed class PowerCut : Exception { }

        [TestMethod]
        [DataRow("hel",    "hel")]
        [DataRow("hel",    "saknas")]
        [DataRow("hel",    "trasig")]
        [DataRow("trasig", "hel")]
        [DataRow("tom",    "hel")]
        [DataRow("saknas", "hel")]
        public void CutAtEveryStep_ThereIsAlwaysAWholeFile(string main, string backup)
        {
            const int Old = 3, New = 4;
            int steps = 0;
            for (bool finished = false; !finished; steps++)
            {
                foreach (string file in Directory.GetFiles(SettingsDir)) File.Delete(file);
                Prepare(_file, main);
                Prepare(_backup, backup);

                int left = steps;
                var rw = new ReadWrite(_root)
                {
                    BeforeDiskChange = path =>
                    {
                        if (left-- > 0) return;
                        if (path.EndsWith(".ny")) File.WriteAllText(path, Broken(9));   // hann bara skriva halva
                        throw new PowerCut();
                    }
                };
                finished = Write(rw, New);

                string state = $"avbrott före steg {steps + 1}: " + string.Join(", ", Directory.GetFiles(SettingsDir).Select(Path.GetFileName));
                Assert.IsTrue(StageIn(_file) is Old or New || StageIn(_backup) is Old or New, state);
                Assert.AreEqual(finished ? New : Old, Stage(Read()), state);
                if (main == "trasig") CollectionAssert.Contains(AllTexts(), Broken(8), state);
                if (backup == "trasig") CollectionAssert.Contains(AllTexts(), Broken(8), state);

                // Nästa sparning ska fungera som vanligt, och den hela filen ska finnas kvar som reserv.
                Assert.IsTrue(Write(New + 1), state);
                Assert.AreEqual(New + 1, Stage(Read()), state);
                Assert.AreEqual(finished ? New : Old, StageIn(_backup), state);
                if (main == "trasig" || backup == "trasig") CollectionAssert.Contains(AllTexts(), Broken(8), state);
            }
            Assert.IsTrue(steps > 2, "testet ska ha avbrutit på flera ställen");

            static void Prepare(string path, string content)
            {
                if (content == "hel")    File.WriteAllText(path, Json(Old));
                if (content == "trasig") File.WriteAllText(path, Broken(8));
                if (content == "tom")    File.WriteAllText(path, "");
            }
        }

        // ── scores.json och egna banor ────────────────────────────────────────

        private string UserMapsDir => Path.Combine(_root, "Resources", "Assets", "MapData", "UserMaps");

        [TestMethod]
        public void Scores_CutFile_UsesBackupAndIsNotListedAsMap()
        {
            var scores = new UserMapScoreRepository(new ReadWrite(_root));
            scores.SaveRecord("slot1", "ABC", TimeSpan.FromSeconds(10));
            scores.SaveRecord("slot2", "DEF", TimeSpan.FromSeconds(20));

            string file = Path.Combine(UserMapsDir, "scores.json");
            string cut  = File.ReadAllText(file)[..60];
            File.WriteAllText(file, cut);

            Assert.AreEqual("ABC", scores.GetRecord("slot1")?.Handle);
            scores.SaveRecord("slot3", "GHI", TimeSpan.FromSeconds(30));

            Assert.AreEqual("ABC", scores.GetRecord("slot1")?.Handle);
            Assert.AreEqual("GHI", scores.GetRecord("slot3")?.Handle);
            Assert.AreEqual(cut, File.ReadAllText(file + ".trasig"));

            File.WriteAllText(file + ".ny", "rest av en avbruten skrivning");
            var maps = new TiledMapRepository(UserMapsDir, scanDirectory: true);
            CollectionAssert.AreEqual(new[] { "scores" }, maps.GetAvailableMapIds().ToArray());   // som förut
        }

        [TestMethod]
        public void Scores_ClearedRecord_DoesNotComeBack()
        {
            var scores = new UserMapScoreRepository(new ReadWrite(_root));
            scores.SaveRecord("slot1", "ABC", TimeSpan.FromSeconds(10));

            scores.DeleteRecord("slot1");

            var afterRestart = new UserMapScoreRepository(new ReadWrite(_root));
            Assert.IsNull(afterRestart.GetRecord("slot1"));
            afterRestart.SaveRecord("slot2", "DEF", TimeSpan.FromSeconds(20));
            Assert.IsNull(afterRestart.GetRecord("slot1"));
        }

        [TestMethod]
        public void Scores_NullInTheFile_OtherRecordsStillWork()
        {
            Directory.CreateDirectory(UserMapsDir);
            File.WriteAllText(Path.Combine(UserMapsDir, "scores.json"), """
                [ null, { "SlotId": null, "Handle": "XYZ", "BestTime": "00:00:05" }, { "SlotId": "slot1", "Handle": null, "BestTime": "00:00:10" },
                  null, { "SlotId": "slot2", "Handle": "DEF", "BestTime": "00:00:20" } ]
                """);
            var scores = new UserMapScoreRepository(new ReadWrite(_root));

            Assert.AreEqual(("", TimeSpan.FromSeconds(10)), (scores.GetRecord("slot1")?.Handle, scores.GetRecord("slot1")?.BestTime));
            Assert.AreEqual("DEF", scores.GetRecord("slot2")?.Handle);
            Assert.IsNull(scores.GetRecord("slot3"));

            scores.SaveRecord("slot3", "GHI", TimeSpan.FromSeconds(30));
            scores.SaveRecord("slot2", "NEW", TimeSpan.FromSeconds(15));
            scores.DeleteRecord("slot1");

            Assert.IsNull(scores.GetRecord("slot1"));
            Assert.AreEqual("NEW", scores.GetRecord("slot2")?.Handle);
            Assert.AreEqual("GHI", scores.GetRecord("slot3")?.Handle);
        }

        [TestMethod]
        public void Scores_DeleteFirst_WithNullInTheFile_DeletesOnlyThatRecord()
        {
            Directory.CreateDirectory(UserMapsDir);
            File.WriteAllText(Path.Combine(UserMapsDir, "scores.json"), """[ null, { "SlotId": "slot1" }, { "SlotId": "slot2" } ]""");
            var scores = new UserMapScoreRepository(new ReadWrite(_root));

            scores.DeleteRecord("slot1");

            Assert.IsNull(scores.GetRecord("slot1"));
            Assert.IsNotNull(scores.GetRecord("slot2"));
        }

        [TestMethod]
        public void HighScore_ListWorksTheSameWay()
        {
            var rw   = new ReadWrite(_root);
            var list = new List<HighScoreObj> { new() { Handle = "ABC", TimeSpan = TimeSpan.FromMinutes(9) } };
            Assert.IsTrue(rw.WriteJson(Folder, @"\highscore", Extension, list));
            list[0].Handle = "DEF";
            Assert.IsTrue(rw.WriteJson(Folder, @"\highscore", Extension, list));
            File.WriteAllText(Path.Combine(SettingsDir, "highscore.json"), "[{\"Hand");

            var read = rw.ReadJson<List<HighScoreObj>>(Folder, @"\highscore", Extension);

            Assert.AreEqual("ABC", read?.Single().Handle);
        }
    }
}
