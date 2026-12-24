#nullable enable
namespace FrostyPlatformer.Models
{
    /// <summary>
    /// Namnen på objekten i banfilerna, som de står i <see cref="PlacedObject.ObjectType"/>
    /// och <see cref="PlacedObject.SubType"/>.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Konstantklass
    ///
    /// MOTIVERING:
    /// Egna banor och inbyggda banor läser samma namn ur sina filer. Här stavas de en gång.
    ///
    /// ANVÄNDNING:
    /// Läses av UserMap och LevelMap när de skapar banans objekt.
    /// </remarks>
    public static class PlacedObjectNames
    {
        public const string Goal   = "Goal";
        public const string Pickup = "Pickup";
        public const string Enemy  = "Enemy";

        public const string Energy  = "Energy";
        public const string Penguin = "Penguin";
        public const string Walrus  = "Walrus";
        public const string Frost   = "Frost";

        /// <summary>Slutbossen. Finns bara på den inbyggda bossbanan; egna banor hoppar över den.</summary>
        public const string MirrorScarlet = "MirrorScarlet";

        /// <summary>Vilken fiende namnet betyder, eller null om det inte är en vanlig fiende.</summary>
        public static EnemyType? ToEnemyType(string subType) => subType switch
        {
            Penguin => EnemyType.Penguin,
            Walrus  => EnemyType.Walrus,
            Frost   => EnemyType.Frost,
            _       => null,
        };
    }
}
