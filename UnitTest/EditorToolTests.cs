#nullable enable
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Systems;

namespace UnitTest
{
    /// <summary>Editorns verktyg: rita, kollision, start, mål, energi, fiender och stoppunkter.</summary>
    [TestClass]
    public class EditorToolTests : EditorTestBase
    {
        private const int PaletteLeft = MapAreaWidth + 2;   // första tilen i paletten
        private const int PaletteTop  = 2;

        // ── Rita ─────────────────────────────────────────────────────────────────

        [TestMethod]
        [DataRow(0, 0, 0)]
        [DataRow(4, 0, 4)]
        [DataRow(0, 4, 20)]
        [DataRow(4, 4, 24)]
        public void Palette_CornerPixels_SelectTheTile(int column, int row, int expected)
        {
            var map = OpenEditorWith(32, 24);

            foreach (int inside in new[] { 0, Tile - 1 })
            {
                Click(PaletteLeft + 2 * Tile, PaletteTop);
                Click(PaletteLeft + column * Tile + inside, PaletteTop + row * Tile + inside);
                ClickTile(5, 5);

                Assert.AreEqual(expected, map.TileIndex[5 * 32 + 5]);
            }
        }

        /// <summary>Tilen under markören får gul ram, från första till sista punkten. Utanför paletten ingen.</summary>
        [TestMethod]
        [DataRow(0,  0,  0,  0)]
        [DataRow(15, 15, 0,  0)]
        [DataRow(16, 16, 16, 16)]
        [DataRow(79, 79, 64, 64)]
        [DataRow(-1, 0,  -1, -1)]
        [DataRow(0,  -1, -1, -1)]
        [DataRow(80, 79, -1, -1)]
        [DataRow(79, 80, -1, -1)]
        public void Palette_Hover_FramesTheTileUnderTheCursor(int right, int down, int tileRight, int tileDown)
        {
            OpenEditorWith(32, 24);
            Click(PaletteLeft + 2 * Tile, PaletteTop);   // en annan tile är vald, den har vit ram
            MoveMouse(PaletteLeft + right, PaletteTop + down);
            Step();
            Texts();

            const int PaletteBottom = PaletteTop + 5 * Tile;
            var yellow = Rc.DrawnLines.Where(l => (l.Color.R, l.Color.G, l.Color.B) == (255, 220, 0) && l.X1 >= PaletteLeft && l.Y2 < PaletteBottom).ToArray();
            if (tileRight < 0) { Assert.AreEqual(0, yellow.Length); return; }

            Assert.AreEqual(4, yellow.Length);
            Assert.AreEqual((PaletteLeft + tileRight, PaletteTop + tileDown), (yellow.Min(l => l.X1), yellow.Min(l => l.Y1)));
        }

        [TestMethod]
        [DataRow(PaletteLeft + 5 * Tile, 20)]
        [DataRow(PaletteLeft + 8, PaletteTop + 5 * Tile)]
        public void Palette_JustOutside_KeepsTheTile(int x, int y)
        {
            OpenEditorWith(32, 24);
            Click(PaletteLeft + 3 * Tile, PaletteTop);
            Click(x, y);

            StringAssert.EndsWith(Status()[0], " b:3");
        }

        /// <summary>Marginalen till vänster och ovanför räknas till närmaste tile vid klick, fast den inte får gul ram.</summary>
        [TestMethod]
        [DataRow(PaletteLeft - 1, PaletteTop + 3 * Tile, 15)]
        [DataRow(PaletteLeft - 2, PaletteTop + 3 * Tile, 15)]
        [DataRow(PaletteLeft + 2 * Tile, 0, 2)]
        public void Palette_ClickInTheMargin_SelectsTheNearestTile(int x, int y, int expected)
        {
            OpenEditorWith(32, 24);
            Click(PaletteLeft + 4 * Tile, PaletteTop);
            Click(x, y);

            StringAssert.EndsWith(Status()[0], $" b:{expected}");
        }

