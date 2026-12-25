#nullable enable
namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Bestämmer ordningen på editorns musik: huvudspåret två gånger, mellanspåret en gång,
    /// sedan om från början.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Ren domänlogik
    ///
    /// MOTIVERING:
    /// Ordningen är bara ett index i ett fast mönster. För sig själv går den att testa utan ljud,
    /// och EditorMusic behöver bara fråga vilket spår som gäller nu och vilket som är nästa.
    ///
    /// ANVÄNDNING:
    /// EditorMusic äger en instans. Reset och sedan Current när musiken startar, Advance när ett spår
    /// har tagit slut. Klassen vet inget om uppspelning, volym eller om ljudet är av.
    /// </remarks>
    public sealed class EditorMusicSequencer
    {
        private readonly string[] _pattern;
        private int _index;

        /// <param name="mainTrack">Huvudspåret som spelas två gånger i rad.</param>
        /// <param name="middleTrack">Mellanspåret som spelas en gång efter de två.</param>
        public EditorMusicSequencer(string mainTrack, string middleTrack)
        {
            _pattern = new[] { mainTrack, mainTrack, middleTrack };
        }

        /// <summary>Spåret som ska spelas just nu.</summary>
        public string Current => _pattern[_index];

        /// <summary>Börjar om från huvudspårets första spelning.</summary>
        public void Reset() => _index = 0;

        /// <summary>Stegar fram till nästa spår i mönstret och returnerar det.</summary>
        public string Advance()
        {
            _index = (_index + 1) % _pattern.Length;
            return _pattern[_index];
        }
    }
}
