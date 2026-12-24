#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Systems;

namespace UnitTest
{
    /// <summary>Vad som händer med Play, Pause och Stop innan en låt är laddad, och i vilken ordning låtarna laddas.</summary>
    [TestClass]
    public class MusicLoaderTests
    {
        private const string World = "world", Level = "level", Boss = "boss", Editor = "editor";
        private static readonly TimeSpan LongTime = TimeSpan.FromSeconds(10);   // bara om något hänger

        private sealed class FakeSound : IDisposable
        {
            public bool Disposed { get; private set; }
            public void Dispose() => Disposed = true;
        }

        // ── Det spelet vill, innan låten är klar ─────────────────────────────

        [TestMethod]
        [DataRow("", false)]
        [DataRow("play", true)]
        [DataRow("play pause", false)]
        [DataRow("play pauseall", false)]
        [DataRow("play stop", false)]
        [DataRow("play stopall", false)]
        [DataRow("pause", false)]
        [DataRow("play pause play", true)]
        [DataRow("play stop pause", false)]
        [DataRow("play pause stop play", true)]
        [DataRow("play play", true)]
        public void WaitingSong_BehavesLikeALoadedOne(string calls, bool plays)
        {
            using var music = new MusicLoader<FakeSound>((_, _) => new FakeSound());
            music.Add(World, World);

            foreach (string call in calls.Split(' ')) Do(music, call);

            Assert.AreEqual(plays, music.IsPlaying(World), "före");
            music.Start();
            Assert.AreEqual(plays, Take(music).ShouldPlay, "när låten är klar");
        }

        private static void Do(MusicLoader<FakeSound> music, string call)
        {
            switch (call)
            {
                case "play":     music.Play(World);  break;
                case "pause":    music.Pause(World); break;
                case "pauseall": music.PauseAll();   break;
                case "stop":     music.Stop(World);  break;
                case "stopall":  music.StopAll();    break;
            }
        }

        [TestMethod]
        public void TakenSong_IsForgotten()
        {
            using var music = new MusicLoader<FakeSound>((_, _) => new FakeSound());
            music.Add(World, World);
            music.Play(World);
            music.Start();
            Take(music);

            music.Play(World);

            Assert.IsFalse(music.IsLoading(World));
            Assert.IsFalse(music.IsPlaying(World));
            Assert.IsFalse(music.TryTakeFinished(out _));
        }

        [TestMethod]
        public void UnknownSong_IsSilent()
        {
            using var music = new MusicLoader<FakeSound>((_, _) => new FakeSound());

            music.Play(World);
            music.Pause(World);
            music.Stop(World);

            Assert.IsFalse(music.IsPlaying(World));
        }

        // ── Ordningen ────────────────────────────────────────────────────────

        [TestMethod]
        public void Songs_AreLoadedInTheOrderTheyWereAdded()
            => CollectionAssert.AreEqual(new[] { World, Level, Boss, Editor }, LoadOrder(_ => { }));

        [TestMethod]
        public void RequestedSong_IsLoadedFirst()
            => CollectionAssert.AreEqual(new[] { Boss, World, Level, Editor }, LoadOrder(music => music.Play(Boss)));

        [TestMethod]
        public void LatestRequest_IsLoadedFirst()
            => CollectionAssert.AreEqual(new[] { Editor, Boss, World, Level },
                LoadOrder(music => { music.Play(Boss); music.Play(Editor); }));

        [TestMethod]
        public void RequestWhileAnotherSongLoads_IsNext()
        {
            using var started = new ManualResetEventSlim();
            using var goOn    = new ManualResetEventSlim();
            using var music   = new MusicLoader<FakeSound>((path, _) =>
            {
                if (path == World) { started.Set(); goOn.Wait(LongTime); }
                return new FakeSound();
            });
            foreach (string song in new[] { World, Level, Boss }) music.Add(song, song);
            music.Start();
            Assert.IsTrue(started.Wait(LongTime));

            music.Play(Boss);
            goOn.Set();

            CollectionAssert.AreEqual(new[] { World, Boss, Level }, new[] { Take(music), Take(music), Take(music) }.Select(m => m.SoundRef).ToArray());
        }

        private static string[] LoadOrder(Action<MusicLoader<FakeSound>> beforeStart)
        {
            var paths = new ConcurrentQueue<string>();
            using var music = new MusicLoader<FakeSound>((path, _) => { paths.Enqueue(path); return new FakeSound(); });
            string[] songs = { World, Level, Boss, Editor };
            foreach (string song in songs) music.Add(song, song);
            beforeStart(music);
            music.Start();
            foreach (string _ in songs) Take(music);
            return paths.ToArray();
        }

        // ── Fel och avbrott ──────────────────────────────────────────────────

        [TestMethod]
        public void BrokenSong_IsSilent_AndTheNextOneStillLoads()
        {
            using var music = new MusicLoader<FakeSound>((path, _) => path == World ? throw new InvalidDataException("trasig") : new FakeSound());
            music.Add(World, World);
            music.Add(Level, Level);
            music.Play(World);
            music.Start();

            var broken = Take(music);

            Assert.IsNull(broken.Sound);
            Assert.IsInstanceOfType<InvalidDataException>(broken.Error);
            Assert.IsFalse(music.IsPlaying(World));
            Assert.IsNotNull(Take(music).Sound);
        }

        [TestMethod]
        public void Dispose_StopsTheSongThatIsLoading_AndSkipsTheRest()
        {
            var loaded = new ConcurrentQueue<string>();
            using var started = new ManualResetEventSlim();
            var music = new MusicLoader<FakeSound>((path, cancel) =>
            {
                loaded.Enqueue(path);
                started.Set();
                Assert.IsTrue(cancel.WaitHandle.WaitOne(LongTime));
                cancel.ThrowIfCancellationRequested();
                return new FakeSound();
            });
            music.Add(World, World);
            music.Add(Level, Level);
            music.Play(World);
            music.Start();
            Assert.IsTrue(started.Wait(LongTime));

            music.Dispose();

            CollectionAssert.AreEqual(new[] { World }, loaded.ToArray());
            Assert.IsFalse(music.IsPlaying(World));
            Assert.IsFalse(music.TryTakeFinished(out _));
        }

        [TestMethod]
        public void Dispose_FreesSongsNobodyTook()
        {
            var sounds = new ConcurrentQueue<FakeSound>();
            using var last = new ManualResetEventSlim();
            var music = new MusicLoader<FakeSound>((path, _) =>
            {
                if (path == Level) last.Set();
                sounds.Enqueue(new FakeSound());
                return sounds.Last();
            });
            music.Add(World, World);
            music.Add(Level, Level);
            music.Start();
            Assert.IsTrue(last.Wait(LongTime));

            music.Dispose();
            music.Dispose();   // CleanUp anropas två gånger när spelet avslutas

            Assert.AreEqual(2, sounds.Count);
            Assert.IsTrue(sounds.All(sound => sound.Disposed));
        }

        [TestMethod]
        public void Dispose_BeforeStart_IsAllowed()
        {
            var music = new MusicLoader<FakeSound>((_, _) => new FakeSound());
            music.Add(World, World);

            music.Dispose();
        }

        // Färdiga låtar hämtas utan att vänta, precis som i spelet, så här frågar testet tills en kommer.
        private static MusicLoader<FakeSound>.Finished Take(MusicLoader<FakeSound> music)
        {
            MusicLoader<FakeSound>.Finished? finished = null;
            Assert.IsTrue(SpinWait.SpinUntil(() => music.TryTakeFinished(out finished), LongTime), "Ingen låt blev klar.");
            return finished!;
        }
    }
}
