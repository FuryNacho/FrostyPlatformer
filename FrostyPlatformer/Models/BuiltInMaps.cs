#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.Models
{
    /// <summary>
    /// Världskartan och spelets inbyggda banor, färdiga att spela.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Registry
    ///
    /// MOTIVERING:
    /// Alla banor byggs när spelet startar, så en trasig banfil märks direkt. Varje bana ligger under
    /// sitt eget namn, så den kan inte hamna under ett annat av misstag.
    ///
    /// ANVÄNDNING:
    /// Skapas en gång i Program.Initialize, efter GameAssets. Program.ChangeMap hämtar banor härifrån.
    /// Samma banobjekt används varje gång, men banan lägger ut nya objekt vid varje besök.
    /// Egna banor finns inte här, se <see cref="UserMap"/>.
    /// </remarks>
    public class BuiltInMaps
    {
        // Världskartan har en egen klass och är därför inte med här.
        private static readonly string[] LevelNames =
        {
            MapName.MapOne,   MapName.MapTwo,   MapName.MapThree,
            MapName.MapFour,  MapName.MapFive,  MapName.MapSix,
            MapName.MapSeven, MapName.MapEight, MapName.MapTen,
        };

        private readonly Dictionary<string, Map> _maps;

        /// <param name="effectsRandom">Slumpen som portaler och energi delar med snön.</param>
        /// <param name="script">Kön där portalerna lägger kartbyten.</param>
        /// <param name="progress">Får veta när en bana är klarad.</param>
        public BuiltInMaps(IAssets assets, Random effectsRandom, IScriptSystem script, IStageProgress progress)
        {
            var enemyFactory = new EnemyFactory();
            var itemFactory  = new ItemFactory(effectsRandom);

            var maps = new List<Map> { new WorldMap(assets, enemyFactory, itemFactory) };
            maps.AddRange(LevelNames.Select(name
                => new LevelMap(name, assets, enemyFactory, itemFactory, effectsRandom, script, progress)));
            _maps = maps.ToDictionary(map => map.Name);
        }

        /// <summary>Hämtar banan med det namnet ur <see cref="MapName"/>. Returnerar null om den inte finns.</summary>
        public Map? Get(string name) => _maps.GetValueOrDefault(name);
    }
}