        [TestMethod]
        public void Palette_InAnotherMode_KeepsTheTile()
        {
            OpenEditorWith(32, 24);
            Click(PaletteLeft + 3 * Tile, PaletteTop);
            Press(down => Input.IsEditorToggleCollision = down);
            Click(PaletteLeft + 2 * Tile, PaletteTop);

            StringAssert.EndsWith(Status()[0], " b:3");
        }

        [TestMethod]
        public void Palette_HeldButton_SelectsOnlyOnThePress()
        {
            OpenEditorWith(32, 24);
            Click(PaletteLeft + 3 * Tile, PaletteTop);
            Input.IsMouseLeftDown = true;
            MoveMouse(PaletteLeft + Tile, PaletteTop);
            Step();

            StringAssert.EndsWith(Status()[0], " b:3");
        }

        [TestMethod]
        public void Paint_LeftPlacesRightErases_WhileHeld()
        {
            var map = OpenEditorWith(32, 24);
            Click(PaletteLeft + 3 * Tile, PaletteTop);

            Input.IsMouseLeftDown = true;
            for (int x = 2; x < 6; x++) { MoveMouse(x * Tile, 6 * Tile); Step(); }
            Input.IsMouseLeftDown = false;
            Input.IsMouseRightDown = true;
            MoveMouse(3 * Tile, 6 * Tile);
            Step();

            CollectionAssert.AreEqual(new[] { 0, 0, 3, 0, 3, 3, 0 }, map.TileIndex.Skip(6 * 32).Take(7).ToArray());
            Assert.AreEqual(9, map.TileIndex.Sum(), "Inget annat ska ha ritats.");
        }

        /// <summary>Med båda knapparna nere vinner den vänstra i båda ritlägena.</summary>
        [TestMethod]
        public void Paint_BothButtons_Places()
        {
            var map = OpenEditorWith(32, 24);
            Click(PaletteLeft + 3 * Tile, PaletteTop);
            Input.IsMouseLeftDown = Input.IsMouseRightDown = true;
            MoveMouse(3 * Tile, 6 * Tile);
            Step();
            Press(down => Input.IsEditorToggleCollision = down);

            Assert.AreEqual(3, map.TileIndex[6 * 32 + 3]);
            Assert.AreEqual(1, map.AttributeIndex[6 * 32 + 3]);
        }

        [TestMethod]
        public void Collision_LeftSetsRightClears_AndUndoClears()
        {
            var map = OpenEditorWith(32, 24);
            Press(down => Input.IsEditorToggleCollision = down);
            for (int x = 2; x < 6; x++) ClickTile(x, 6);
            RightClickTile(3, 6);
            ToggleUndo();
            ClickTile(4, 6);

            CollectionAssert.AreEqual(new[] { 0, 0, 1, 0, 0, 1, 0 }, map.AttributeIndex.Skip(6 * 32).Take(7).ToArray());
            Assert.AreEqual(0, map.TileIndex.Sum(), "Kollisionen ska inte ändra rutorna.");
        }

        [TestMethod]
        public void Undo_LeftErases_AndSecondPressPaintsAgain()
        {
            var map = OpenEditorWith(32, 24);
            Click(PaletteLeft + 3 * Tile, PaletteTop);
            ClickTile(5, 5);
            ToggleUndo();
            ClickTile(5, 5);
            Assert.AreEqual(0, map.TileIndex[5 * 32 + 5]);

            ToggleUndo();
            ClickTile(5, 5);
            Assert.AreEqual(3, map.TileIndex[5 * 32 + 5]);
        }

        /// <summary>Inget ändras utanför banan, men banan räknas ändå som osparad i de två ritlägena.</summary>
        [TestMethod]
        [DataRow(20, 5)]
        [DataRow(5, 14)]
        public void Paint_OutsideSmallMap_ChangesNothingButMarksUnsaved(int x, int y)
        {
            var map = OpenEditorWith(20, 14);
            Click(PaletteLeft + 3 * Tile, PaletteTop);
            ClickTile(x, y);
            Assert.AreEqual(0, map.TileIndex.Sum());
            AssertUnsaved(true);

            Save();
            Press(down => Input.IsEditorToggleCollision = down);
            AssertUnsaved(false);
            ClickTile(x, y);
            Assert.AreEqual(0, map.AttributeIndex.Sum());
            AssertUnsaved(true);
        }

