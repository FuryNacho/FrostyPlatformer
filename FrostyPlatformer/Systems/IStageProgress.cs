#nullable enable
namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Tar emot att en bana är klarad.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Dependency Inversion
    ///
    /// MOTIVERING:
    /// Banan vet vilket nummer den har, och GameplayState vet vilka objekt som finns.
    /// Här möts de utan att känna till varandra.
    ///
    /// ANVÄNDNING:
    /// Program.Initialize skapar en StageProgress. LevelMap får den i konstruktorn och
    /// GameplayState når den genom GameServices.StageProgress.
    /// </remarks>
    public interface IStageProgress
    {
        /// <summary>
        /// Noterar att banan är klarad, och att hjälten ska stå vid den på världskartan.
        /// </summary>
        void Complete(int stage);

        /// <summary>
        /// Sant om energi som redan är plockad ska tas bort en gång till. Svaret är sant en gång,
        /// sedan falskt tills en ny begäran kommer.
        /// </summary>
        bool TakeEnergyCleanupRequest();

        /// <summary>Glömmer en gammal begäran. Körs när en ny omgång börjar.</summary>
        void ClearEnergyCleanupRequest();
    }
}
