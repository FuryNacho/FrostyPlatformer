#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using Microsoft.Xna.Framework.Audio;
using FrostyPlatformer.Core;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.Engine.MonoGame
{
    /// <summary>
    /// MonoGame-implementationen av IAudioSystem. Läser wav- och ogg-filer när spelet startar
    /// och spelar dem med SoundEffectInstance.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Adapter (Null Object för ljud som inte finns)
    ///
    /// MOTIVERING:
    /// Spelkoden beror på IAudioSystem och känner inte till MonoGame. Ett okänt ljud är tyst i stället
    /// för att krascha spelet.
    ///
    /// WAV OCH OGG:
    /// En wav laddas direkt i RegisterSound. En ogg måste avkodas, vilket tar för lång tid vid start, så
    /// det sköter <see cref="MusicLoader{TSound}"/> i bakgrunden. Tills låten är klar är det den som svarar
    /// på Play, Pause, Stop och IsPlaying. Därefter är låten ett vanligt SoundEffect, precis som en wav.
    ///
    /// MUTE:
    /// Mute() sätter volymen till 0 per ljud och inte globalt, så att editorns musik kan vara på fast
    /// spelets ljud är av. Ljuden spelar vidare tyst och hörs igen från samma ställe efter UnMute().
    ///
    /// ANVÄNDNING:
    /// Program.LoadContent skapar den, anropar RegisterSound() för varje ljud och sedan LoadMusic().
    /// Registrera wav-ljuden först: det första startar ljudkortet, och det ska ske på huvudtråden.
    /// Program anropar Update() varje bild och CleanUp() när spelet avslutas.
    /// </remarks>
    public class MonoGameAudioSystem : IAudioSystem
    {
        /// <summary>Det som angavs vid registreringen. Editorns musik följer inte spelets Mute()/UnMute().</summary>
        private sealed record Registration(string FilePath, bool IsLooped, float Volume, bool IsEditorMusic);

        private readonly Dictionary<string, Registration>        _registered = new();
        // SoundEffect-instansen måste hållas vid liv så länge SoundEffectInstance används.
        private readonly Dictionary<string, SoundEffect>         _effects    = new();
        private readonly Dictionary<string, SoundEffectInstance> _instances  = new();
        private readonly MusicLoader<SoundEffect>                _music      = new(DecodeMusic);
        private readonly Action<string>                          _log;

        private bool _gameMuted;

        /// <param name="log">Får veta om en låt inte går att avkoda.</param>
        public MonoGameAudioSystem(Action<string> log) => _log = log;

        /// <summary>
        /// Registrerar ett ljud under ett referensnamn. En wav laddas genast, en ogg efter LoadMusic().
        /// </summary>
        /// <param name="soundRef">Referensnamn, samma sträng som SoundRef.*-konstanterna.</param>
        /// <param name="filePath">Absolut sökväg till filen.</param>
        /// <param name="isLooped">True för musik som ska börja om automatiskt.</param>
        /// <param name="volume">Bas-volym 0..1.</param>
        /// <param name="isEditorMusic">True för editorns musik, som inte tystas av spelets Mute().</param>
        public void RegisterSound(string soundRef, string filePath, bool isLooped = false,
                                  float volume = 1f, bool isEditorMusic = false)
        {
            _registered[soundRef] = new Registration(filePath, isLooped, volume, isEditorMusic);
            if (MusicFile.IsOgg(filePath))
            {
                _music.Add(soundRef, filePath);
                return;
            }
            using var stream = File.OpenRead(filePath);
            AddEffect(soundRef, SoundEffect.FromStream(stream));
        }

        /// <summary>Börjar avkoda alla registrerade ogg-filer i bakgrunden, i den ordning de registrerades.</summary>
        public void LoadMusic() => _music.Start();

        /// <summary>Tar emot låtar som blivit klara och startar dem som spelet väntar på. Anropas varje bild.</summary>
        public void Update()
        {
            while (_music.TryTakeFinished(out var music))
            {
                if (music.Sound == null)
                {
                    _log($"Låten {music.SoundRef} går inte att spela: {music.Error}");
                    continue;
                }
                AddEffect(music.SoundRef, music.Sound);
                if (music.ShouldPlay) Play(music.SoundRef);
            }
        }

        /// <summary>
        /// För Tools/PlayTest: loop och längd för alla registrerade ljud. En ogg läses från filen,
        /// så svaret är detsamma vare sig den är avkodad eller inte.
        /// </summary>
        internal Dictionary<string, (bool Looped, double Seconds)> DescribeSounds()
            => _registered.ToDictionary(sound => sound.Key, sound => (sound.Value.IsLooped,
                (MusicFile.IsOgg(sound.Value.FilePath) ? OggFile.ReadDuration(sound.Value.FilePath)
                                                       : _effects[sound.Key].Duration).TotalSeconds));

        // Körs på bakgrundstråden. Även SoundEffect skapas där: att kopiera en hel låt till OpenAL skulle ge ett hack i bilden.
        private static SoundEffect DecodeMusic(string filePath, CancellationToken cancel)
        {
            PcmSound pcm = OggFile.Decode(filePath, cancel);
            return new SoundEffect(pcm.Data, pcm.SampleRate, (AudioChannels)pcm.Channels);
        }

        private void AddEffect(string soundRef, SoundEffect effect)
        {
            var instance = effect.CreateInstance();
            instance.IsLooped    = _registered[soundRef].IsLooped;
            instance.Volume      = EffectiveVolume(soundRef);
            _effects[soundRef]   = effect;
            _instances[soundRef] = instance;
        }

        // Effektiv volym givet nuvarande mute-läge: spelljud tystas av _gameMuted,
        // editor-musik påverkas aldrig.
        private float EffectiveVolume(string soundRef)
            => _gameMuted && !_registered[soundRef].IsEditorMusic ? 0f : _registered[soundRef].Volume;

        /// <inheritdoc/>
        /// <remarks>
        /// Om ljudet redan spelas (SoundState.Playing) görs ingenting,
        /// i linje med IAudioSystem-kontraktet.
        /// </remarks>
        public void Play(string soundRef)
        {
            _music.Play(soundRef);
            if (!_instances.TryGetValue(soundRef, out var inst)) return;
            if (inst.State == SoundState.Playing) return;
            inst.Volume = EffectiveVolume(soundRef);
            inst.Play();
        }

        /// <inheritdoc/>
        public void Stop(string soundRef)
        {
            _music.Stop(soundRef);
            if (_instances.TryGetValue(soundRef, out var inst))
                inst.Stop();
        }

        /// <inheritdoc/>
        public void StopAll()
        {
            _music.StopAll();
            foreach (var inst in _instances.Values)
                inst.Stop();
        }

        /// <inheritdoc/>
        public void Pause(string soundRef)
        {
            _music.Pause(soundRef);
            if (_instances.TryGetValue(soundRef, out var inst))
                inst.Pause();
        }

        /// <inheritdoc/>
        public void PauseAll()
        {
            _music.PauseAll();
            foreach (var inst in _instances.Values)
                inst.Pause();
        }

        /// <inheritdoc/>
        public bool IsPlaying(string soundRef)
            => _music.IsPlaying(soundRef) ||
               (_instances.TryGetValue(soundRef, out var inst) && inst.State == SoundState.Playing);

        /// <inheritdoc/>
        /// <remarks>
        /// Tystar spelljudet per-instans (inte via global MasterVolume) så att
        /// editor-musiken kan vara på/av oberoende av spelljudet. Editor-musik
        /// undantas helt. Befintliga instanser pausas inte.
        /// </remarks>
        public void Mute()
        {
            _gameMuted = true;
            UpdateVolumes();
        }

        /// <inheritdoc/>
        public void UnMute()
        {
            _gameMuted = false;
            UpdateVolumes();
        }

        private void UpdateVolumes()
        {
            foreach (var (soundRef, inst) in _instances)
                inst.Volume = EffectiveVolume(soundRef);
        }

        /// <inheritdoc/>
        /// <remarks>Avbryter avkodning som pågår. Går att anropa flera gånger.</remarks>
        public void CleanUp()
        {
            _music.Dispose();
            foreach (var inst in _instances.Values) inst.Dispose();
            foreach (var eff  in _effects.Values)   eff.Dispose();
            _instances.Clear();
            _effects.Clear();
        }
    }
}
