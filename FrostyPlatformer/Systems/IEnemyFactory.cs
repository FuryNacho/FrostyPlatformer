#nullable enable
using FrostyPlatformer.Core;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Objects;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Skapar fiendeentiteter utan att konsumenten behöver känna till konkreta klasser.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Factory Method
    ///
    /// MOTIVERING:
    /// Med direkta new-anrop mot konkreta fiendeklasser i banorna skulle en ny
    /// fiendetyp kräva ändringar i kartkoden — ett brott mot OCP. Med IEnemyFactory
    /// känner banorna bara till EnemyType-enumet; fabriken kapslar in vilket
    /// konkret objekt som ska skapas.
    ///
    /// ANVÄNDNING:
    /// BuiltInMaps skapar en EnemyFactory som injiceras i banorna
    /// via konstruktorn. UserMap skapar sin egen. I tester används FakeEnemyFactory som
    /// returnerar förkonfigurerade fiendeobjekt.
    /// </remarks>
    public interface IEnemyFactory
    {
        /// <summary>
        /// Skapar en ny fiendeinstans av angiven typ.
        /// Anroparen ansvarar för att sätta position (px, py) och namn efter skapandet.
        /// </summary>
        Creature Create(EnemyType type, IAssets assets);
    }
}
