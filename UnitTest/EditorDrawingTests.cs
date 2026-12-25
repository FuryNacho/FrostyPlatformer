#nullable enable
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Rendering;

namespace UnitTest
{
    /// <summary>
    /// Kanterna i det editorn ritar: sådant som ligger precis utanför bild eller under panelen
    /// och därför inte syns på PlayTests skärmdumpar.
    /// </summary>
    [TestClass]
    public class EditorDrawingTests : EditorTestBase
    {
        private static readonly RenderColor Gold  = new(255, 200, 0, 230);
        private static readonly RenderColor Green = new(50, 220, 80, 200);

        private const float QuarterTile = 0.25f / 8f;   // sekunder att bläddra en fjärdedels ruta

        [TestMethod]
        public void Grid_CoversTheMapArea_AndNothingMore()
        {
            OpenEditorWith(32, 24);
            Step();
            Assert.AreEqual(string.Join(" ", Enumerable.Range(0, 25).Select(i => i * Tile)), GridColumns());
            Assert.AreEqual(string.Join(" ", Enumerable.Range(0, 17).Select(i => i * Tile)), GridRows());
        }

        [TestMethod]
        public void Grid_BetweenTwoTiles_FollowsTheMap()
        {
            OpenEditorWith(60, 60);
            ScrollAQuarterTile();
            Assert.AreEqual(string.Join(" ", Enumerable.Range(1, 25).Select(i => i * Tile - 4)), GridColumns());
            Assert.AreEqual(string.Join(" ", Enumerable.Range(1, 17).Select(i => i * Tile - 4)), GridRows());
        }

        /// <summary>Banan bakom listan och dialogen ligger kvar där den var.</summary>
        [TestMethod]
        public void MapBehindListAndDialog_StaysInPlace()
        {
            OpenEditorWith(60, 60);
            ScrollAQuarterTile();
            string before = GridColumns() + "/" + GridRows();

            Load();
            Step();
            Assert.AreEqual(before, GridColumns() + "/" + GridRows(), "listan");
            Down();
            Confirm();
            Step();
            Assert.AreEqual(before, GridColumns() + "/" + GridRows(), "dialogen");
        }

        /// <summary>Ramen följer banans kant, men stannar i bild när banan fortsätter utanför.</summary>
        [TestMethod]
        [DataRow(20, 14, 320, 224)]
        [DataRow(60, 60, MapAreaWidth - 1, ScreenHeight - 1)]
        public void MapFrame_IsInsideTheMapArea(int width, int height, int right, int bottom)
        {
            OpenEditorWith(width, height);
            Step();
            Texts();
            var lines = Rc.DrawnLines.Where(l => Same(l.Color, Gold)).Select(l => (l.X1, l.Y1, l.X2, l.Y2)).ToArray();

            CollectionAssert.AreEquivalent(
                new[] { (0, 0, right, 0), (0, bottom, right, bottom), (0, 0, 0, bottom), (right, 0, right, bottom) }, lines);
        }

        [TestMethod]
        public void MapFrame_ScrolledIn_StartsAtTheEdgeOfTheScreen()
        {
            OpenEditorWith(60, 60);
            ScrollAQuarterTile();
            Texts();

            Assert.AreEqual((0, 0), (Rc.DrawnLines.Where(l => Same(l.Color, Gold)).Min(l => l.X1), Rc.DrawnLines.Where(l => Same(l.Color, Gold)).Min(l => l.Y1)));
        }

