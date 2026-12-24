#nullable enable
namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Abstraherar ljud-uppspelning och tillåter states att spela ljud utan att
    /// känna till spelmotorn.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Dependency Inversion (Interface Segregation)
    ///
    /// MOTIVERING:
    /// States behöver spela ljud, men ska gå att testa utan ljudkort. Testerna använder
    /// FakeAudioSystem i stället för MonoGameAudioSystem.
    ///
    /// ANVÄNDNING:
    /// Program.LoadContent skapar en MonoGameAudioSystem. States når den genom GameServices.Audio
    /// och anropar till exempel _services.Audio.Play(SoundRef.Jump).
    /// </remarks>
    public interface IAudioSystem
    {
        /// <summary>Startar uppspelning av ett ljud. Gör ingenting om ljudet redan spelas.</summary>
        void Play(string soundRef);

        /// <summary>Stoppar ett specifikt ljud.</summary>
        void Stop(string soundRef);

        /// <summary>Stoppar alla ljud.</summary>
        void StopAll();

        /// <summary>Pausar ett specifikt ljud.</summary>
        void Pause(string soundRef);

        /// <summary>Pausar alla ljud.</summary>
        void PauseAll();

        /// <summary>Returnerar true om ett specifikt ljud spelas just nu.</summary>
        bool IsPlaying(string soundRef);

        /// <summary>Frigör alla ljud-resurser. Anropas när applikationen avslutas.</summary>
        void CleanUp();

        /// <summary>Dämpar alla ljud. Påverkar inte uppspelningsläget — ljuden återupptas vid UnMute.</summary>
        void Mute();

        /// <summary>Återaktiverar ljudet efter Mute.</summary>
        void UnMute();
    }
}
