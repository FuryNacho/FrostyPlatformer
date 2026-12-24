#nullable enable
using FrostyPlatformer.Global;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Skriver in klarade banor hos den aktiva spelaren.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Domain Service
    ///
    /// MOTIVERING:
    /// Regeln för vad som händer när en bana klaras finns bara här, och kan testas utan bana.
    ///
    /// ANVÄNDNING:
    /// Skapas en gång i Program.Initialize. Samma objekt går till banorna och till GameServices.
    /// Den aktiva spelaren hämtas varje gång: objektet byts ut när ett spel börjar om eller laddas.
    /// </remarks>
    public class StageProgress : IStageProgress
    {
        private readonly ISettingsService _settings;
        private bool _energyCleanupRequested;

        public StageProgress(ISettingsService settings) => _settings = settings;

        /// <inheritdoc/>
        public void Complete(int stage)
        {
            var player = _settings.ActivePlayer;
            if (player.StageCompleted < stage)
            {
                player.StageCompleted = stage;
                if (stage == GameConstants.LastStageBeforeBoss) _energyCleanupRequested = true;
            }
            player.SpawnAtWorldMap = stage;
        }

        /// <inheritdoc/>
        public bool TakeEnergyCleanupRequest()
        {
            bool requested = _energyCleanupRequested;
            ClearEnergyCleanupRequest();
            return requested;
        }

        /// <inheritdoc/>
        public void ClearEnergyCleanupRequest() => _energyCleanupRequested = false;
    }
}
