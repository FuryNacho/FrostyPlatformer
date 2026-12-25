#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FrostyPlatformer.Core;
using FrostyPlatformer.Models;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// Spelarens egna banor ska överleva strömavbrott, trasiga filer och låsta filer,
    /// och en borttagen bana får aldrig komma tillbaka.
    /// Varje test har en egen tillfällig mapp, så spelarens riktiga banor rörs aldrig.
    /// </summary>
    [TestClass]
    public class TiledMapRepositorySafetyTests
    {
        private string _dir = null!, _file = null!, _backup = null!;

        [TestInitialize]
        public void CreateFolder()
        {
            _dir    = Path.Combine(Path.GetTempPath(), "FrostyMaps_" + Guid.NewGuid().ToString("N"));
            _file   = Path.Combine(_dir, "slot1.json");
            _backup = _file + ".bak";
            Directory.CreateDirectory(_dir);
        }

        [TestCleanup]
        public void DeleteFolder() => Directory.Delete(_dir, recursive: true);

        // ── Hjälpmetoder ──────────────────────────────────────────────────────

        private sealed class PowerCut : Exception { }

        // Varje anrop får ett nytt repository, som när spelet startas om.
        private TiledMapRepository Repo() => new(_dir, scanDirectory: true);

        private int  Load()            => Number(Repo().Load("slot1"));
        private void Save(int number)  => Repo().Save("slot1", Map(number));
        private void Cut(string path)  => File.WriteAllText(path, File.ReadAllText(path)[..60]);

        // Banans nummer ligger i första rutan, så att det syns vilken bana som lästes.
        private static LevelObj Map(int number) => new()
        {
            Width = 4, Height = 2, SpawnX = 1, SpawnY = 1,
            TileIndex      = new[] { number, 0, 0, 0, 1, 1, 1, 1 },
            AttributeIndex = new[] { 0, 0, 0, 0, 1, 1, 1, 1 },
        };

        private static int    Number(LevelObj? map) => map?.TileIndex[0] ?? -1;
        private static string Json(int number)      => TiledMapRepository.BuildTiledJson(Map(number));
        private static string Broken(int number)    => Json(number)[..(Json(number).Length / 2)];

        private string[] Names()    => Directory.GetFiles(_dir).Select(f => Path.GetFileName(f)!).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        private string[] AllTexts() => Directory.GetFiles(_dir).Select(File.ReadAllText).ToArray();

        private static FileStream Lock(string path) => new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        // Strömmen går strax före ändring nummer steps + 1. Var filen på väg att skrivas hann bara halva.
        private TiledMapRepository RepoWithPowerCut(int steps) => new(_dir, scanDirectory: true)
        {
            BeforeDiskChange = path =>
            {
                if (steps-- > 0) return;
                if (path.EndsWith(".ny")) File.WriteAllText(path, Broken(9));
                throw new PowerCut();
            }
        };

        private static bool Finishes(Action action)
        {
            try { action(); return true; }
            catch (PowerCut) { return false; }
        }

        private void Prepare(string path, string content, int number)
        {
            if (content == "hel")    File.WriteAllText(path, Json(number));
            if (content == "trasig") File.WriteAllText(path, Broken(number));
            if (content == "tom")    File.WriteAllText(path, "");
        }

        // ── Läsa ──────────────────────────────────────────────────────────────

        [TestMethod]
        public void Load_CutFileWithBackup_UsesBackup()
        {
            File.WriteAllText(_file, Broken(5));
            File.WriteAllText(_backup, Json(4));

            Assert.AreEqual(4, Load());
        }

        [TestMethod]
        [DataRow(0,   DisplayName = "0 byte")]
        [DataRow(700, DisplayName = "bara nollbyte")]
        public void Load_EmptyFileWithBackup_UsesBackup(int zeroBytes)
        {
            File.WriteAllBytes(_file, new byte[zeroBytes]);
            File.WriteAllText(_backup, Json(4));

            Assert.AreEqual(4, Load());
            Save(5);
            Assert.AreEqual(5, Load());
            Assert.AreEqual(Json(4), File.ReadAllText(_backup), "en tom huvudfil får inte tränga undan reservkopian");
        }

        [TestMethod]
        [DataRow("{\"layers\":null}",       DisplayName = "inga lager")]
        [DataRow("{\"width\":2}",           DisplayName = "inget Tiles-lager")]
        [DataRow("null",                    DisplayName = "null")]
        [DataRow("[1, 2]",                  DisplayName = "något annat än en bana")]
        [DataRow("{\"width\":-1,\"height\":1,\"layers\":[{\"name\":\"Tiles\",\"data\":[1]}]}", DisplayName = "negativ bredd")]
        public void Load_NotAMap_UsesBackup_OtherwiseNull(string text)
        {
            File.WriteAllText(_file, text);
            Assert.AreEqual(-1, Load());

            File.WriteAllText(_backup, Json(4));
            Assert.AreEqual(4, Load());
        }

        [TestMethod]
        [DataRow("utf-8",   DisplayName = "utan BOM")]
        [DataRow("bom",     DisplayName = "med BOM")]
        [DataRow("unicode", DisplayName = "UTF-16 med BOM")]
        public void Load_OldMap_WorksAsBefore(string encoding)
        {
            Encoding used = encoding == "unicode" ? Encoding.Unicode : new UTF8Encoding(encoding == "bom");
            File.WriteAllText(_file, Json(6), used);

            Assert.AreEqual(6, Load());
            CollectionAssert.AreEqual(new[] { "slot1.json" }, Names());
        }

        [TestMethod]
        public void Load_WrongNumberOfTiles_UsesBackup_OtherwiseNull()
        {
            File.WriteAllText(_file, WrongNumberOfTiles);
            Assert.AreEqual(-1, Load());

            File.WriteAllText(_backup, Json(4));
            Assert.AreEqual(4, Load());
        }

        [TestMethod]
        public void Save_OverWrongNumberOfTiles_KeepsThatFileAndTheBackup()
        {
            File.WriteAllText(_file, WrongNumberOfTiles);
            File.WriteAllText(_backup, Json(4));

            Save(6);

            Assert.AreEqual(6, Load());
            Assert.AreEqual(Json(4), File.ReadAllText(_backup));
            Assert.AreEqual(WrongNumberOfTiles, File.ReadAllText(_file + ".trasig"));
        }

        // Giltig JSON, men banan är 9x9 och har bara en ruta.
        private const string WrongNumberOfTiles = "{\"width\":9,\"height\":9,\"layers\":[{\"name\":\"Tiles\",\"data\":[8]}]}";

        [TestMethod]
        public void Load_NeverChangesTheFolder()
        {
            // Som spelets egna banor: skrivskyddade filer, en av dem trasig, och en bana som saknas.
            File.WriteAllText(_file, Json(5));
            File.WriteAllText(Path.Combine(_dir, "mapone.json"), Broken(5));
            var before = Directory.GetFiles(_dir).ToDictionary(f => f, f => (File.ReadAllText(f), File.GetLastWriteTimeUtc(f)));
            foreach (string file in before.Keys) File.SetAttributes(file, FileAttributes.ReadOnly);

            try
            {
                var repo = new TiledMapRepository(_dir) { BeforeDiskChange = path => Assert.Fail("läsning ändrade " + path) };

                Assert.AreEqual(5, Number(repo.Load("slot1")));
                Assert.IsNull(repo.Load("mapone"));
                Assert.IsNull(repo.Load("maptwo"));
                Assert.IsNull(new TiledMapRepository(Path.Combine(_dir, "finns-inte")).Load("mapone"));
            }
            finally { foreach (string file in before.Keys) File.SetAttributes(file, FileAttributes.Normal); }

            CollectionAssert.AreEquivalent(before, Directory.GetFiles(_dir).ToDictionary(f => f, f => (File.ReadAllText(f), File.GetLastWriteTimeUtc(f))));
            Assert.AreEqual(0, Directory.GetDirectories(_dir).Length);
        }

        // ── Spara ─────────────────────────────────────────────────────────────

        [TestMethod]
        public void Save_FormatIsUnchanged_AndFirstSaveHasNoExtraFiles()
        {
            Save(3);

            CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(Json(3)), File.ReadAllBytes(_file));   // även: ingen BOM
            CollectionAssert.AreEqual(new[] { "slot1.json" }, Names());
        }

        [TestMethod]
        public void Save_ThenCut_ThePreviousMapIsStillThere()
        {
            Save(1);
            Save(2);
            Save(3);
            Assert.AreEqual(3, Load());

            Cut(_file);

            Assert.AreEqual(2, Load());
        }

        [TestMethod]
        public void Save_OverCutFile_KeepsTheCutFileAndTheBackup()
        {
            File.WriteAllText(_file, Broken(5));
            File.WriteAllText(_backup, Json(4));

            Save(6);

            Assert.AreEqual(6, Load());
            Assert.AreEqual(Json(4), File.ReadAllText(_backup));
            Assert.AreEqual(Broken(5), File.ReadAllText(_file + ".trasig"));
        }

        [TestMethod]
        [DataRow("hel",    "hel")]
        [DataRow("hel",    "saknas")]
        [DataRow("hel",    "trasig")]
        [DataRow("trasig", "hel")]
        [DataRow("tom",    "hel")]
        public void Save_CutAtEveryStep_TheMapIsAlwaysThere(string main, string backup)
        {
            const int Old = 3, New = 4;
            int steps = 0;
            for (bool finished = false; !finished; steps++)
            {
                foreach (string file in Directory.GetFiles(_dir)) File.Delete(file);
                Prepare(_file,   main,   main   == "hel" ? Old : 8);
                Prepare(_backup, backup, backup == "hel" ? Old : 8);

                finished = Finishes(() => RepoWithPowerCut(steps).Save("slot1", Map(New)));

                string state = $"avbrott före steg {steps + 1}: " + string.Join(", ", Names());
                Assert.AreEqual(finished ? New : Old, Load(), state);
                if (main == "trasig" || backup == "trasig") CollectionAssert.Contains(AllTexts(), Broken(8), state);
                CollectionAssert.AreEqual(new[] { "slot1" }, Repo().GetAvailableMapIds().ToArray(), state);

                // Nästa sparning ska fungera som vanligt.
                Save(New + 1);
                Assert.AreEqual(New + 1, Load(), state);
                Assert.AreEqual(Json(finished ? New : Old), File.ReadAllText(_backup), state);
            }
            Assert.IsTrue(steps > 2, "testet ska ha avbrutit på flera ställen");
        }

        // ── Låst fil ──────────────────────────────────────────────────────────

        [TestMethod]
        public void LockedForAMoment_IsReadAnyway()
        {
            File.WriteAllText(_file, Json(5));
            var hold = Lock(_file);
            using var release = new System.Threading.Timer(_ => hold.Dispose(), null, 60, System.Threading.Timeout.Infinite);

            Assert.AreEqual(5, Load());
        }

        [TestMethod]
        [DataRow(true,  DisplayName = "huvudfilen låst")]
        [DataRow(false, DisplayName = "reservkopian låst")]
        public void Save_Locked_ThrowsAndLeavesTheMapUntouched(bool mainFile)
        {
            File.WriteAllText(_file, Json(5));
            File.WriteAllText(_backup, Json(4));

            using (Lock(mainFile ? _file : _backup))
                Assert.ThrowsExactly<IOException>(() => Save(6));

            Assert.AreEqual(Json(5), File.ReadAllText(_file));
            Assert.AreEqual(Json(4), File.ReadAllText(_backup));
        }

        [TestMethod]
        public void LockedWhenRead_ThenSaved_TheNewerMapIsKept()
        {
            File.WriteAllText(_file, Json(5));
            File.WriteAllText(_backup, Json(4));

            using (Lock(_file)) Assert.AreEqual(4, Load());
            for (int i = 0; i < 3; i++) Save(6);

            CollectionAssert.Contains(AllTexts(), Json(5), "spelaren såg aldrig bana 5, så den ska ligga kvar någonstans");
        }

        [TestMethod]
        public void Editor_SaveFails_SaysSoAndKeepsTheMapOpen()
        {
            File.WriteAllText(_file, Json(5));
            var rc       = new FakeRenderContext();
            var input    = new FakeInputProvider();
            var context  = new GameContext { ScreenWidth = 480, ScreenHeight = 270 };
            var services = new GameServices(
                input: input, camera: new CameraSystem(), tileRenderer: new TileMapRenderer(), renderContext: rc,
                stateManager: new GameStateManager(), audio: new FakeAudioSystem(), score: null!,
                script: new FakeScriptSystem(), settings: new FakeSettingsService(), assets: new FakeAssets(),
                userMaps: Repo(), dialog: new FakeDialogSystem(),
                worldMap: new FakeWorldMapSystem(), saveLoad: null!, parallax: new ParallaxSystem(),
                userMapScores: new FakeUserMapScoreRepository(), changeMap: (_, _, _) => { }, reset: null!, exitGame: null!,
                setScreenMode: null!, stageProgress: new StageProgress(new FakeSettingsService()), effectsRandom: new Random(1));
            var editor = new EditorState(services);
            editor.Enter(context);
            input.IsConfirmPressed = true;    // öppnar slot1
            editor.Update(context, 0.016f);
            input.IsConfirmPressed = false;

            input.IsEditorSave = true;
            using (Lock(_file)) editor.Update(context, 0.016f);
            CollectionAssert.Contains(Texts(), "Could not save 'slot1'");

            editor.Update(context, 0.016f);
            CollectionAssert.Contains(Texts(), "Saved: UserMaps/slot1.json");
            Assert.AreEqual(5, Load());

            string[] Texts()
            {
                rc.DrawnTexts.Clear();
                editor.Draw(rc, context);
                return rc.DrawnTexts.Select(t => t.Text).ToArray();
            }
        }

        // ── Ta bort ───────────────────────────────────────────────────────────

        [TestMethod]
        public void Load_OnlyBackupLeft_TheMapDoesNotExist()
        {
            File.WriteAllText(_backup, Json(4));

            Assert.AreEqual(-1, Load());
            Assert.AreEqual(0, Repo().GetAvailableMapIds().Count());
        }

        [TestMethod]
        public void Delete_RemovesAllExtraFiles_ButNothingElse()
        {
            string[] extras = { "", ".bak", ".ny", ".bak.ny", ".trasig", ".trasig2", ".trasig9", ".trasig.ny", ".undanlagd", ".undanlagd3", ".undanlagd9.ny" };
            string[] others = { "scores.json", "scores.json.bak", "slot10.json", "slot10.json.bak", "slot2.json", "slot2.json.bak", "slot1.json.min-egen-kopia" };
            foreach (string name in extras.Select(e => "slot1.json" + e).Concat(others))
                File.WriteAllText(Path.Combine(_dir, name), Json(1));

            Repo().Delete("slot1");

            CollectionAssert.AreEquivalent(others, Names());
        }

        [TestMethod]
        public void Delete_MissingFolder_DoesNothing()
            => new TiledMapRepository(Path.Combine(_dir, "finns-inte")).Delete("slot1");

        [TestMethod]
        public void DeletedMap_DoesNotComeBack_WhenANewMapInTheSameSlotIsCut()
        {
            Save(1);
            Save(2);
            Repo().Delete("slot1");
            Assert.AreEqual(-1, Load());

            Save(7);
            Cut(_file);
            Assert.AreEqual(-1, Load());

            Save(8);
            Save(9);
            Cut(_file);
            Assert.AreEqual(8, Load());
        }

        [TestMethod]
        public void DeletedMap_LeftoverBackup_IsRemovedBeforeTheNewMapIsSaved()
        {
            // Så blir det om någon själv tar bort slot1.json i Utforskaren, eller om reservkopian var låst.
            for (int steps = 0, finished = 0; finished == 0; steps++)
            {
                File.Delete(_file);
                File.WriteAllText(_backup, Json(1));

                if (Finishes(() => RepoWithPowerCut(steps).Save("slot1", Map(7)))) finished = 1;

                Assert.AreEqual(finished == 1 ? 7 : -1, Load(), $"avbrott före steg {steps + 1}");
                if (File.Exists(_file)) Cut(_file);
                Assert.AreEqual(-1, Load(), $"avbrott före steg {steps + 1}");
            }
        }

        [TestMethod]
        [DataRow("hel",    DisplayName = "hel bana")]
        [DataRow("trasig", DisplayName = "trasig bana")]
        public void Delete_CutAtEveryStep_OldMapNeverComesBack(string main)
        {
            int steps = 0;
            for (bool finished = false; !finished; steps++)
            {
                foreach (string file in Directory.GetFiles(_dir)) File.Delete(file);
                Prepare(_file, main, 3);
                foreach (string extra in new[] { ".bak", ".trasig", ".trasig2", ".undanlagd" })
                    File.WriteAllText(_file + extra, Json(2));

                finished = Finishes(() => RepoWithPowerCut(steps).Delete("slot1"));

                string state = $"avbrott före steg {steps + 1}: " + string.Join(", ", Names());
                if (finished) Assert.AreEqual(0, Names().Length, state);
                else          Assert.IsTrue(File.Exists(_file), "huvudfilen ska försvinna sist, " + state);
                if (main == "hel" && !finished) Assert.AreEqual(3, Load(), state);
                if (steps > 0) Assert.IsFalse(File.Exists(_backup), "reservkopian ska försvinna först, " + state);

                // Spelaren tar bort banan igen och bygger en ny på samma plats, och den klipps av.
                Repo().Delete("slot1");
                Assert.AreEqual(-1, Load(), state);
                Save(7);
                Cut(_file);
                Assert.AreEqual(-1, Load(), state);
            }
            Assert.IsTrue(steps > 4, "testet ska ha avbrutit på flera ställen");
        }

        [TestMethod]
        public void Delete_BackupLocked_MapIsGoneAndStaysGone()
        {
            Save(1);
            Save(2);

            using (Lock(_backup))
            {
                Repo().Delete("slot1");
                Assert.AreEqual(-1, Load());
                Assert.ThrowsExactly<IOException>(() => Save(7), "hellre ett fel än en ny bana bredvid den borttagnas reservkopia");
                Assert.AreEqual(-1, Load());
            }

            Save(7);
            Cut(_file);
            Assert.AreEqual(-1, Load());
        }

        [TestMethod]
        public void Delete_MapLocked_ThrowsAsBeforeAndTheMapIsStillThere()
        {
            Save(2);

            using (Lock(_file))
                Assert.ThrowsExactly<IOException>(() => Repo().Delete("slot1"));

            Assert.AreEqual(2, Load());
        }

        // ── Listan ────────────────────────────────────────────────────────────

        [TestMethod]
        public void ExtraFiles_AreNotListedAsMaps()
        {
            foreach (string extra in new[] { "", ".bak", ".ny", ".bak.ny", ".trasig", ".trasig2", ".undanlagd" })
                File.WriteAllText(_file + extra, Json(1));

            CollectionAssert.AreEqual(new[] { "slot1" }, Repo().GetAvailableMapIds().ToArray());
        }
    }
}