        [TestMethod]
        public void Paint_LastColumnOfMapArea_StillPaints()
        {
            var map = OpenEditorWith(32, 24);
            Click(PaletteLeft + 3 * Tile, PaletteTop);
            Click(MapAreaWidth - 1, 100);
            Click(MapAreaWidth, 116);

            Assert.AreEqual(3, map.TileIndex[6 * 32 + 24]);
            Assert.AreEqual(0, map.TileIndex[7 * 32 + 24], "Första kolumnen i panelen hör inte till kartan.");
        }

        // ── Start ────────────────────────────────────────────────────────────────

        [TestMethod]
        [DataRow(0, 0, true)]
        [DataRow(19, 13, true)]
        [DataRow(20, 13, false)]
        [DataRow(19, 14, false)]
        public void Spawn_OnlyInsideTheMap(int x, int y, bool placed)
        {
            var map = OpenEditorWith(20, 14);
            Press(down => Input.IsEditorToggleSpawn = down);
            ClickTile(x, y);

            Assert.AreEqual(placed ? (x, y) : (1, 1), (map.SpawnX, map.SpawnY));
            AssertUnsaved(placed);
        }

        /// <summary>Starten tas bort var man än klickar, även utanför banan.</summary>
        [TestMethod]
        [DataRow(false, 21)]
        [DataRow(true,  21)]
        [DataRow(false, 8)]
        [DataRow(true,  8)]
        public void Spawn_ClearAnywhere_RemovesAndMarksUnsaved(bool withUndo, int x)
        {
            var map = OpenEditorWith(20, 14);
            AssertUnsaved(false);
            ClearSpawn(withUndo, x);

            Assert.AreEqual((-1, -1), (map.SpawnX, map.SpawnY));
            AssertUnsaved(true);
        }

        /// <summary>Världskartan är den enda banan som går att spara utan start.</summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Spawn_ClearedAgainAfterSave_IsNotMarkedAsUnsaved(bool withUndo)
        {
            DevConfig.WorldMapEditor = true;
            Maps.AddMap("worldmap", Map(20, 14));
            OpenEditor();
            Confirm();
            ClearSpawn(withUndo, 8);
            AssertUnsaved(true);
            Save();
            AssertUnsaved(false);

            if (withUndo) ClickTile(8, 8); else RightClickTile(8, 8);
            AssertUnsaved(false);
        }

        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Spawn_ClearWithoutASpawn_IsNotMarkedAsUnsaved(bool withUndo)
        {
            var map = Map(20, 14);
            map.SpawnX = map.SpawnY = -1;
            OpenEditorWith(map);
            ClearSpawn(withUndo, 8);

            AssertUnsaved(false);
        }

        private void ClearSpawn(bool withUndo, int x)
        {
            Press(down => Input.IsEditorToggleSpawn = down);
            if (withUndo) { ToggleUndo(); ClickTile(x, 8); }
            else          RightClickTile(x, 8);
        }

        // ── Mål ──────────────────────────────────────────────────────────────────

        [TestMethod]
        public void Goal_PlacedAgain_Moves()
        {
            var map = OpenEditorWith(20, 14);
            Press(down => Input.IsEditorToggleGoal = down);
            ClickTile(0, 0);
            Assert.AreEqual("Goal Goal 0,0", Objects(map));
            AssertUnsaved(true);

            ClickTile(19, 13);
            Assert.AreEqual("Goal Goal 19,13", Objects(map));
            ClickTile(20, 13);
            ClickTile(19, 14);
            Assert.AreEqual("Goal Goal 19,13", Objects(map), "Utanför banan ska målet stå kvar.");
        }

