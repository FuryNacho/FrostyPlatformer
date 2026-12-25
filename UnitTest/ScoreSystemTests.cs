#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using FrostyPlatformer.Models;
using FrostyPlatformer.Systems;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// Den riktiga ScoreSystem mot en egen tillfällig mapp: vad den läser, hur listan fylls på och sorteras,
    /// när den sparar och exakt vilken text den sparar.
    /// </summary>
    [TestClass]
    public class ScoreSystemTests
    {
        private const int Places = 5;
        private const string Empty = "Empty";
        private static readonly TimeSpan EmptyTime = new(7, 23, 59, 59);

        // Exakt så här ser filen ut på disken. Ändras texten kan spelarens gamla topplista sluta fungera.
        private const string SavedText = """
            [
              {
                "Handle": "ABC",
                "TimeSpan": "00:09:08.1230000",
                "DateTime": "2020-01-02T03:04:05",
                "Percent": 100
              },
              {
                "Handle": "DEF",
                "TimeSpan": "01:00:00",
                "DateTime": "2020-01-01T00:00:00",
                "Percent": 42
              },
              {
                "Handle": "Empty",
                "TimeSpan": "7.23:59:59",
                "DateTime": "2020-07-28T00:00:00",
                "Percent": 0
              },
              {
                "Handle": "Empty",
                "TimeSpan": "7.23:59:59",
                "DateTime": "2020-07-28T00:00:00",
                "Percent": 0
              },
              {
                "Handle": "Empty",
                "TimeSpan": "7.23:59:59",
                "DateTime": "2020-07-28T00:00:00",
                "Percent": 0
              }
            ]
            """;

        private const string ClearedRow = """
              {
                "Handle": "Empty",
                "TimeSpan": "7.23:59:59",
                "DateTime": "2020-07-28T00:00:00",
                "Percent": 0
              }
            """;

        private const string CutText = """[{"Hand""";

        private TemporarySettingsFolder _folder = null!;

        [TestInitialize]
        public void CreateFolder() => _folder = new TemporarySettingsFolder();

        [TestCleanup]
        public void DeleteFolder() => _folder.Dispose();

        // Läser filen på nytt, som när spelet startas om.
        private ScoreSystem StartGame() => new(_folder.CreateReadWrite());

        // ── Läsa ─────────────────────────────────────────────────────────────

        [TestMethod]
        public void Load_ReadsEveryValue()
        {
            WriteFile(SavedText);

            var first = StartGame().GetList()[0];

            Assert.AreEqual("ABC", first.Handle);
            Assert.AreEqual(new TimeSpan(0, 0, 9, 8, 123), first.TimeSpan);
            Assert.AreEqual(new DateTime(2020, 1, 2, 3, 4, 5), first.DateTime);
            Assert.AreEqual(100, first.Percent);
        }

        [TestMethod]
        public void Load_UnsortedFile_SortsByTimeThenDate()
        {
            WriteRows(Row("C", 9, day: 1), Row("B", 5, day: 3), Row("A", 5, day: 2), Row("E", 20, day: 1), Row("D", 10, day: 9));

            Assert.AreEqual("A B C D E", Handles(StartGame()));
        }

        [TestMethod]
        [DataRow(1)]
        [DataRow(4)]
        public void Load_FewerThanFiveRows_IsFilledWithEmptyRowsDatedNow(int rows)
        {
            WriteRows(ManyRows(rows));

            var before = DateTime.Now;
            var list = StartGame().GetList();

            Assert.AreEqual(Places, list.Count);
            Assert.IsTrue(list.Take(rows).All(row => row.Handle != Empty));
            AssertEmptyRowsDatedNow(list.Skip(rows), before);
        }

        [TestMethod]
        [DataRow(5)]
        [DataRow(6)]
        [DataRow(8)]
        public void Load_FiveRowsOrMore_KeepsThemAll(int rows)
        {
            WriteRows(ManyRows(rows));

            Assert.AreEqual(string.Join(" ", ManyRows(rows).Select(row => row.Handle)), Handles(StartGame()));
        }

        [TestMethod]
        public void MissingFile_GivesFiveEmptyRowsThatAreNotSaved()
        {
            var before = DateTime.Now;

            var list = StartGame().GetList();

            Assert.AreEqual(Places, list.Count);
            AssertEmptyRowsDatedNow(list, before);
            Assert.AreEqual(0, new FileInfo(_folder.HighScoreFile).Length, "filen skapas tom");
        }

        [TestMethod]
        [DataRow(CutText, DisplayName = "trasig")]
        [DataRow("",      DisplayName = "tom")]
        [DataRow("null",  DisplayName = "null")]
        [DataRow("[]",    DisplayName = "tom lista")]
        public void UnusableFile_WithoutBackup_GivesFiveEmptyRows(string text)
        {
            WriteFile(text);
            var before = DateTime.Now;

            var list = StartGame().GetList();

            Assert.AreEqual(Places, list.Count);
            AssertEmptyRowsDatedNow(list, before);
        }

        [TestMethod]
        [DataRow(CutText, DisplayName = "trasig")]
        [DataRow("",      DisplayName = "tom")]
        [DataRow("null",  DisplayName = "null")]
        public void UnusableFile_WithBackup_UsesBackup(string text)
        {
            WriteFile(text);
            Write(_folder.HighScoreFile + ".bak", SavedText);

            Assert.AreEqual("ABC DEF Empty Empty Empty", Handles(StartGame()));
        }

        // ── Null i filen ─────────────────────────────────────────────────────

        private const string TextWithNulls = """
            [ { "Handle": "BBB", "TimeSpan": "00:02:00" }, null, { "Handle": null, "TimeSpan": "00:01:00", "Percent": 42 }, { "Handle": "CCC", "TimeSpan": "00:03:00" } ]
            """;

        [TestMethod]
        public void NullRow_IsSkipped_AndNullHandleIsKeptWithoutAName()
        {
            WriteFile(TextWithNulls);
            var scores = StartGame();

            Assert.AreEqual(" BBB CCC Empty Empty", Handles(scores));
            Assert.AreEqual((Minutes(1), 42), (scores.GetList()[0].TimeSpan, scores.GetList()[0].Percent));
            Assert.IsFalse(scores.IsNewFirstPlace(Minutes(1)));
            Assert.IsTrue(scores.PlacesOnHighScore(Minutes(4)));

            scores.PutOnHighScore(Row("NEW", 2, day: 20));
            scores.Save();
            Assert.AreEqual(" BBB NEW CCC Empty", Handles(StartGame()));
        }

        [TestMethod]
        [DataRow("[null]")]
        [DataRow("[null,null,null,null,null,null]")]
        public void OnlyNullRows_GivesFiveEmptyRows(string text)
        {
            WriteFile(text);

            Assert.AreEqual("Empty Empty Empty Empty Empty", Handles(StartGame()));
        }

        [TestMethod]
        public void Reset_AfterNullRows_GivesFiveEmptyRows()
        {
            WriteFile(TextWithNulls);

            StartGame().Reset();

            Assert.AreEqual("Empty Empty Empty Empty Empty", Handles(StartGame()));
        }

        // ── Får tiden plats? ─────────────────────────────────────────────────

        [TestMethod]
        [DataRow(4, true)]
        [DataRow(5, false, DisplayName = "samma tid som sista raden räcker inte")]
        [DataRow(6, false)]
        public void PlacesOnHighScore_MustBeatTheLastRow(int minutes, bool expected)
        {
            WriteRows(ManyRows(Places));

            Assert.AreEqual(expected, StartGame().PlacesOnHighScore(Minutes(minutes)));
        }

        [TestMethod]
        [DataRow(0, true)]
        [DataRow(1, false, DisplayName = "samma tid som första raden räcker inte")]
        [DataRow(2, false)]
        public void IsNewFirstPlace_MustBeatTheFirstRow(int minutes, bool expected)
        {
            WriteRows(ManyRows(Places));

            Assert.AreEqual(expected, StartGame().IsNewFirstPlace(Minutes(minutes)));
        }

        // Med för många rader i filen räcker det att slå den sista av dem, fast tiden sedan inte kommer med.
        [TestMethod]
        public void EightRowsInFile_TimeBetweenFifthAndEighth_PlacesButDropsOut()
        {
            WriteRows(ManyRows(8));
            var scores = StartGame();

            Assert.IsTrue(scores.PlacesOnHighScore(Minutes(7)));
            scores.PutOnHighScore(Row("NEW", 7));

            Assert.AreEqual("R1 R2 R3 R4 R5", Handles(scores));
        }

        // ── Lägga in och spara ───────────────────────────────────────────────

        [TestMethod]
        public void PutOnHighScore_SortsByTimeThenDateAndKeepsFive()
        {
            WriteRows(ManyRows(Places));
            var scores = StartGame();

            scores.PutOnHighScore(Row("LATE", 3, day: 20));
            scores.PutOnHighScore(Row("EARLY", 3, day: 1));

            Assert.AreEqual("R1 R2 EARLY R3 LATE", Handles(scores));
        }

        [TestMethod]
        public void PutOnHighScore_ReachesTheDiskOnlyWhenSaved()
        {
            WriteFile(SavedText);
            var scores = StartGame();

            scores.PutOnHighScore(Row("NEW", 1));
            AssertFileIs(SavedText);
            scores.Save();

            Assert.AreEqual("NEW ABC DEF Empty Empty", Handles(StartGame()));
        }

        [TestMethod]
        public void Save_WritesExactlyTheSameText()
        {
            WriteFile(SavedText);

            StartGame().Save();

            AssertFileIs(SavedText);
        }

        [TestMethod]
        public void Save_CutFile_KeepsTheCutText()
        {
            WriteFile(CutText);

            StartGame().Save();

            Assert.AreEqual(CutText, File.ReadAllText(_folder.HighScoreFile + ".trasig"));
        }

        [TestMethod]
        public void Reset_SavesFiveEmptyRowsWithTheFixedDateAtOnce()
        {
            WriteFile(SavedText);
            var scores = StartGame();

            scores.Reset();

            Assert.AreEqual("Empty Empty Empty Empty Empty", Handles(scores));
            AssertFileIs("[\n" + string.Join(",\n", Enumerable.Repeat(ClearedRow, Places)) + "\n]");
        }

        [TestMethod]
        public void GetList_IsTheListTheGameUses()
        {
            var scores = StartGame();

            Assert.AreSame(scores.GetList(), scores.GetList());
        }

        // ── Hjälpare ─────────────────────────────────────────────────────────

        private static TimeSpan Minutes(int minutes) => TimeSpan.FromMinutes(minutes);

        private static HighScoreObj Row(string handle, int minutes, int day = 10)
            => new() { Handle = handle, TimeSpan = Minutes(minutes), DateTime = new DateTime(2020, 1, day) };

        // R1 på en minut, R2 på två och så vidare.
        private static HighScoreObj[] ManyRows(int count)
            => Enumerable.Range(1, count).Select(number => Row("R" + number, number)).ToArray();

        private static string Handles(ScoreSystem scores) => string.Join(" ", scores.GetList().Select(row => row.Handle));

        private void WriteRows(params HighScoreObj[] rows) => WriteFile(System.Text.Json.JsonSerializer.Serialize(rows));
        private void WriteFile(string text)                => Write(_folder.HighScoreFile, text);

        private static void Write(string path, string text) => File.WriteAllBytes(path, TemporarySettingsFolder.ToBytes(text));

        private void AssertFileIs(string expected)
        {
            byte[] actual = File.ReadAllBytes(_folder.HighScoreFile);
            Assert.AreEqual(expected.ReplaceLineEndings(), Encoding.UTF8.GetString(actual));
            CollectionAssert.AreEqual(TemporarySettingsFolder.ToBytes(expected), actual);
        }

        private static void AssertEmptyRowsDatedNow(IEnumerable<HighScoreObj> rows, DateTime before)
        {
            foreach (var row in rows)
            {
                Assert.AreEqual(Empty, row.Handle);
                Assert.AreEqual(EmptyTime, row.TimeSpan);
                Assert.AreEqual(0, row.Percent);
                Assert.IsTrue(row.DateTime >= before && row.DateTime <= DateTime.Now, $"Datumet är {row.DateTime:O}");
            }
        }
    }
}
