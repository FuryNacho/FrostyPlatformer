#nullable enable
using FrostyPlatformer.Models;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Dataåtkomst för sparslottar och aktiv spelarsession.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Repository
    ///
    /// MOTIVERING:
    /// SaveLoadSystem ska inte veta var spardata ligger. Då kan testerna byta ut
    /// lagringen mot en version som bara finns i minnet.
    ///
    /// ANVÄNDNING:
    /// Program.Initialize skapar en SaveGameRepository och skickar den till
    /// SaveLoadSystem-konstruktorn. I tester används FakeSaveGameRepository som
    /// låter testerna styra vad som finns i slottarna och verifiera vad som skrivs.
    /// </remarks>
    public interface ISaveGameRepository
    {
        /// <summary>Läser spardata för slot 1–3.</summary>
        SaveSlot ReadSlot(int slot);

        /// <summary>Skriver spardata till slot 1–3.</summary>
        void WriteSlot(int slot, SaveSlot data);

        /// <summary>Returnerar den aktiva spelarens spardata.</summary>
        SaveSlot ReadActivePlayer();

        /// <summary>Skriver ny data till den aktiva spelarsessionen.</summary>
        void WriteActivePlayer(SaveSlot data);
    }
}