        /// <summary>Höger knapp tar bort målet var man än klickar, även utanför banan.</summary>
        [TestMethod]
        [DataRow(false, 21)]
        [DataRow(true,  21)]
        [DataRow(false, 8)]
        [DataRow(true,  8)]
        public void Goal_ClearAnywhere_Removes(bool withUndo, int x)
        {
            var map = OpenEditorWith(20, 14);
            map.Objects.Add(new PlacedObject { ObjectType = "Goal", SubType = "Goal", TileX = 3, TileY = 3 });
            map.Objects.Add(new PlacedObject { ObjectType = "Enemy", SubType = "Frost", TileX = 3, TileY = 3 });
            Press(down => Input.IsEditorToggleGoal = down);
            if (withUndo) { ToggleUndo(); ClickTile(x, 8); }
            else          RightClickTile(x, 8);

            Assert.AreEqual("Enemy Frost 3,3", Objects(map));
            AssertUnsaved(true);
        }

        // ── Energi och fiender ───────────────────────────────────────────────────

        [TestMethod]
        [DataRow("Pickup")]
        [DataRow("Enemy")]
        [DataRow("StopPoint")]
        public void Object_OnePerTile_InsideTheMap(string type)
        {
            DevConfig.WorldMapEditor = true;
            Maps.AddMap("worldmap", Map(20, 14));
            OpenEditor();
            Confirm();
            var map = Maps.Load("worldmap")!;
            string name = SelectTool(type);

            ClickTile(20, 13);
            ClickTile(19, 14);
            AssertUnsaved(false);
            ClickTile(0, 0);
            AssertUnsaved(true);
            ClickTile(0, 0);
            ClickTile(5, 0);
            ClickTile(0, 5);
            ClickTile(19, 13);

            Assert.AreEqual($"{name} 0,0; {name} 5,0; {name} 0,5; {name} 19,13", Objects(map));
        }

        [TestMethod]
        [DataRow("Pickup", false)]
        [DataRow("Pickup", true)]
        [DataRow("Enemy", false)]
        [DataRow("Enemy", true)]
        [DataRow("StopPoint", false)]
        [DataRow("StopPoint", true)]
        public void Object_Clear_RemovesOnlyThatTypeOnThatTile(string type, bool withUndo)
        {
            DevConfig.WorldMapEditor = true;
            string[] types = { "Pickup", "Enemy", "StopPoint", "Goal" };
            var map = Map(20, 14);
            foreach (string each in types)
                foreach (var (x, y) in new[] { (4, 6), (5, 6), (4, 7) })
                    map.Objects.Add(new PlacedObject { ObjectType = each, SubType = "x", TileX = x, TileY = y });
            var expected = map.Objects.Where(o => o.ObjectType != type || (o.TileX, o.TileY) != (4, 6)).ToArray();
            Maps.AddMap("worldmap", map);
            OpenEditor();
            Confirm();
            SelectTool(type);

            if (withUndo) { ToggleUndo(); ClickTile(4, 6); }
            else          RightClickTile(4, 6);

            CollectionAssert.AreEqual(expected, map.Objects);
            AssertUnsaved(true);
        }

        /// <summary>Knappen måste släppas mellan två föremål, till skillnad från när man ritar.</summary>
        [TestMethod]
        [DataRow("Pickup")]
        [DataRow("Enemy")]
        [DataRow("StopPoint")]
        [DataRow("Goal")]
        [DataRow("Spawn")]
        public void Object_HeldButton_PlacesNothing(string type)
        {
            DevConfig.WorldMapEditor = true;
            var map = Map(20, 14);
            Maps.AddMap("worldmap", map);
            OpenEditor();
            Confirm();
            SelectTool(type);
            MoveMouse(100, 100);
            Input.IsMouseLeftDown = Input.IsMouseRightDown = true;
            Step(3);

            Assert.AreEqual("", Objects(map));
            Assert.AreEqual((1, 1), (map.SpawnX, map.SpawnY));
            AssertUnsaved(false);
        }

