#nullable enable
using FrostyPlatformer.Core;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Items;
using System;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Skapar DynamicItem-instanser utifrån ItemType-enumet och assets.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Factory Method
    ///
    /// MOTIVERING:
    /// Centraliserar skapandet av spelbara items. Ny itemtyp = nytt case här,
    /// inga ändringar i kartkod. Håller strängnycklar ("energi") borta
    /// från banorna.
    ///
    /// ANVÄNDNING:
    /// Skapas i Aggregate.LoadMaps och i UserMap, och injiceras i banorna.
    /// </remarks>
    public class ItemFactory : IItemFactory
    {
        private readonly Random _random;

        /// <param name="random">Slumpen som varje item får. Delas med portalerna och snön.</param>
        public ItemFactory(Random random) => _random = random;

        /// <summary>
        /// Skapar rätt DynamicItem-subtyp för angiven ItemType.
        /// Kastar ArgumentOutOfRangeException för okänd typ.
        /// </summary>
        public DynamicItem Create(ItemType type, float x, float y, IAssets assets, int collectable = 0, int id = 0) =>
            type switch
            {
                ItemType.Energi => new DynamicItem(x, y, assets.GetItem(ItemRef.Energi)!, _random, collectable, id),
                _               => throw new ArgumentOutOfRangeException(nameof(type), type, $"Okänd itemtyp: {type}")
            };
    }
}
