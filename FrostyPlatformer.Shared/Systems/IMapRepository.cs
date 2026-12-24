#nullable enable
using FrostyPlatformer.Models;
using System.Collections.Generic;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Dataåtkomst för kartfiler — laddar JSON-kartdata från disk.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Repository
    ///
    /// MOTIVERING:
    /// Den som behöver en karta ska inte veta att den ligger i en fil. Koden kan därför
    /// testas utan disk.
    ///
    /// ANVÄNDNING:
    /// Program.LoadContent skapar en TiledMapRepository för spelets banor och en för egna banor.
    /// States når dem genom GameServices. I tester används FakeMapRepository med förifyllda kartposter.
    /// </remarks>
    public interface IMapRepository
    {
        /// <summary>
        /// Laddar kartdata för angiven kart-ID. Returnerar null om kartan inte finns.
        /// </summary>
        LevelObj? Load(string mapId);

        /// <summary>
        /// Returnerar de kart-ID:n som repositoryt känner till.
        /// </summary>
        IEnumerable<string> GetAvailableMapIds();

        /// <summary>
        /// Sparar en karta till disk under angiven kart-ID.
        /// Skapar nödvändiga mappar om de inte finns.
        /// </summary>
        void Save(string mapId, LevelObj level);

        /// <summary>
        /// Tar bort kartan med angiven kart-ID. Gör inget om kartan inte finns.
        /// </summary>
        void Delete(string mapId);
    }
}
