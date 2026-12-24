#nullable enable
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Objects;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Tile-baserad kollisionsdetektering och positionsjustering.
    /// Alla metoder är rena funktioner utan sidoeffekter — spellogiken hanteras av anroparen.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: System (statisk beräkningsklass)
    ///
    /// MOTIVERING:
    /// Kollisionslogiken var inbäddad i Program.cs med all annan spellogik. Extraheringen
    /// till rena funktioner utan tillstånd gör det möjligt att testa varje scenario
    /// (träff horisontellt, vertikalt, hörn) utan spelmotor eller hårdvara (SRP).
    ///
    /// ANVÄNDNING:
    /// Anropas varje frame från GameplayState och ObjectCollisions, och från WorldMapState.
    /// Resolve-metoderna returnerar en tupel — anroparen ansvarar för att reagera på resultatet
    /// (t.ex. nollställa hastighet, spela ljud, trigga fiende-AI).
    /// </remarks>
    public static class CollisionSystem
    {
        /// <summary>
        /// Avgör om en ruta på platsen (x, y) överlappar ett objekt. Alla objekt är en ruta stora.
        /// Att bara stå kant i kant räknas inte.
        /// </summary>
        public static bool Overlaps(float x, float y, DynamicGameObject other)
            => x < (other.px + 1f) && (x + 1f) > other.px &&
               y < (other.py + 1f) && (y + 1f) > other.py;

        /// <summary>
        /// Löser horisontell kollision mot kartan.
        /// </summary>
        /// <param name="posY">Nuvarande Y-position för objektet.</param>
        /// <param name="newPosX">Föreslagen ny X-position.</param>
        /// <param name="velX">Nuvarande horisontell hastighet.</param>
        /// <param name="border">Precision för hitbox (CollisionBorderPrecision).</param>
        /// <param name="map">Kartan att testa kollision mot.</param>
        /// <returns>Justerad X-position och om en solid tile träffades.</returns>
        public static (float adjustedX, bool hitWall) ResolveHorizontal(
            float posY, float newPosX, float velX, float border, IMapData map)
        {
            float inset = Global.GameConstants.HitboxInset;
            if (velX <= 0) // Moving Left
            {
                if (map.GetSolid((int)(newPosX + 0.0f), (int)(posY + 0.0f)) ||
                    map.GetSolid((int)(newPosX + 0.0f), (int)(posY + inset)))
                {
                    return ((int)(newPosX + inset), true);
                }
            }
            else // Moving Right
            {
                if (map.GetSolid((int)(newPosX + (1.0f - border)), (int)(posY + border + 0.0f)) ||
                    map.GetSolid((int)(newPosX + (1.0f - border)), (int)(posY + inset)))
                {
                    return ((int)newPosX, true);
                }
            }

            return (newPosX, false);
        }

        /// <summary>
        /// Löser vertikal kollision mot kartan.
        /// </summary>
        /// <param name="newPosX">Justerad X-position (efter horisontell kollision).</param>
        /// <param name="newPosY">Föreslagen ny Y-position.</param>
        /// <param name="velY">Nuvarande vertikal hastighet.</param>
        /// <param name="map">Kartan att testa kollision mot.</param>
        /// <returns>Justerad Y-position, om taket träffades och om objektet landade.</returns>
        public static (float adjustedY, bool hitCeiling, bool grounded) ResolveVertical(
            float newPosX, float newPosY, float velY, IMapData map)
        {
            if (velY <= 0) // Moving Up
            {
                if (map.GetSolid((int)(newPosX + 0.0f), (int)newPosY) ||
                    map.GetSolid((int)(newPosX + 0.9f), (int)newPosY))
                {
                    return ((int)newPosY + 1, true, false);
                }
                return (newPosY, false, false);
            }
            else // Moving Down
            {
                if (map.GetSolid((int)(newPosX + 0.0f), (int)(newPosY + 1.0f)) ||
                    map.GetSolid((int)(newPosX + 0.9f), (int)(newPosY + 1.0f)))
                {
                    return ((int)newPosY, false, true);
                }
                return (newPosY, false, false);
            }
        }
    }
}