        [TestMethod]
        [DataRow("Pickup")]
        [DataRow("Enemy")]
        [DataRow("StopPoint")]
        [DataRow("Goal")]
        [DataRow("Spawn")]
        [DataRow("Collision")]
        [DataRow("Tiles")]
        public void Undo_WithoutAButton_RemovesNothing(string type)
        {
            DevConfig.WorldMapEditor = true;
            var map = Map(20, 14);
            foreach (string each in new[] { "Pickup", "Enemy", "StopPoint", "Goal" })
                map.Objects.Add(new PlacedObject { ObjectType = each, SubType = "x", TileX = 4, TileY = 6 });
            map.TileIndex[6 * 20 + 4] = map.AttributeIndex[6 * 20 + 4] = 1;
            Maps.AddMap("worldmap", map);
            OpenEditor();
            Confirm();
            SelectTool(type);
            ToggleUndo();
            MoveMouse(4 * Tile, 6 * Tile);
            Step(3);

            Assert.AreEqual(4, map.Objects.Count);
            Assert.AreEqual((1, 1, 1), (map.SpawnX, map.TileIndex.Sum(), map.AttributeIndex.Sum()));
            AssertUnsaved(false);
        }

        // ── Full bana ────────────────────────────────────────────────────────────

        [TestMethod]
        [DataRow("Pickup")]
        [DataRow("Enemy")]
        [DataRow("StopPoint")]
        [DataRow("Goal")]
        public void FullMap_DoesNotGrow_ButTakesOneMoreAfterARemoval(string type)
        {
            var map = OpenAlmostFullMap(GameConstants.MaxMapObjects);
            string name = SelectTool(type);

            ClickTile(5, 5);
            Assert.AreEqual(GameConstants.MaxMapObjects, map.Objects.Count);
            AssertUnsaved(false);
            AssertShown(MapIsFull);

            map.Objects.RemoveAt(0);
            ClickTile(5, 5);
            Assert.AreEqual(GameConstants.MaxMapObjects, map.Objects.Count);
            StringAssert.EndsWith(Objects(map), $"; {name} 5,5");
            AssertUnsaved(true);
            Assert.IsNotNull(TiledMapRepository.ParseTiledJson(TiledMapRepository.BuildTiledJson(map)), "En full bana ska gå att läsa igen.");
        }

        /// <summary>Målet flyttas och stoppunkten byts ut, så banan blir inte större.</summary>
        [TestMethod]
        [DataRow("Goal", 6)]
        [DataRow("StopPoint", 5)]
        public void FullMap_ReplacingAnObject_Works(string type, int x)
        {
            var map = OpenAlmostFullMap(GameConstants.MaxMapObjects - 1);
            string name = SelectTool(type);
            ClickTile(5, 5);
            Save();
            ClickTile(x, 5);

            Assert.AreEqual(GameConstants.MaxMapObjects, map.Objects.Count);
            StringAssert.EndsWith(Objects(map), $"Other x 9,9; {name} {x},5");
            AssertUnsaved(true);
            AssertNotShown(MapIsFull);
        }

        private const string MapIsFull = "Map is full - remove something first";

        // Föremålen är av en sort som editorn inte känner till och ligger alla på samma ruta.
        private LevelObj OpenAlmostFullMap(int count)
        {
            DevConfig.WorldMapEditor = true;
            var map = Map(20, 14);
            for (int i = 0; i < count; i++)
                map.Objects.Add(new PlacedObject { ObjectType = "Other", SubType = "x", TileX = 9, TileY = 9 });
            OpenEditorWith(map, slotRow: 1);
            return map;
        }

        [TestMethod]
        public void Enemy_KeyCyclesThroughTheTypes_ThenBackToTiles()
        {
            var map = OpenEditorWith(32, 24);
            for (int x = 0; x < 3; x++)
            {
                Press(down => Input.IsEditorToggleEnemy = down);
                AssertShownInMode("ENEMY");
                ClickTile(x, 6);
            }
            Assert.AreEqual("Enemy Penguin 0,6; Enemy Walrus 1,6; Enemy Frost 2,6", Objects(map));

            Press(down => Input.IsEditorToggleEnemy = down);
            AssertShownInMode("TILES");
            Press(down => Input.IsEditorToggleEnemy = down);
            Assert.AreEqual("(2,6) id:0[O]  e:3 Penguin", Status()[1]);
        }

