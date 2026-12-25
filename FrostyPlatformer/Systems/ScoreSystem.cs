#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Äger topplistan, och läser och sparar den i highscore.json.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Repository
    ///
    /// MOTIVERING:
    /// Topplistan och reglerna för den finns bara här: hur den sorteras, hur många rader den har
    /// och hur en tom rad ser ut.
    ///
    /// ANVÄNDNING:
    /// Skapas en gång i Program.LoadContent, efter SettingsService, så att loggen är på om spelaren vill det.
    /// </remarks>
    public class ScoreSystem : IScoreSystem
    {
        private const int    Places      = 5;
        private const string EmptyHandle = "Empty";
        private static readonly TimeSpan EmptyTime   = new(7, 23, 59, 59);   // sämre än alla riktiga tider
        private static readonly DateTime ClearedDate = new(2020, 7, 28);

        private readonly ReadWrite _readWrite;
        private List<HighScoreObj> _list;

        /// <summary>
        /// Läser highscore.json och fyller på med tomma rader upp till fem. Har filen fler rader är alla
        /// kvar tills en ny läggs in.
        /// </summary>
        public ScoreSystem(ReadWrite readWrite)
        {
            _readWrite = readWrite;
            var saved = _readWrite.ReadJson<List<HighScoreObj>>(DataFile.Folder, DataFile.HighScore, FileExt.Json)
                        ?? new List<HighScoreObj>();
            Repair(saved);
            while (saved.Count < Places) saved.Add(EmptyRow(DateTime.Now));
            _list = Sorted(saved).ToList();
        }

        /// <inheritdoc/>
        public bool PlacesOnHighScore(TimeSpan time) => _list.Any(row => row.TimeSpan > time);

        /// <inheritdoc/>
        public bool IsNewFirstPlace(TimeSpan time) => _list[0].TimeSpan > time;

        /// <inheritdoc/>
        public void PutOnHighScore(HighScoreObj entry) => _list = Sorted(_list.Append(entry)).Take(Places).ToList();

        /// <inheritdoc/>
        public void Save() => _readWrite.WriteJson(DataFile.Folder, DataFile.HighScore, FileExt.Json, _list);

        /// <inheritdoc/>
        public List<HighScoreObj> GetList() => _list;

        /// <inheritdoc/>
        public void Reset()
        {
            _list = Enumerable.Range(0, Places).Select(_ => EmptyRow(ClearedDate)).ToList();
            Save();
        }

        // En rad som är null hoppas över. Saknas bara namnet är raden kvar, så att tiden inte försvinner.
        private static void Repair(List<HighScoreObj> rows)
        {
            rows.RemoveAll(row => row is null);
            foreach (var row in rows) row.Handle ??= "";
        }

        private static IEnumerable<HighScoreObj> Sorted(IEnumerable<HighScoreObj> rows)
            => rows.OrderBy(row => row.TimeSpan).ThenBy(row => row.DateTime);

        private static HighScoreObj EmptyRow(DateTime date)
            => new() { DateTime = date, Handle = EmptyHandle, TimeSpan = EmptyTime };
    }
}