        /// <summary>Kolumn 24 syns till hälften bredvid panelen och ritas. Kolumn 25 börjar precis där panelen börjar.</summary>
        [TestMethod]
        public void Markers_UnderThePanel_AreNotDrawn()
        {
            DevConfig.WorldMapEditor = true;
            foreach (int column in new[] { 24, 25 })
            {
                var map = Map(60, 60);
                map.SpawnX = column;
                foreach (string type in new[] { "Goal", "Pickup", "Enemy", "StopPoint" })
                    map.Objects.Add(new PlacedObject { ObjectType = type, SubType = "", TileX = column, TileY = 8 });
                Maps.AddMap("worldmap", map);
                Editor = new FrostyPlatformer.States.EditorState(Services);
                OpenEditor();
                Confirm();
                ScrollAQuarterTile();
                Texts();

                bool drawn = column == 24;
                Assert.AreEqual(drawn ? 2 : 0, Rc.DrawnLines.Count(l => Same(l.Color, Green)), "start");
                Assert.AreEqual(drawn ? 8 : 4, Rc.DrawnLines.Count(l => Same(l.Color, Gold)), "ramen och målet");
                CollectionAssert.AreEqual(drawn ? new[] { "E", "?", "JX" } : System.Array.Empty<string>(),
                    Rc.DrawnTexts.Where(t => t.Text is "E" or "?" or "JX").Select(t => t.Text).ToArray());
            }
        }

        [TestMethod]
        public void Collision_UnderThePanel_IsNotDrawn()
        {
            var map = Map(60, 60);
            for (int i = 0; i < map.AttributeIndex.Length; i++) map.AttributeIndex[i] = 1;
            OpenEditorWith(map);
            Press(down => Input.IsEditorToggleCollision = down);
            ScrollAQuarterTile();
            Texts();

            var red = Rc.FilledRects.Where(r => Same(r.Color, new RenderColor(220, 50, 50, 100))).ToArray();
            Assert.AreEqual(24 * Tile - 4, red.Max(r => r.X));
            Assert.IsTrue(red.Max(r => r.Y) >= ScreenHeight - Tile, "Hela höjden ska täckas.");
            Assert.IsTrue(red.Min(r => r.X) <= 0 && red.Min(r => r.Y) <= 0);
        }

        /// <summary>I ett smalt fönster kapas statusraderna där panelen börjar.</summary>
        [TestMethod]
        [DataRow(246, "[TILES] slot1 32x24 ")]
        [DataRow(244, "[TILES] slot1 32x24")]
        public void Status_IsCutAtThePanel(int screenWidth, string expected)
        {
            Context.ScreenWidth = screenWidth;
            OpenEditorWith(32, 24);

            Assert.AreEqual(expected, Status()[0]);
        }

        /// <summary>Meddelanden syns två sekunder även i listan och i dialogen.</summary>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void Message_ShowsForTwoSeconds_InListAndDialog(bool inDialog)
        {
            const string Message = "Saved: UserMaps/slot1.json";
            OpenEditorWith(32, 24);
            Save();
            Load();
            if (inDialog) { Down(); Confirm(); }
            Step(110);
            AssertShown(Message);
            Step(12);
            AssertNotShown(Message);
        }

        // ── Hjälpmetoder ─────────────────────────────────────────────────────────

        private void ScrollAQuarterTile()
        {
            Input.IsEditorScrollRight = Input.IsEditorScrollDown = true;
            Editor.Update(Context, QuarterTile);
            Input.IsEditorScrollRight = Input.IsEditorScrollDown = false;
            Step();
        }

        private string GridColumns()
        {
            Texts();
            return string.Join(" ", Rc.DrawnLines.Where(l => Same(l.Color, RenderColor.DarkGrey) && l.X1 == l.X2 && l.Y1 == 0 && l.Y2 == ScreenHeight).Select(l => l.X1));
        }

        private string GridRows()
        {
            Texts();
            return string.Join(" ", Rc.DrawnLines.Where(l => Same(l.Color, RenderColor.DarkGrey) && l.Y1 == l.Y2 && l.X1 == 0 && l.X2 == MapAreaWidth).Select(l => l.Y1));
        }

        private static bool Same(RenderColor a, RenderColor b) => (a.R, a.G, a.B, a.A) == (b.R, b.G, b.B, b.A);
    }
}
