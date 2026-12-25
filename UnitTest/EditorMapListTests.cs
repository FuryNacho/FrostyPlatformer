#nullable enable
using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Rendering;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;

namespace UnitTest
{
    /// <summary>Listan med platser, dialogen för en ny bana, spara och ladda.</summary>
    [TestClass]
    public class EditorMapListTests : EditorTestBase
    {
        private const int CreateRow = 3, BackRow = 4;   // raderna i dialogen för en ny bana
        private const string DiscardWarning = "Unsaved changes! Press again to discard.";

        // ── Listan ───────────────────────────────────────────────────────────────

        [TestMethod]
        public void List_ShowsUsedAndEmptySlots_AndBack()
        {
            Maps.AddMap("slot2", Map(20, 14));
            Maps.AddMap("worldmap", Map(20, 14));
            OpenEditor();

            CollectionAssert.AreEqual(new[]
            {
                "Select map to edit",
                "> Slot 1  [Empty]", "  Slot 2  [slot2]", "  Slot 3  [Empty]", "  Slot 4  [Empty]",
                "  Slot 5  [Empty]", "  Slot 6  [Empty]", "  Slot 7  [Empty]", "  Slot 8  [Empty]", "  Back",
            }, Texts());
        }

        [TestMethod]
        [DataRow(false, "> World Map  [Empty]")]
        [DataRow(true,  "> World Map  [worldmap]")]
        public void List_WithWorldMapEditor_HasTheWorldMapFirst(bool saved, string expected)
        {
            DevConfig.WorldMapEditor = true;
            if (saved) Maps.AddMap("worldmap", Map(20, 14));
            OpenEditor();

            Assert.AreEqual(expected, Texts()[1]);
            Assert.AreEqual("  Slot 1  [Empty]", Texts()[2]);
        }