        [TestMethod]
        public void Enemy_PanelButtonCyclesRound_AndModeButtonStartsOver()
        {
            OpenEditorWith(32, 24);
            ClickButton("Enmy");
            ClickButton("Penguin");
            ClickButton("Walrus");
            ClickButton("Enmy");
            ClickButton("Frost");
            ClickButton("Penguin");
            AssertShown("Walrus");

            ClickButton("Tile");
            AssertNotShown("Walrus");
            ClickButton("Enmy");
            AssertShown("Penguin");
        }

        /// <summary>Den som lämnar läget med en annan tangent börjar om på den första sorten nästa gång.</summary>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void SubType_StartsOver_AfterAnotherMode(bool withButton)
        {
            DevConfig.WorldMapEditor = true;
            OpenEditorWith(Map(32, 24), slotRow: 1);
            var collision = () => Press(down => Input.IsEditorToggleCollision = down);
            var enemy     = () => Press(down => Input.IsEditorToggleEnemy = down);
            var stop      = () => Press(down => Input.IsEditorToggleStopPoint = down);
            enemy();
            enemy();
            AssertShown("Walrus");
            collision();
            if (withButton) ClickButton("Enmy"); else enemy();
            AssertShown("Penguin");

            stop();
            Right();
            AssertShown("mapone");
            collision();
            if (withButton) ClickButton("Stop"); else stop();
            AssertShown("junction");
        }

        // ── Lägen ────────────────────────────────────────────────────────────────

        /// <summary>Hela knappen går att klicka på, från hörn till hörn, men inte punkten utanför.</summary>
        [TestMethod]
        [DataRow(0, 0, true)]
        [DataRow(38, 9, true)]
        [DataRow(-1, 0, false)]
        [DataRow(0, -1, false)]
        [DataRow(39, 9, false)]
        [DataRow(38, 10, false)]
        public void Button_ReactsInsideItsRectangle(int right, int down, bool hit)
        {
            const int PanelTop = 84, ButtonRow = 11, ButtonColumn = 40;
            OpenEditorWith(32, 24);
            Click(PaletteLeft + ButtonColumn + right, PanelTop + ButtonRow + down);   // Goal: andra raden, höger

            if (hit) AssertShownInMode("GOAL");
            else     Assert.IsFalse(Status()[0].StartsWith("[GOAL]"));
        }

        [TestMethod]
        public void ModeKeys_ToggleBackToTiles_AndSwitchDirectly()
        {
            OpenEditorWith(32, 24);
            var keys = new (System.Action Key, string Mode)[]
            {
                (() => Press(down => Input.IsEditorToggleCollision = down), "COL"),
                (() => Press(down => Input.IsEditorToggleSpawn = down),     "SPAWN"),
                (() => Press(down => Input.IsEditorToggleGoal = down),      "GOAL"),
                (() => Press(down => Input.IsEditorTogglePickup = down),    "ITEM"),
            };
            foreach (var (key, mode) in keys)
            {
                key();
                AssertShownInMode(mode);
                key();
                AssertShownInMode("TILES");
            }
            foreach (var (key, mode) in keys)
            {
                key();
                AssertShownInMode(mode);
            }
        }

        [TestMethod]
        [DataRow("Tile", "TILES")]
        [DataRow("Coll", "COL")]
        [DataRow("Spwn", "SPAWN")]
        [DataRow("Goal", "GOAL")]
        [DataRow("Item", "ITEM")]
        [DataRow("Enmy", "ENEMY")]
        public void ModeButtons_SelectTheMode_AndClickingAgainKeepsIt(string label, string mode)
        {
            OpenEditorWith(32, 24);
            ClickButton(label);
            AssertShownInMode(mode);
            ClickButton(label);
            AssertShownInMode(mode);
        }

        [TestMethod]
        public void StopPoints_AreHiddenForPlayers()
        {
            var map = Map(32, 24);
            map.Objects.Add(new PlacedObject { ObjectType = "StopPoint", SubType = "", TileX = 4, TileY = 6 });
            OpenEditorWith(map);
            Press(down => Input.IsEditorToggleStopPoint = down);

            AssertShownInMode("TILES");
            AssertNotShown("Stop");
            AssertNotShown("JX");
        }

