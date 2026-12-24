#nullable enable
using System;
using System.Collections.Generic;
using FrostyPlatformer.Models;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Topplistan med de bästa tiderna.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Dependency Inversion (Interface Segregation)
    ///
    /// MOTIVERING:
    /// States behöver fråga och ändra topplistan, men inte veta att den ligger i en fil.
    ///
    /// ANVÄNDNING:
    /// Program.LoadContent skapar en ScoreSystem. States når den genom GameServices.Score.
    /// </remarks>
    public interface IScoreSystem
    {
        /// <summary>Returnerar true om <paramref name="time"/> är tillräckligt bra för en topplats.</summary>
        bool PlacesOnHighScore(TimeSpan time);

        /// <summary>Returnerar true om <paramref name="time"/> slår nuvarande förstaplats.</summary>
        bool IsNewFirstPlace(TimeSpan time);

        /// <summary>
        /// Lägger till en rad, sorterar listan och behåller de fem bästa. Sparas inte automatiskt — anropa Save() efteråt.
        /// </summary>
        void PutOnHighScore(HighScoreObj entry);

        /// <summary>Sparar highscore-listan till disk.</summary>
        void Save();

        /// <summary>Returnerar den sorterade topplistan. Det är spelets egen lista, ingen kopia: ändra inte i den.</summary>
        List<HighScoreObj> GetList();

        /// <summary>Nollställer highscore-listan och sparar.</summary>
        void Reset();
    }
}
