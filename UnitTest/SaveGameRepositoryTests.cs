#nullable enable
using FrostyPlatformer.Core;
using FrostyPlatformer.Models;
using FrostyPlatformer.Models.Objects;
using FrostyPlatformer.Systems;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using UnitTest.Fakes;

namespace UnitTest
{
    /// <summary>
    /// SaveGameRepository och SettingsService ska alltid visa samma aktiva spelare och samma sparplatser,
    /// även när objekten byts ut. Annars sparas fel framsteg.
    /// </summary>
    [TestClass]
    public class SaveGameRepositoryTests
    {
        private TemporarySettingsFolder _folder = null!;
        private SettingsService _settings = null!;
        private SaveGameRepository _repository = null!;

        [TestInitialize]
        public void StartGame()
        {
            _folder     = new TemporarySettingsFolder();
            _settings   = _folder.StartGame();
            _repository = new SaveGameRepository(_settings);
        }

        [TestCleanup]
        public void DeleteFolder() => _folder.Dispose();

        [TestMethod]
        public void ActivePlayer_ReplacedInSettings_IsSeenByRepository()
        {
            Assert.AreSame(_settings.ActivePlayer, _repository.ReadActivePlayer());

            var newGame = new SaveSlot();
            _settings.ActivePlayer = newGame;

            Assert.AreSame(newGame, _repository.ReadActivePlayer());
        }

        [TestMethod]
        public void ActivePlayer_ReplacedInRepository_IsSeenBySettings()
        {
            var loaded = new SaveSlot();
            _repository.WriteActivePlayer(loaded);

            Assert.AreSame(loaded, _settings.ActivePlayer);
        }

        [TestMethod]
        public void WriteSlot_EachNumber_WritesToItsOwnSlot()
        {
            SaveSlot one = new(), two = new(), three = new();

            _repository.WriteSlot(1, one);
            _repository.WriteSlot(2, two);
            _repository.WriteSlot(3, three);

            Assert.AreSame(one, _settings.SaveSlots.SlotOne);
            Assert.AreSame(two, _settings.SaveSlots.SlotTwo);
            Assert.AreSame(three, _settings.SaveSlots.SlotThree);
            Assert.AreSame(one, _repository.ReadSlot(1));
            Assert.AreSame(two, _repository.ReadSlot(2));
            Assert.AreSame(three, _repository.ReadSlot(3));
        }

        [TestMethod]
        public void UnknownSlotNumber_MeansSlotOne()
        {
            var data = new SaveSlot();

            _repository.WriteSlot(7, data);

            Assert.AreSame(data, _settings.SaveSlots.SlotOne);
            Assert.AreSame(data, _repository.ReadSlot(7));
        }

        [TestMethod]
        public void ClearSaveSlot_IsSeenByRepository()
        {
            _repository.WriteSlot(2, new SaveSlot { IsUsed = true });

            _settings.ClearSaveSlot(2);

            Assert.IsFalse(_repository.ReadSlot(2).IsUsed);
        }

        // Hela vägen: spara till en plats, starta om spelet, ladda platsen.
        [TestMethod]
        public void SaveRestartAndLoad_ProgressComesBack()
        {
            _settings.ActivePlayer = new SaveSlot { StageCompleted = 5, SpawnAtWorldMap = 4 };
            CreateSaveLoad(_repository).Save(3);
            _settings.Save();

            var afterRestart = _folder.StartGame();
            CreateSaveLoad(new SaveGameRepository(afterRestart)).Load(3);

            Assert.AreEqual(5, afterRestart.ActivePlayer.StageCompleted);
            Assert.AreEqual(4, afterRestart.ActivePlayer.SpawnAtWorldMap);
            Assert.AreNotSame(afterRestart.SaveSlots.SlotThree, afterRestart.ActivePlayer, "spelet får inte ändra i sparplatsen");
        }

        private static SaveLoadSystem CreateSaveLoad(SaveGameRepository repository)
            => new(new GameContext { Player = new DynamicCreatureHero() }, repository, () => { });
    }
}