        [TestMethod]
        public void StopPoints_ArrowsAndButtonGoRound_AndReplaceOnTheSameTile()
        {
            DevConfig.WorldMapEditor = true;
            var map = Map(32, 24);
            Maps.AddMap("worldmap", map);
            OpenEditor();
            Confirm();
            Press(down => Input.IsEditorToggleStopPoint = down);
            AssertShown("junction");
            ClickTile(0, 6);
            Left();
            AssertShown("mapten");
            ClickTile(1, 6);
            Right(2);
            ClickTile(2, 6);
            ClickButton("mapone");
            ClickTile(3, 6);
            ClickTile(0, 6);

            Assert.AreEqual($"StopPoint mapten 1,6; StopPoint mapone 2,6; StopPoint maptwo 3,6; StopPoint maptwo 0,6", Objects(map));
            Press(down => Input.IsEditorToggleStopPoint = down);
            AssertShownInMode("TILES");
            Press(down => Input.IsEditorToggleStopPoint = down);
            AssertShown("junction");
            ClickButton("junction");
            ClickButton("Tile");
            ClickButton("Stop");
            AssertShown("junction");
        }

        [TestMethod]
        public void Markers_ShowEveryKindOfStopPoint()
        {
            DevConfig.WorldMapEditor = true;
            var map = Map(32, 24);
            string[] stages = { "", "mapone", "maptwo", "mapthree", "mapfour", "mapfive", "mapsix", "mapseven", "mapeight", "mapnine", "mapten", "okänd" };
            for (int i = 0; i < stages.Length; i++)
                map.Objects.Add(new PlacedObject { ObjectType = "StopPoint", SubType = stages[i], TileX = i, TileY = 6 });
            OpenEditorWith(map: map, slotRow: 1);
            Texts();

            var labels = Rc.DrawnTexts.Where(t => t.Y == 6 * Tile + 3).Select(t => t.Text).ToArray();
            Assert.AreEqual("JX 1 2 3 4 5 6 7 8 9 10 ?", string.Join(" ", labels));
        }

        // ── Handkontroll ─────────────────────────────────────────────────────────

        [TestMethod]
        public void Pad_AButtonPlacesAndXClears()
        {
            var map = OpenEditorWith(32, 24);
            Click(PaletteLeft + 3 * Tile, PaletteTop);
            MoveMouse(5 * Tile, 6 * Tile);
            Step();
            Press(down => Input.IsEditorPrimaryDown = down);
            Assert.AreEqual(3, map.TileIndex[6 * 32 + 5]);
            Press(down => Input.IsEditorSecondaryDown = down);
            Assert.AreEqual(0, map.TileIndex[6 * 32 + 5]);

            Press(down => Input.IsEditorToggleEnemy = down);
            Press(down => Input.IsEditorPrimaryPressed = down);
            Assert.AreEqual("Enemy Penguin 5,6", Objects(map));
            Press(down => Input.IsEditorSecondaryPressed = down);
            Assert.AreEqual("", Objects(map));
        }

        [TestMethod]
        public void Pad_StickMovesTheCursor_AndTheMouseTakesItBack()
        {
            OpenEditorWith(32, 24);
            MoveMouse(100, 100);
            Step();
            Input.LeftStickX = 0.5f;
            Step(60);   // 80 punkter åt höger på en sekund
            StringAssert.StartsWith(Status()[1], "(11,6)");
            Input.LeftStickX = 0f;
            Input.LeftStickY = -1f;
            Step(30);   // 80 punkter nedåt på en halv sekund
            StringAssert.StartsWith(Status()[1], "(11,11)");

            Input.LeftStickY = 0f;
            Input.IsMouseLeftDown = true;   // en musknapp räcker, musen behöver inte flyttas
            Step();
            StringAssert.StartsWith(Status()[1], "(6,6)");
        }

