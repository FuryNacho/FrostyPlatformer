#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FrostyPlatformer.Engine.MonoGame;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using Microsoft.Xna.Framework.Audio;

namespace PlayTest
{
    /// <summary>
    /// Ersätter spelets ljudsystem under en körning. Inget låter, men varje start, stopp och paus skrivs till
    /// sound.csv med bildens nummer. Korta ljud tar slut efter sin längd i spelets tid, inte i verklig tid,
    /// så att samma manus alltid ger samma rader. Ett stopp av något som redan är tyst hörs inte och skrivs inte.
    /// </summary>
    internal sealed class SoundLog : IAudioSystem, IDisposable
    {
        private readonly StreamWriter _file;
        private readonly Dictionary<string, (bool Looped, double Seconds)> _sounds;
        private readonly Dictionary<string, double> _playing = new();   // ljud -> sekunder kvar
        private readonly Dictionary<string, double> _paused  = new();
        private readonly Dictionary<string, int>    _starts  = new();
        private readonly List<string> _events = new();

        public SoundLog(string path, MonoGameAudioSystem real)
        {
            _file = new StreamWriter(path);
            _file.WriteLine("frame,sounds");

            // Längd och loop hämtas från spelets egna registreringar, så att de inte behöver skrivas här också.
            var instances = (Dictionary<string, SoundEffectInstance>)PrivateField(real, "_instances");
            var effects   = (Dictionary<string, SoundEffect>)PrivateField(real, "_effects");
            _sounds = effects.ToDictionary(e => e.Key, e => (instances[e.Key].IsLooped, e.Value.Duration.TotalSeconds));
        }

        /// <summary>Byter ljudsystem i GameServices. Egenskapen har ingen set, därför skrivs fältet bakom den.</summary>
        public static SoundLog Install(GameServices services, string path)
        {
            var log = new SoundLog(path, (MonoGameAudioSystem)services.Audio);
            Field(typeof(GameServices), $"<{nameof(GameServices.Audio)}>k__BackingField").SetValue(services, log);
            return log;
        }

        private static object PrivateField(object owner, string name) => Field(owner.GetType(), name).GetValue(owner)!;

        private static FieldInfo Field(Type type, string name)
            => type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)
               ?? throw new MissingFieldException($"{type.Name}.{name} har bytt namn. Ändra i SoundLog.cs.");

        /// <summary>Hur många gånger ett ljud har startat. Namnet är det i SoundRef, till exempel ActSting1.</summary>
        public int Starts(string name)
        {
            var field = typeof(SoundRef).GetField(name) ?? throw new FormatException($"Okänt ljud: {name}");
            return _starts.GetValueOrDefault((string)field.GetValue(null)!);
        }

        /// <summary>Skriver bildens händelser och låter tiden gå för ljuden som spelas.</summary>
        public void EndFrame(int frame, double seconds)
        {
            if (_events.Count > 0) _file.WriteLine($"{frame},{string.Join("; ", _events)}");
            _events.Clear();
            foreach (string sound in _playing.Keys.Where(s => !_sounds[s].Looped).ToList())
                if ((_playing[sound] -= seconds) <= 0) _playing.Remove(sound);
        }

        public void Play(string sound)
        {
            if (!_sounds.TryGetValue(sound, out var info)) { _events.Add("SAKNAS " + sound); return; }
            if (_playing.ContainsKey(sound))               { _events.Add("spelas redan " + sound); return; }

            bool resumed = _paused.Remove(sound, out double left);
            _playing[sound] = resumed ? left : info.Seconds;
            _events.Add((resumed ? "fortsätt " : "start ") + sound);
            if (!resumed) _starts[sound] = _starts.GetValueOrDefault(sound) + 1;
        }

        public void Stop(string sound)
        {
            if (_playing.Remove(sound) | _paused.Remove(sound)) _events.Add("stopp " + sound);
        }

        public void Pause(string sound)
        {
            if (!_playing.Remove(sound, out double left)) return;
            _paused[sound] = left;
            _events.Add("paus " + sound);
        }

        public void StopAll()
        {
            foreach (string sound in _playing.Keys.Concat(_paused.Keys).Order(StringComparer.Ordinal).ToList()) Stop(sound);
        }

        public void PauseAll()
        {
            foreach (string sound in _playing.Keys.Order(StringComparer.Ordinal).ToList()) Pause(sound);
        }

        public bool IsPlaying(string sound) => _playing.ContainsKey(sound);
        public void Mute()    => _events.Add("ljud av");
        public void UnMute()  => _events.Add("ljud på");
        public void CleanUp() => _events.Add("städa");
        public void Dispose() => _file.Dispose();
    }
}
