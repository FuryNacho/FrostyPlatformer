#nullable enable
namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Spelets kommandokö. Det som läggs i kön körs i början av en senare bild.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Dependency Inversion
    ///
    /// MOTIVERING:
    /// Banorna behöver byta karta och states behöver köra kön, men ingen av dem behöver veta
    /// hur det går till. Testerna kan därför använda FakeScriptSystem, utan spelmotor.
    ///
    /// ANVÄNDNING:
    /// Program.Initialize skapar en ScriptSystem. Banorna får den i konstruktorn och states når
    /// den genom GameServices.Script.
    /// </remarks>
    public interface IScriptSystem
    {
        /// <summary>
        /// Byter karta vid nästa Tick, om inget annat ligger före i kön.
        /// </summary>
        /// <param name="x">Hjältens ruta på den nya kartan.</param>
        /// <param name="y">Hjältens ruta på den nya kartan.</param>
        void QueueMapChange(string mapName, float x, float y);

        /// <summary>
        /// Kör nästa steg i kön: antingen körs det första kommandot, eller så tas det bort om det är klart.
        /// Ska anropas en gång per logiksteg.
        /// </summary>
        void Tick();

        /// <summary>
        /// Markerar det första kommandot i kön som klart så att kön kan gå vidare.
        /// Anropas av GameplayState när spelaren avfärdar en dialogruta.
        /// </summary>
        void CompleteCurrentCommand();
    }
}