        [TestMethod]
        [DataRow(true, false)]
        [DataRow(false, true)]
        public void Pad_MouseMovedInOneDirection_TakesTheCursor(bool sideways, bool down)
        {
            OpenEditorWith(32, 24);
            MoveMouse(100, 100);
            Step();
            Input.LeftStickX = 1f;
            Step(30);
            MoveMouse(sideways ? 132 : 100, down ? 132 : 100);
            Step();

            StringAssert.StartsWith(Status()[1], sideways ? "(8,6)" : "(6,8)");
        }

        [TestMethod]
        [DataRow(1f, -1f, ScreenWidth - 1, ScreenHeight - 1)]
        [DataRow(-1f, 1f, 0, 0)]
        public void Pad_StickStopsAtTheEdgeOfTheScreen(float stickX, float stickY, int x, int y)
        {
            OpenEditorWith(32, 24);
            MoveMouse(200, 150);
            Step();
            Input.LeftStickX = stickX;
            Input.LeftStickY = stickY;
            Step(300);
            Input.LeftStickX = 0f;
            Input.LeftStickY = 0f;
            if (x == 0) StringAssert.StartsWith(Status()[1], "(0,0)");
            else        Assert.AreEqual("[palette]  sp:(1,1)", Status()[1]);

            // Spaken fick inte dra markören förbi kanten: ett kort drag tillbaka märks direkt.
            Input.LeftStickX = -stickX;
            Step(57);   // 152 punkter
            Input.LeftStickX = 0f;
            StringAssert.StartsWith(Status()[1], x == 0 ? "(9,0)" : "(20,16)");
        }

        /// <summary>Kanten är sista punkten på skärmen. Långsamt tillbaka därifrån syns exakt var markören stod.</summary>
        [TestMethod]
        [DataRow(false, 311, 1)]   // 479 -> 396: panelen börjar på 396
        [DataRow(true,  48,  1)]   // 269 -> 256: rad 16 börjar på 256
        public void Pad_TheEdgeIsTheLastPixel(bool vertical, int framesBeforeLimit, int more)
        {
            const float Slow = 0.1f;   // 16 punkter i sekunden
            OpenEditorWith(32, 24);
            MoveMouse(200, 150);
            Step();
            if (vertical) Input.LeftStickY = -1f; else Input.LeftStickX = 1f;
            Step(300);
            if (vertical) Input.LeftStickY = Slow; else Input.LeftStickX = -Slow;
            Step(framesBeforeLimit);
            StringAssert.StartsWith(Status()[1], vertical ? "(12,16)" : "[palette]");
            Step(more);
            StringAssert.StartsWith(Status()[1], vertical ? "(12,15)" : "(24,9)");
        }

        [TestMethod]
        public void Cursor_StartsAtTheMouse()
        {
            MoveMouse(100, 100);
            Maps.AddMap("slot1", Map(32, 24));
            OpenEditor();
            Confirm();
            Step();

            StringAssert.StartsWith(Status()[1], "(6,6)");
        }

        // ── Hjälpmetoder ─────────────────────────────────────────────────────────

        /// <summary>Väljer verktyget och ger texten för det som det lägger ut.</summary>
        private string SelectTool(string type)
        {
            switch (type)
            {
                case "Pickup":    Press(down => Input.IsEditorTogglePickup = down);    return "Pickup Energy";
                case "Enemy":     Press(down => Input.IsEditorToggleEnemy = down);     return "Enemy Penguin";
                case "StopPoint": Press(down => Input.IsEditorToggleStopPoint = down); return "StopPoint ";
                case "Tiles":     return "";
                case "Collision": Press(down => Input.IsEditorToggleCollision = down); return "";
                case "Goal":      Press(down => Input.IsEditorToggleGoal = down);      return "Goal Goal";
                default:          Press(down => Input.IsEditorToggleSpawn = down);     return "";
            }
        }

        private void OpenEditorWith(LevelObj map, int slotRow)
        {
            Maps.AddMap("slot1", map);
            OpenEditor();
            Down(slotRow);
            Confirm();
            Step();   // kameran räknas ut först i bilden efter
        }

        private void AssertUnsaved(bool unsaved)
            => Assert.AreEqual(unsaved, Status()[0].Contains('*'), $"Statusraden var \"{Status()[0]}\"");
    }
}
