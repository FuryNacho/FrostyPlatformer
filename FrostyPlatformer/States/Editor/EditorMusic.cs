#nullable enable
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Editorns musik: startar när en bana redigeras, byter låt, och tystnar vid provspel, utgång och Sound Off.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: State Machine (stoppad, spelar, pausad)
    ///
    /// MOTIVERING:
    /// Ljudsystemet vet bara om en låt spelas. Skillnaden mellan pausad och stoppad måste minnas här,
    /// för efter provspel ska samma låt fortsätta, men efter Sound Off börjar mönstret om.
    ///
    /// ANVÄNDNING:
    /// EditorState anropar Update varje bild som en bana redigeras, men inte när listan eller dialogen är öppen.
    /// </remarks>
    internal sealed class EditorMusic
    {
        private enum State { Stopped, Playing, Paused }

        private readonly IAudioSystem     _audio;
        private readonly ISettingsService _settings;
        private readonly EditorMusicSequencer _tracks = new(SoundRef.EditorMusicMain, SoundRef.EditorMusicMiddle);
        private State _state = State.Stopped;

        public EditorMusic(IAudioSystem audio, ISettingsService settings)
        {
            _audio    = audio;
            _settings = settings;
        }

        /// <summary>Användarens val, sparat i inställningarna.</summary>
        public bool IsOn => _settings.EditorAudioOn;

        /// <summary>Slår på eller av och sparar valet. Musiken följer efter i nästa Update.</summary>
        public void Toggle()
        {
            _settings.EditorAudioOn = !_settings.EditorAudioOn;
            _settings.Save();
        }

        public void Update()
        {
            if (!IsOn)
            {
                Stop();
                return;
            }

            switch (_state)
            {
                case State.Stopped:
                    _tracks.Reset();
                    _audio.Play(_tracks.Current);
                    _state = State.Playing;
                    break;

                case State.Paused:
                    _audio.Play(_tracks.Current);   // en pausad låt fortsätter där den var
                    _state = State.Playing;
                    break;

                case State.Playing:
                    if (!_audio.IsPlaying(_tracks.Current)) _audio.Play(_tracks.Advance());
                    break;
            }
        }

        /// <summary>Pausar så att banans egen musik hörs ostört. Nästa Update fortsätter.</summary>
        public void Pause()
        {
            if (_state != State.Playing) return;
            _audio.Pause(_tracks.Current);
            _state = State.Paused;
        }

        public void Stop()
        {
            if (_state == State.Stopped) return;
            _audio.Stop(_tracks.Current);
            _state = State.Stopped;
        }
    }
}
