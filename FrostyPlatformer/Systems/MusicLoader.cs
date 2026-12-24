#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Laddar låtar i bakgrunden, en i taget, och minns vad spelet vill göra med dem tills de är klara.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Producent/konsument med en enda bakgrundstråd.
    ///
    /// MOTIVERING:
    /// Att avkoda musiken tar flera sekunder. Görs det vid start får spelaren vänta på första bilden.
    /// En låt som inte är klar beter sig utåt som om den spelades: IsPlaying svarar ja, och paus och stopp
    /// räknas. Då behöver inget state veta att låten fortfarande laddas.
    /// Klassen vet inte vad ett ljud är, så reglerna går att testa utan ljudkort.
    ///
    /// ANVÄNDNING:
    /// Add() för varje låt, i den ordning de ska laddas, och sedan Start(). Hämta färdiga låtar med
    /// TryTakeFinished() varje bild. En hämtad låt är glömd här. Dispose() avbryter det som pågår.
    /// Allt utom själva laddningen anropas från spelets huvudtråd.
    /// </remarks>
    internal sealed class MusicLoader<TSound> : IDisposable where TSound : class, IDisposable
    {
        // Avkodaren kan avbrytas ofta. Taket finns för att en trasig fil aldrig ska kunna hänga avslutet.
        private static readonly TimeSpan LongestWaitAtExit = TimeSpan.FromSeconds(2);

        private enum Wish { Silent, Playing, Paused }

        /// <summary>En låt som är klar. Sound är null om den inte gick att ladda, och då säger Error varför.</summary>
        public sealed record Finished(string SoundRef, TSound? Sound, Exception? Error, bool ShouldPlay = false);

        private readonly Func<string, CancellationToken, TSound> _load;
        private readonly Dictionary<string, Wish>    _wishes   = new();   // låtar som inte är hämtade än
        private readonly List<(string SoundRef, string Path)> _waiting = new();   // delas med tråden, lås före användning
        private readonly ConcurrentQueue<Finished>   _finished = new();
        private readonly CancellationTokenSource     _cancel   = new();
        private Thread? _thread;

        /// <param name="load">Gör en fil till ett ljud. Körs på bakgrundstråden.</param>
        public MusicLoader(Func<string, CancellationToken, TSound> load) => _load = load;

        public void Add(string soundRef, string path)
        {
            _wishes[soundRef] = Wish.Silent;
            lock (_waiting) _waiting.Add((soundRef, path));
        }

        public void Start()
        {
            _thread = new Thread(LoadAll) { Name = "Musik", IsBackground = true, Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }

        /// <summary>Sant tills låten har hämtats med TryTakeFinished.</summary>
        public bool IsLoading(string soundRef) => _wishes.ContainsKey(soundRef);

        public bool IsPlaying(string soundRef) => _wishes.TryGetValue(soundRef, out var wish) && wish == Wish.Playing;

        /// <summary>Låten startar när den är klar, och laddas före de andra som väntar.</summary>
        public void Play(string soundRef)
        {
            if (!IsLoading(soundRef)) return;
            _wishes[soundRef] = Wish.Playing;
            MoveFirst(soundRef);
        }

        /// <summary>Gör ingenting om låten inte skulle ha spelats, precis som för ett laddat ljud.</summary>
        public void Pause(string soundRef)
        {
            if (IsPlaying(soundRef)) _wishes[soundRef] = Wish.Paused;
        }

        public void PauseAll()
        {
            foreach (string soundRef in _wishes.Keys.ToList()) Pause(soundRef);
        }

        public void Stop(string soundRef)
        {
            if (IsLoading(soundRef)) _wishes[soundRef] = Wish.Silent;
        }

        public void StopAll()
        {
            foreach (string soundRef in _wishes.Keys.ToList()) Stop(soundRef);
        }

        /// <summary>Lämnar nästa färdiga låt, om det finns någon. Väntar aldrig.</summary>
        public bool TryTakeFinished([NotNullWhen(true)] out Finished? music)
        {
            if (!_finished.TryDequeue(out music)) return false;
            music = music with { ShouldPlay = IsPlaying(music.SoundRef) };
            _wishes.Remove(music.SoundRef);
            return true;
        }

        /// <summary>Avbryter laddningen, väntar in tråden och kastar låtar som ingen hann hämta.</summary>
        public void Dispose()
        {
            _cancel.Cancel();
            _thread?.Join(LongestWaitAtExit);
            while (_finished.TryDequeue(out var music)) music.Sound?.Dispose();
            _wishes.Clear();
        }

        private void MoveFirst(string soundRef)
        {
            lock (_waiting)
            {
                int index = _waiting.FindIndex(music => music.SoundRef == soundRef);
                if (index <= 0) return;   // redan först, eller redan påbörjad
                var music = _waiting[index];
                _waiting.RemoveAt(index);
                _waiting.Insert(0, music);
            }
        }

        // ── Bakgrundstråden ──────────────────────────────────────────────────

        private void LoadAll()
        {
            while (!_cancel.IsCancellationRequested && TryTakeNext(out string soundRef, out string path))
            {
                try
                {
                    _finished.Enqueue(new Finished(soundRef, _load(path, _cancel.Token), null));
                }
                catch (Exception ex)
                {
                    // Vad som än är fel med filen ska spelet gå vidare utan låten. Ett avbrott hamnar också här,
                    // men då är det ingen som läser svaret.
                    _finished.Enqueue(new Finished(soundRef, null, ex));
                }
                // Den avkodade låten är upp till 34 MB och behövs inte när ljudet är skapat. Utan den här raden
                // låg sådana kvar (45 MB mer minne än med wav). Städningen sker i bakgrunden och stoppar inte bilden.
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: false);
            }
        }

        private bool TryTakeNext(out string soundRef, out string path)
        {
            lock (_waiting)
            {
                (soundRef, path) = _waiting.Count > 0 ? _waiting[0] : ("", "");
                if (_waiting.Count == 0) return false;
                _waiting.RemoveAt(0);
                return true;
            }
        }
    }
}