        [TestMethod]
        public void List_StopsAtBothEnds()
        {
            OpenEditor();
            Up();
            AssertShown("> Slot 1  [Empty]");
            Down(12);
            AssertShown("> Back");
            Up();
            AssertShown("> Slot 8  [Empty]");
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void List_BackWithoutMap_GoesToTheMenu(bool withCancel)
        {
            OpenEditor();
            Context.MenuNavigation = FrostyPlatformer.Enum.MenuState.SettingsMenu;
            if (withCancel) Cancel();
            else { Down(8); Confirm(); }

            Assert.IsInstanceOfType(NextState(), typeof(MenuState));
            Assert.AreEqual(FrostyPlatformer.Enum.MenuState.StartMenu, Context.MenuNavigation);
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void List_BackWithMap_ClosesTheList(bool withCancel)
        {
            OpenEditorWith(20, 14);
            Load();
            AssertShown("Select map to edit");
            if (withCancel) Cancel();
            else { Down(8); Confirm(); }

            AssertNotShown("Select map to edit");
            AssertShownInMode("TILES");
            AssertNotShown("Could not load ''");
            Assert.AreEqual(1, Maps.LoadCallCount);
            AssertStaysInEditor();
        }

        /// <summary>Från dialogen går Escape till listan, och därifrån till banan. L gör inget i dialogen.</summary>
        [TestMethod]
        public void NewMap_CancelTwice_ReturnsToTheOpenMap()
        {
            OpenEditorWith(20, 14);
            Load();
            Down();
            Confirm();
            Load();
            AssertShown("NEW MAP  (slot2)");
            Cancel();
            Cancel();

            AssertShownInMode("TILES");
        }

        [TestMethod]
        public void List_OpensWithLNAndTheButton_OnTheFirstRow()
        {
            OpenEditorWith(20, 14);
            foreach (Action open in new Action[]
                     { Load, () => Press(down => Input.IsEditorNew = down), () => ClickButton("Load") })
            {
                open();
                AssertShown("> Slot 1  [slot1]");
                Down();
                Cancel();
            }
        }

        /// <summary>Ctrl+S i listan ska inte också räknas som bekräfta, fast S förr var bekräfta-tangenten.</summary>
        [TestMethod]
        public void CtrlS_DoesNotConfirm_InListOrDialog()
        {
            Maps.AddMap("slot1", Map(20, 14));
            OpenEditor();
            Input.IsConfirmPressed = Input.IsEditorSave = true;
            Step();
            Assert.AreEqual(0, Maps.LoadCallCount);
            Input.IsConfirmPressed = Input.IsEditorSave = false;

            Down();
            Confirm();
            Down(CreateRow);
            Input.IsConfirmPressed = Input.IsEditorSave = true;
            Step();
            Input.IsConfirmPressed = Input.IsEditorSave = false;
            AssertShown("> Create");
            Assert.AreEqual(0, Maps.SaveCallCount, "Ctrl+S sparar bara när en bana redigeras.");
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void ToolKeysAndClicks_DoNothing_InListAndDialog(bool inDialog)
        {
            var map = OpenEditorWith(60, 60);
            Load();
            if (inDialog) { Down(); Confirm(); }
            SetToolKeys(true);
            Step(20);
            ClickTile(5, 5);
            SetToolKeys(false);
            if (inDialog) Cancel();
            Cancel();
            MoveMouse(0, 0);
            Step(2);

            Assert.AreEqual("[TILES] slot1 60x60 b:0", Status()[0]);
            Assert.AreEqual("(0,0) id:0[O]  sp:(1,1)", Status()[1]);
            Assert.AreEqual("A/LMB = tile", Status()[2]);
            Assert.AreEqual("", Objects(map));
            Assert.AreEqual(0, Maps.SaveCallCount);
        }

        private void SetToolKeys(bool down)
        {
            Input.IsEditorToggleGoal = Input.IsEditorSave = Input.IsEditorUndoPressed = Input.IsEditorPreviewPlay = down;
            Input.IsEditorScrollRight = Input.IsEditorScrollDown = down;
        }

        // ── Ladda ────────────────────────────────────────────────────────────────

        [TestMethod]
        [DataRow("tilesheetwinter.tsx")]
        [DataRow("okänd.tsx")]
        public void Load_ShowsTheMap_WithItsTilesheet(string tileset)
        {
            var map = Map(20, 14);
            map.TilesetSource = tileset;
            OpenEditorWith(map);

            Assert.AreEqual("[TILES] slot1 20x14 b:0", Status()[0]);
            Assert.AreEqual((SpriteId.MapTileSheet, SpriteRef.TileSheetForTileset(tileset)), Rc.RegisteredSprites.Single());
        }

        [TestMethod]
        public void Load_Unsaved_WarnsOnce_ThenDiscards()
        {
            Maps.AddMap("slot2", Map(24, 20));
            OpenEditorWith(32, 24);
            ClickTile(5, 5);
            Press(down => Input.IsEditorToggleGoal = down);
            Load();
            Down();
            Confirm();
            AssertShown(DiscardWarning);
            Assert.AreEqual(1, Maps.LoadCallCount);

            // Stängs listan frågas det igen.
            Cancel();
            Load();
            Down();
            Confirm();
            Assert.AreEqual(1, Maps.LoadCallCount);

            Confirm();
            Assert.AreEqual("[TILES] slot2 24x20 b:0", Status()[0]);
        }

        // ── Byta bana med osparade ändringar, från listan och med Create ─────────

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Discard_SecondPress_WhileTheWarningShows_GoesThrough(bool newMap)
        {
            OpenUnsavedMap(newMap);
            GoToSlot2(newMap);
            Confirm();
            AssertAsksToDiscard(newMap);

            Step(100);
            AssertShown(DiscardWarning);
            Confirm();
            AssertSwitchedToSlot2(newMap);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Discard_AfterTheWarningIsGone_AsksAgain(bool newMap)
        {
            OpenUnsavedMap(newMap);
            GoToSlot2(newMap);
            Confirm();
            Step(130);
            AssertNotShown(DiscardWarning);

            Confirm();
            AssertAsksToDiscard(newMap);
            Confirm();
            AssertSwitchedToSlot2(newMap);
        }

        /// <summary>Bara varningen om att byta bana räknas, inte något annat meddelande som råkar synas.</summary>
        [TestMethod]
        [DataRow(false, false)]
        [DataRow(true,  false)]
        [DataRow(false, true)]
        [DataRow(true,  true)]
        public void Discard_AnotherMessageShows_StillAsks(bool newMap, bool exitWarning)
        {
            OpenUnsavedMap(newMap);
            Maps.SaveError = new IOException();
            if (exitWarning) Cancel(); else Save();
            GoToSlot2(newMap);
            AssertShown(exitWarning ? "Unsaved changes! Press again to exit." : "Could not save 'slot1'");

            Confirm();
            AssertAsksToDiscard(newMap);
        }

        private void OpenUnsavedMap(bool newMap)
        {
            if (!newMap) Maps.AddMap("slot2", Map(24, 20));
            OpenEditorWith(32, 24);
            ClickTile(5, 5);
        }

        /// <summary>Ställer sig på den sparade banan på plats 2, eller på Create om platsen är tom.</summary>
        private void GoToSlot2(bool newMap)
        {
            Load();
            Down();
            if (!newMap) return;
            Confirm();
            Down(CreateRow);
        }

        private void AssertAsksToDiscard(bool newMap)
        {
            AssertShown(newMap ? "NEW MAP  (slot2)" : "Select map to edit");
            AssertShown(DiscardWarning);
        }

        private void AssertSwitchedToSlot2(bool newMap)
            => Assert.AreEqual(newMap ? "[TILES] slot2* 32x24 b:0" : "[TILES] slot2 24x20 b:0", Status()[0]);

        [TestMethod]
        public void Load_StartsAtTheTopLeft_AndKeepsTileAndUndo()
        {
            Maps.AddMap("slot2", Map(100, 100));
            OpenEditorWith(100, 100);
            Click(MapAreaWidth + 2 + 3 * Tile, 2);
            ToggleUndo();
            Input.IsEditorScrollRight = Input.IsEditorScrollDown = true;
            Step(64);
            Input.IsEditorScrollRight = Input.IsEditorScrollDown = false;
            MoveMouse(0, 0);
            Step();
            Assert.AreEqual("(8,8) id:0[O]  sp:(1,1)", Status()[1]);

            Load();
            Down();
            Confirm();
            Step();
            Assert.AreEqual("[TILES] slot2 100x100 b:3", Status()[0]);
            Assert.AreEqual("(0,0) id:0[O]  sp:(1,1)", Status()[1]);
            Assert.AreEqual("A/LMB = erase [UNDO]", Status()[2]);
        }

        [TestMethod]
        public void Load_BrokenMap_WithoutOpenMap_StaysInTheList()
        {
            Maps.AddMap("slot1", null!);
            Maps.AddMap("slot2", Map(24, 20));
            OpenEditor();
            Confirm();
            AssertCouldNotLoad("slot1");
            AssertShown("> Slot 1  [slot1]");
            AssertStaysInEditor();

            Down();
            Confirm();
            Assert.AreEqual("[TILES] slot2 24x20 b:0", Status()[0]);
        }

        [TestMethod]
        public void Load_BrokenMap_WithoutOpenMap_CancelGoesToTheMenu()
        {
            Maps.AddMap("slot1", null!);
            OpenEditor();
            Confirm();
            AssertCouldNotLoad("slot1");
            Cancel();

            Assert.IsInstanceOfType(NextState(), typeof(MenuState));
        }

        [TestMethod]
        [DataRow(false, "[COL] slot1 32x24 b:0")]
        [DataRow(true,  "[COL] slot1* 32x24 b:0")]
        public void Load_BrokenMap_WithOpenMap_KeepsItAndTheMode(bool unsaved, string status)
        {
            Maps.AddMap("slot2", null!);
            var map = OpenEditorWith(32, 24);
            Press(down => Input.IsEditorToggleCollision = down);
            ClickTile(5, 5);
            if (!unsaved) Save();
            Load();
            Down();
            Confirm();
            if (unsaved) Confirm();
            AssertCouldNotLoad("slot2");

            Cancel();
            Assert.AreEqual(status, Status()[0]);
            Assert.AreEqual(1, map.AttributeIndex.Sum());
        }

        /// <summary>"Could not load" syns, men det är inte frågan om osparade ändringar. Den måste ställas igen.</summary>
        [TestMethod]
        public void Load_BrokenMap_Unsaved_NextTryAsksAgain()
        {
            Maps.AddMap("slot2", null!);
            OpenEditorWith(32, 24);
            ClickTile(5, 5);
            Load();
            Down();
            Confirm();
            Confirm();
            AssertCouldNotLoad("slot2");
            int loads = Maps.LoadCallCount;

            Confirm();
            AssertAsksToDiscard(newMap: false);
            Assert.AreEqual(loads, Maps.LoadCallCount);
            Confirm();
            AssertCouldNotLoad("slot2");
        }

        private void AssertCouldNotLoad(string mapId)
        {
            AssertShown("Select map to edit");
            AssertShown($"Could not load '{mapId}'");
        }

        // ── Ny bana ──────────────────────────────────────────────────────────────

        [TestMethod]
        public void NewMap_WithoutChanges_Is32x24Spring_AndUnsaved()
        {
            OpenEditor();
            Down(2);
            Confirm();
            CollectionAssert.AreEqual(new[]
            {
                "NEW MAP  (slot3)", "> Width:   < 32 >", "  Height:  < 24 >", "  Tileset: < spring >", "  Create", "  Back",
            }, Texts());
            Down(CreateRow);
            Confirm();

            Assert.AreEqual("[TILES] slot3* 32x24 b:0", Status()[0]);
            AssertShown("New map 'slot3' created - save to keep it.");
            Save();
            var map = Maps.Load("slot3")!;
            Assert.AreEqual("tilesheetspring.tsx", map.TilesetSource);
            Assert.AreEqual((32, 24, 1, 1), (map.Width, map.Height, map.SpawnX, map.SpawnY));
            CollectionAssert.AreEqual(new int[32 * 24], map.TileIndex);
            CollectionAssert.AreEqual(new int[32 * 24], map.AttributeIndex);
            Assert.AreEqual("", Objects(map));
        }

        [TestMethod]
        public void NewMap_WidthAndHeight_StopAtBothEnds()
        {
            OpenEditor();
            Confirm();
            Assert.AreEqual("16 20 24 32 40 48 64 80 96 128 192 256 256", Values("> Width:   ", 12));
            Down();
            Assert.AreEqual("14 16 20 24 32 40 48 64 80 96 128 192 256 256", Values("> Height:  ", 13));
        }

        [TestMethod]
        [DataRow(false, "spring summer fall winter custom spring", "custom")]
        [DataRow(true,  "spring summer fall winter custom wm spring", "wm")]
        public void NewMap_TilesetGoesRound(bool worldMapEditor, string forward, string backward)
        {
            DevConfig.WorldMapEditor = worldMapEditor;
            OpenEditor();
            Confirm();
            Down(2);
            string seen = Value("> Tileset: ");
            for (int i = 1; i < forward.Split(' ').Length; i++) { Right(); seen += " " + Value("> Tileset: "); }
            Assert.AreEqual(forward, seen);

            Left();
            Assert.AreEqual(backward, Value("> Tileset: "));
        }

        [TestMethod]
        public void NewMap_RowsGoRound_AndArrowsDoNothingOnTheButtons()
        {
            OpenEditor();
            Confirm();
            Up();
            AssertShown("> Back");
            Left();
            Right();
            Up();
            AssertShown("> Create");
            Left();
            Down(2);
            AssertShown("> Width:   < 32 >");
            AssertShown("  Height:  < 24 >");
            AssertShown("  Tileset: < spring >");
        }

        [TestMethod]
        public void NewMap_ConfirmOnAValueRow_DoesNothing()
        {
            OpenEditor();
            Confirm();
            for (int row = 0; row < CreateRow; row++)
            {
                Confirm();
                AssertShown("NEW MAP  (slot1)");
                Down();
            }
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void NewMap_Back_ReturnsToTheList_AndRemembersTheValues(bool withCancel)
        {
            OpenEditor();
            Down();
            Confirm();
            Right();
            if (withCancel) Cancel();
            else { Down(BackRow); Confirm(); }
            AssertShown("> Slot 1  [Empty]");
            AssertStaysInEditor();

            Confirm();
            AssertShown("NEW MAP  (slot1)");
            AssertShown("> Width:   < 40 >");
        }

        [TestMethod]
        public void NewMap_Unsaved_WarnsOnce_AndAsksAgainAfterBack()
        {
            OpenEditorWith(20, 14);
            ClickTile(5, 5);
            Load();
            Down();
            Confirm();
            Down(CreateRow);
            Confirm();
            AssertShown(DiscardWarning);
            Cancel();
            Down();
            Confirm();
            Down(CreateRow);
            Confirm();
            AssertShown("NEW MAP  (slot2)");
            Confirm();

            Assert.AreEqual("[TILES] slot2* 32x24 b:0", Status()[0]);
        }

        [TestMethod]
        public void NewMap_Largest_IsCreated()
        {
            OpenEditor();
            Confirm();
            Right(12);
            Down();
            Right(12);
            Down(2);
            Confirm();
            Save();

            Assert.AreEqual(256 * 256, Maps.Load("slot1")!.TileIndex.Length);
            Assert.AreEqual(256 * 256, Maps.Load("slot1")!.AttributeIndex.Length);
        }

        [TestMethod]
        public void NewMap_StartsAtTheTopLeft_InTileMode_WithTheNewTilesheet()
        {
            OpenEditorWith(100, 100);
            Press(down => Input.IsEditorToggleGoal = down);
            Input.IsEditorScrollRight = Input.IsEditorScrollDown = true;
            Step(60);
            Input.IsEditorScrollRight = Input.IsEditorScrollDown = false;
            Load();
            Down();
            Confirm();
            Down(2);
            Right();
            Down();
            Confirm();
            Step();

            AssertShownInMode("TILES");
            Assert.AreEqual("(0,0) id:0[O]  sp:(1,1)", Status()[1]);
            Assert.AreEqual((SpriteId.MapTileSheet, SpriteRef.TileSheetSummer), Rc.RegisteredSprites.Last());
        }

        // ── Spara ────────────────────────────────────────────────────────────────

        /// <summary>Allt som går att lägga ut, i den ordning det lades ut, precis som det hamnar i filen.</summary>
        [TestMethod]
        public void Save_WritesExactlyWhatWasPlaced()
        {
            OpenEditorWith(20, 14);
            Click(MapAreaWidth + 2 + 3 * Tile, 2);
            ClickTile(2, 5);
            Press(down => Input.IsEditorToggleCollision = down);
            ClickTile(3, 5);
            Press(down => Input.IsEditorToggleSpawn = down);
            ClickTile(4, 5);
            Press(down => Input.IsEditorToggleGoal = down);
            ClickTile(5, 5);
            Press(down => Input.IsEditorTogglePickup = down);
            ClickTile(6, 5);
            Press(down => Input.IsEditorToggleEnemy = down);
            ClickTile(7, 5);
            Save();

            Assert.AreEqual("slot1", Maps.LastSavedMapId);
            var map = Maps.Load("slot1")!;
            Assert.AreEqual((4, 5), (map.SpawnX, map.SpawnY));
            Assert.AreEqual("Goal Goal 5,5; Pickup Energy 6,5; Enemy Penguin 7,5", Objects(map));
            Assert.IsTrue(map.Objects.All(o => o is { CoinId: null, FromCor: null, ToCor: null, TargetX: null, TargetY: null }));
            Assert.AreEqual((3, 3), (map.TileIndex.Sum(), map.TileIndex[5 * 20 + 2]));
            Assert.AreEqual((1, 1), (map.AttributeIndex.Sum(), map.AttributeIndex[5 * 20 + 3]));

            string json = TiledMapRepository.BuildTiledJson(map);
            Assert.AreEqual(json, TiledMapRepository.BuildTiledJson(TiledMapRepository.ParseTiledJson(json)!));
        }

        [TestMethod]
        public void Save_ShowsWhere_AndRemovesTheStar()
        {
            OpenEditorWith(32, 24);
            ClickTile(5, 5);
            Assert.AreEqual("[TILES] slot1* 32x24 b:0", Status()[0]);
            ClickButton("Save");

            Assert.AreEqual("[TILES] slot1 32x24 b:0", Status()[0]);
            AssertShown("Saved: UserMaps/slot1.json");
            Assert.AreEqual(1, Maps.SaveCallCount);
        }

        [TestMethod]
        public void Save_WithoutSpawn_IsRefused_ButNotForTheWorldMap()
        {
            DevConfig.WorldMapEditor = true;
            var noSpawn = Map(32, 24);
            noSpawn.SpawnX = -1;
            Maps.AddMap("worldmap", noSpawn);
            Maps.AddMap("slot1", noSpawn);
            OpenEditor();
            Confirm();
            Save();
            Assert.AreEqual("worldmap", Maps.LastSavedMapId);

            Load();
            Down();
            Confirm();
            Save();
            AssertShown("No spawn set - place spawn (G) before saving!");
            Assert.AreEqual(1, Maps.SaveCallCount);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Save_DiskError_IsShown_AndTheMapIsStillUnsaved(bool noAccess)
        {
            OpenEditorWith(32, 24);
            ClickTile(5, 5);
            Maps.SaveError = noAccess ? new UnauthorizedAccessException() : new IOException();
            Save();
            AssertShown("Could not save 'slot1'");
            Assert.AreEqual("[TILES] slot1* 32x24 b:0", Status()[0]);

            Maps.SaveError = null;
            Save();
            Assert.AreEqual("[TILES] slot1 32x24 b:0", Status()[0]);
        }

        [TestMethod]
        public void Save_OtherErrors_AreNotHidden()
        {
            OpenEditorWith(32, 24);
            Maps.SaveError = new InvalidOperationException();
            Assert.ThrowsExactly<InvalidOperationException>(Save);
        }

        // ── Hjälpmetoder ─────────────────────────────────────────────────────────

        /// <summary>Går till det minsta värdet och sedan uppåt. Ger alla värden som visades.</summary>
        private string Values(string row, int stepsUp)
        {
            Left(5);
            string seen = Value(row);
            for (int i = 0; i < stepsUp; i++) { Right(); seen += " " + Value(row); }
            return seen;
        }

        private string Value(string row)
            => Texts().Single(t => t.StartsWith(row, StringComparison.Ordinal))[row.Length..].Trim('<', '>', ' ');
    }
}
