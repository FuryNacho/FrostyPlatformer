#nullable enable
using System;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Rendering;
using FrostyPlatformer.States;

namespace UnitTest
{
    /// <summary>Lämna editorn, provspela, musiken, kameran och fönster utan fokus.</summary>
    [TestClass]
    public class EditorSessionTests : EditorTestBase
    {
        private const string ExitWarning = "Unsaved changes! Press again to exit.";

        // ── Lämna ────────────────────────────────────────────────────────────────

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Exit_WithoutChanges_GoesStraightToTheMenu(bool withCancel)
        {
            OpenEditorWith(32, 24);
            Context.MenuNavigation = FrostyPlatformer.Enum.MenuState.SettingsMenu;
            TryToLeave(withCancel);

            Assert.IsInstanceOfType(NextState(), typeof(MenuState));
            Assert.AreEqual(FrostyPlatformer.Enum.MenuState.StartMenu, Context.MenuNavigation);
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Exit_Unsaved_NeedsTwoPresses_WhileTheWarningShows(bool withCancel)
        {
            OpenEditorWith(32, 24);
            ClickTile(5, 5);
            TryToLeave(withCancel);
            AssertAsksToExit();

            Step(130);
            AssertNotShown(ExitWarning);
            TryToLeave(withCancel);
            AssertAsksToExit();

            TryToLeave(withCancel);
            Assert.IsInstanceOfType(NextState(), typeof(MenuState));
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Exit_AfterTheWarningAndASave_DoesNotAsk(bool withCancel)
        {
            OpenEditorWith(32, 24);
            ClickTile(5, 5);
            TryToLeave(withCancel);
            Save();
            TryToLeave(withCancel);

            Assert.IsInstanceOfType(NextState(), typeof(MenuState));
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Exit_AfterRemovingTheSpawn_Warns(bool withUndo)
        {
            OpenEditorWith(32, 24);
            Press(down => Input.IsEditorToggleSpawn = down);
            if (withUndo) { ToggleUndo(); ClickTile(5, 5); }
            else          RightClickTile(5, 5);
            Cancel();

            AssertShown(ExitWarning);
            AssertStaysInEditor();
        }

        [TestMethod]
        public void Exit_ChangedAgainAfterSave_WarnsAgain()
        {
            OpenEditorWith(32, 24);
            ClickTile(5, 5);
            Cancel();
            Save();
            ClickTile(5, 5);
            Cancel();

            AssertShown(ExitWarning);
            AssertStaysInEditor();
        }

        // Bara varningen om att lämna räknas, inte ett annat meddelande som har kommit efter den.

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Exit_SaveFailedAfterTheWarning_AsksAgain(bool withCancel)
        {
            OpenEditorWith(32, 24);
            ClickTile(5, 5);
            TryToLeave(withCancel);
            Maps.SaveError = new IOException();
            Save();
            AssertShown("Could not save 'slot1'");

            TryToLeave(withCancel);
            AssertAsksToExit();
            TryToLeave(withCancel);
            Assert.IsInstanceOfType(NextState(), typeof(MenuState));
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Exit_NewMapAfterTheWarning_AsksAgain(bool withCancel)
        {
            const int CreateRow = 3;
            OpenEditorWith(32, 24);
            ClickTile(5, 5);
            TryToLeave(withCancel);
            Load();
            Down();
            Confirm();
            Down(CreateRow);
            Confirm();
            Confirm();
            AssertShown("New map 'slot2' created - save to keep it.");

            TryToLeave(withCancel);
            AssertAsksToExit();
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Exit_PreviewRefusedAfterTheWarning_AsksAgain(bool withCancel)
        {
            OpenEditorWith(32, 24);
            ClickTile(5, 5);
            TryToLeave(withCancel);
            Preview();
            AssertShown("Preview: no goal - place goal (T)");

            TryToLeave(withCancel);
            AssertAsksToExit();
        }

        [TestMethod]
        public void Message_ShowsForTwoSeconds()
        {
            OpenEditorWith(32, 24);
            Save();
            Step(118);
            AssertShown("Saved: UserMaps/slot1.json");
            Step(4);
            AssertNotShown("Saved: UserMaps/slot1.json");
        }

        // ── Provspela ────────────────────────────────────────────────────────────

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void Preview_PreparesTheRound(bool withKey)
        {
            var map = OpenPlayableMap();
            Context.CollectedEnergiIds.UnionWith(new[] { 7, 999, 1000, 1001 });
            Context.GameTotalTime = TimeSpan.FromSeconds(33);
            var hero = Context.Player!;
            hero.Health = 2;
            hero.vx = hero.vy = 5f;
            Context.ActiveObjects.Add(new FrostyPlatformer.Models.Objects.DynamicCreatureHero());
            int registered = Rc.RegisteredSprites.Count;
            if (withKey) Preview(); else ClickButton("Play");

            Assert.IsTrue(Context.IsPreviewMode);
            Assert.AreSame(Editor, Context.PreviewReturnState);
            Assert.AreEqual(TimeSpan.FromSeconds(33), Context.UserMapRunStartTime);
            Assert.AreEqual((4f, 6f, 0f, 0f, 9), (hero.px, hero.py, hero.vx, hero.vy, hero.Health));
            CollectionAssert.AreEqual(new[] { 7, 999 }, Context.CollectedEnergiIds.Order().ToArray());
            Assert.AreEqual("slot1", Context.CurrentLevel!.Name);
            Assert.AreEqual(map.Width, Context.CurrentLevel.Width);
            Assert.AreSame(hero, Context.ActiveObjects[0]);
            Assert.AreEqual(3, Context.ActiveObjects.Count, "Hjälten, portalen och fienden.");
            Assert.AreEqual(registered + 1, Rc.RegisteredSprites.Count);
            Assert.AreEqual((SpriteId.MapTileSheet, SpriteRef.TileSheetWinter), Rc.RegisteredSprites.Last());
            Assert.IsInstanceOfType(NextState(), typeof(GameplayState));
        }

        [TestMethod]
        [DataRow(false, true,  "Preview: no spawn - place spawn (G)")]
        [DataRow(true,  false, "Preview: no goal - place goal (T)")]
        [DataRow(false, false, "Preview: no spawn - place spawn (G)")]
        public void Preview_Unfinished_IsRefused(bool hasSpawn, bool hasGoal, string message)
        {
            var map = PlayableMap();
            if (!hasSpawn) map.SpawnY = -1;
            if (!hasGoal)  map.Objects.RemoveAll(o => o.ObjectType == "Goal");
            OpenEditorWith(map);
            Preview();

            AssertShown(message);
            Assert.IsFalse(Context.IsPreviewMode);
            AssertStaysInEditor();
        }

        [TestMethod]
        public void Preview_AndBack_KeepsEverything()
        {
            OpenPlayableMap();
            Click(MapAreaWidth + 2 + 3 * Tile, 2);
            Press(down => Input.IsEditorToggleEnemy = down);
            Press(down => Input.IsEditorToggleEnemy = down);
            ClickTile(9, 9);
            ToggleUndo();
            Input.IsEditorScrollRight = true;
            Step(60);
            Input.IsEditorScrollRight = false;
            Step();
            string[] before = Status();
            StringAssert.Contains(before[0], "slot1*");

            Preview();
            int registered = Rc.RegisteredSprites.Count;
            Editor.Exit(Context);
            Editor.Enter(Context);
            Step();

            CollectionAssert.AreEqual(before, Status());
            Assert.AreEqual((SpriteId.MapTileSheet, SpriteRef.TileSheetWinter), Rc.RegisteredSprites.Last());
            Assert.AreEqual(registered + 1, Rc.RegisteredSprites.Count);
        }

        /// <summary>Tangenter som trycks i samma bild som F5 gör inget, provspelningen går före ritandet.</summary>
        [TestMethod]
        public void Preview_InTheSameFrameAsAClick_DoesNotPaint()
        {
            OpenPlayableMap();
            Input.IsEditorPreviewPlay = true;
            ClickTile(9, 9);

            Assert.IsFalse(Status()[0].Contains('*'));
        }

        // ── Musiken ──────────────────────────────────────────────────────────────

        [TestMethod]
        public void Music_PlaysMainTwiceThenMiddle_AndStartsOver()
        {
            Settings.EditorAudioOn = true;
            OpenEditor();
            Step(3);
            Assert.AreEqual(0, Audio.PlayCalls.Count, "Tyst i listan.");
            OpenEditorWith(32, 24);
            for (int i = 0; i < 5; i++)
            {
                Step(3);
                Audio.Stop(Audio.PlayCalls.Last());   // låten tar slut
            }
            CollectionAssert.AreEqual(new[]
            {
                SoundRef.EditorMusicMain, SoundRef.EditorMusicMain, SoundRef.EditorMusicMiddle,
                SoundRef.EditorMusicMain, SoundRef.EditorMusicMain,
            }, Audio.PlayCalls);
        }

        [TestMethod]
        public void Music_Off_IsNeverTouched()
        {
            OpenPlayableMap();
            Step(3);
            Preview();
            Cancel();

            Assert.AreEqual(0, Audio.PlayCalls.Count + Audio.PauseCalls.Count + Audio.StopCalls.Count);
        }

        [TestMethod]
        public void Music_PausesDuringPreview_AndContinuesTheSameTrack()
        {
            Settings.EditorAudioOn = true;
            OpenPlayableMap();
            Step();
            Audio.Stop(SoundRef.EditorMusicMain);
            Step();
            Audio.Stop(SoundRef.EditorMusicMain);
            Step();
            Preview();
            CollectionAssert.AreEqual(new[] { SoundRef.EditorMusicMiddle }, Audio.PauseCalls);
            Assert.IsFalse(Audio.IsPlaying(SoundRef.EditorMusicMiddle));

            Editor.Enter(Context);
            Step(3);
            Assert.AreEqual(4, Audio.PlayCalls.Count);
            Assert.AreEqual(SoundRef.EditorMusicMiddle, Audio.PlayCalls.Last());
        }

        [TestMethod]
        public void Music_Button_TurnsItOffAndOn_AndSavesTheSetting()
        {
            Settings.EditorAudioOn = true;
            OpenEditorWith(32, 24);
            Step();
            Audio.Stop(SoundRef.EditorMusicMain);
            Step();
            Audio.Stop(SoundRef.EditorMusicMain);
            Step();
            ClickButton("Sound On");
            Step(3);
            Assert.IsFalse(Settings.EditorAudioOn);
            Assert.AreEqual(1, Settings.SaveCount);
            Assert.AreEqual(SoundRef.EditorMusicMiddle, Audio.StopCalls.Last());
            Assert.AreEqual(3, Audio.StopCalls.Count, "Stoppas bara en gång.");

            ClickButton("Sound Off");
            Step(3);
            Assert.IsTrue(Settings.EditorAudioOn);
            Assert.AreEqual(2, Settings.SaveCount);
            Assert.AreEqual(SoundRef.EditorMusicMain, Audio.PlayCalls.Last(), "Mönstret börjar om.");
            Assert.AreEqual(4, Audio.PlayCalls.Count);
        }

        [TestMethod]
        public void Music_StopsOnExit_AndTheListDoesNotStopIt()
        {
            Settings.EditorAudioOn = true;
            OpenEditorWith(32, 24);
            Step();
            Load();
            Step(3);
            Assert.IsTrue(Audio.IsPlaying(SoundRef.EditorMusicMain));
            Cancel();
            Cancel();

            CollectionAssert.AreEqual(new[] { SoundRef.EditorMusicMain }, Audio.StopCalls);
        }

        [TestMethod]
        public void Music_KeepsPlaying_WhenExitIsOnlyWarned()
        {
            Settings.EditorAudioOn = true;
            OpenEditorWith(32, 24);
            ClickTile(5, 5);
            Cancel();

            Assert.IsTrue(Audio.IsPlaying(SoundRef.EditorMusicMain));
        }

        // ── Fönster utan fokus ───────────────────────────────────────────────────

        [TestMethod]
        public void WithoutFocus_NothingHappens_AndMessagesStay()
        {
            Settings.EditorAudioOn = true;
            var map = OpenEditorWith(32, 24);
            Save();
            int played = Audio.PlayCalls.Count;
            Input.IsWindowFocused = false;
            ClickTile(5, 5);
            Press(down => Input.IsEditorToggleGoal = down);
            Cancel();
            Load();
            Step(200);

            Assert.AreEqual("[TILES] slot1 32x24 b:0", Status()[0]);
            AssertShown("Saved: UserMaps/slot1.json");
            Assert.AreEqual(played, Audio.PlayCalls.Count);
            Assert.AreEqual(0, map.TileIndex.Sum());
            AssertStaysInEditor();
        }

        // ── Kameran ──────────────────────────────────────────────────────────────

        /// <summary>Åtta rutor i sekunden, och stopp vid banans kanter. 64 bilder ger 8,5 rutor, alltså långt från en gräns.</summary>
        [TestMethod]
        [DataRow(64,  "(8,8)")]
        [DataRow(600, "(16,24)")]
        public void Camera_ScrollsAndStopsAtTheEdge(int frames, string topLeft)
        {
            OpenEditorWith(40, 40);
            Input.IsEditorScrollRight = Input.IsEditorScrollDown = true;
            Step(frames);
            Input.IsEditorScrollRight = Input.IsEditorScrollDown = false;
            Step();
            StringAssert.StartsWith(Status()[1], topLeft);

            Input.IsEditorScrollLeft = Input.IsEditorScrollUp = true;
            Step(frames);
            Input.IsEditorScrollLeft = Input.IsEditorScrollUp = false;
            Step();
            StringAssert.StartsWith(Status()[1], "(0,0)");
        }

        /// <summary>Kameran samlar inte på sig rörelse vid kanten: den vänder direkt.</summary>
        [TestMethod]
        public void Camera_TurnsBackAtOnce_AtTheEdge()
        {
            OpenEditorWith(40, 40);
            Input.IsEditorScrollRight = Input.IsEditorScrollDown = true;
            Step(600);
            Input.IsEditorScrollRight = Input.IsEditorScrollDown = false;
            Input.IsEditorScrollLeft = Input.IsEditorScrollUp = true;
            Step(34);   // 4,5 rutor
            Input.IsEditorScrollLeft = Input.IsEditorScrollUp = false;
            Step();
            StringAssert.StartsWith(Status()[1], "(11,19)");
        }

        [TestMethod]
        public void Camera_OneDirectionAtATime()
        {
            OpenEditorWith(60, 60);
            Input.IsEditorScrollRight = true;
            Step(64);
            Input.IsEditorScrollRight = false;
            Input.IsEditorScrollDown = true;
            Step(34);
            Input.IsEditorScrollDown = false;
            Step();
            StringAssert.StartsWith(Status()[1], "(8,4)");
            Input.IsEditorScrollLeft = true;
            Step(30);
            Input.IsEditorScrollLeft = false;
            Input.IsEditorScrollUp = true;
            Step(15);
            Input.IsEditorScrollUp = false;
            Step();
            StringAssert.StartsWith(Status()[1], "(4,2)");
        }

        [TestMethod]
        public void Camera_SmallMap_DoesNotMove()
        {
            OpenEditorWith(20, 14);
            Input.IsEditorScrollRight = Input.IsEditorScrollDown = true;
            Step(60);

            StringAssert.StartsWith(Status()[1], "(0,0)");
        }

        // ── Hjälpmetoder ─────────────────────────────────────────────────────────

        private void TryToLeave(bool withCancel)
        {
            if (withCancel) Cancel(); else ClickButton("Back");
        }

        private void AssertAsksToExit()
        {
            AssertShown(ExitWarning);
            AssertStaysInEditor();
        }

        private LevelObj OpenPlayableMap() => OpenEditorWith(PlayableMap());

        private static LevelObj PlayableMap()
        {
            var map = Map(60, 24);
            map.SpawnX = 4;
            map.SpawnY = 6;
            map.TilesetSource = "tilesheetwinter.tsx";
            map.Objects.Add(new PlacedObject { ObjectType = "Goal",  SubType = "Goal",  TileX = 12, TileY = 6 });
            map.Objects.Add(new PlacedObject { ObjectType = "Enemy", SubType = "Frost", TileX = 20, TileY = 6 });
            return map;
        }
    }
}
