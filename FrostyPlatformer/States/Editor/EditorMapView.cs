#nullable enable
using System;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Rendering;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Ritar banan i kartområdet: tiles, ram, rutnät, kollision, föremålens märken och markörens ruta.
    /// width är kartområdets bredd. Det som börjar till höger om det ritas inte, där ligger panelen.
    /// </summary>
    internal sealed class EditorMapView
    {
        private const int TileSize = GameConstants.TileSize;
        private const int Arm      = TileSize / 2 - 1;   // kryssets och diamantens armar

        private static readonly RenderColor FrameColor     = new(255, 200, 0,   230);
        private static readonly RenderColor SolidColor     = new(220, 50,  50,  100);
        private static readonly RenderColor SpawnColor     = new(50,  220, 80,  200);
        private static readonly RenderColor GoalColor      = new(255, 200, 0,   230);
        private static readonly RenderColor PickupColor    = new(0,   210, 200, 210);
        private static readonly RenderColor EnemyColor     = new(220, 60,  60,  210);
        private static readonly RenderColor StopPointColor = new(180, 80,  220, 220);

        private readonly IRenderContext   _rc;
        private readonly ITileMapRenderer _tileRenderer;

        public EditorMapView(IRenderContext rc, ITileMapRenderer tileRenderer)
        {
            _rc           = rc;
            _tileRenderer = tileRenderer;
        }

        // ── Banan ────────────────────────────────────────────────────────────────

        public void DrawMap(EditorMap map, CameraView cam, int width, int height, bool showSolid)
        {
            DrawTiles(map, cam);
            DrawMapFrame(map, cam, width, height);
            if (showSolid) DrawSolid(map, cam, width);
            DrawGrid(cam, width, height);
        }

        private void DrawTiles(EditorMap map, CameraView cam)
        {
            foreach (var call in _tileRenderer.GetDrawCalls(cam, map.Tiles))
                _rc.DrawPartialSprite(SpriteId.MapTileSheet,
                    call.ScreenX, call.ScreenY,
                    call.SpriteX, call.SpriteY,
                    call.TileWidth, call.TileHeight);
        }

        private void DrawMapFrame(EditorMap map, CameraView cam, int width, int height)
        {
            var (mapLeft,  mapTop)    = EditorMath.TileToScreen(0, 0, cam);
            var (mapRight, mapBottom) = EditorMath.TileToScreen(map.Level.Width, map.Level.Height, cam);

            int left   = Math.Max(mapLeft,   0);
            int top    = Math.Max(mapTop,    0);
            int right  = Math.Min(mapRight,  width  - 1);
            int bottom = Math.Min(mapBottom, height - 1);
            if (left > right || top > bottom) return;

            _rc.DrawFrame(left, top, right - left + 1, bottom - top + 1, FrameColor);
        }

        // Rutnätet och kollisionen räknar ut platsen på samma sätt som TileMapRenderer, annars hamnar de
        // en punkt fel mot rutorna när kameran står mellan två rutor.
        private void DrawGrid(CameraView cam, int width, int height)
        {
            for (int column = -1; column <= cam.VisibleTilesX + 1; column++)
            {
                int x = (int)(column * TileSize - cam.TileOffsetX);
                if (x >= 0 && x <= width) _rc.DrawLine(x, 0, x, height, RenderColor.DarkGrey);
            }

            for (int row = -1; row <= cam.VisibleTilesY + 2; row++)
            {
                int y = (int)(row * TileSize - cam.TileOffsetY);
                if (y >= 0 && y <= height) _rc.DrawLine(0, y, width, y, RenderColor.DarkGrey);
            }
        }

        private void DrawSolid(EditorMap map, CameraView cam, int width)
        {
            for (int column = -1; column < cam.VisibleTilesX + 1; column++)
            {
                for (int row = -1; row < cam.VisibleTilesY + 2; row++)
                {
                    if (!map.Tiles.GetSolid((int)(column + cam.OffsetX), (int)(row + cam.OffsetY))) continue;

                    int x = (int)(column * TileSize - cam.TileOffsetX);
                    int y = (int)(row    * TileSize - cam.TileOffsetY);
                    if (x < width) _rc.FillRect(x, y, TileSize, TileSize, SolidColor);
                }
            }
        }

        // ── Märken ───────────────────────────────────────────────────────────────

        /// <summary>Ritar start, mål, energi (E), fiender (första bokstaven) och på världskartan stoppunkter.</summary>
        public void DrawMarkers(EditorMap map, CameraView cam, int width)
        {
            DrawSpawn(map, cam, width);
            DrawGoal(map, cam, width);
            DrawObjects(map, cam, width, PlacedObjectNames.Pickup, PickupColor, margin: 4, textGap: 1, _ => "E");
            DrawObjects(map, cam, width, PlacedObjectNames.Enemy,  EnemyColor,  margin: 1, textGap: 2,
                enemy => enemy.SubType.Length > 0 ? enemy.SubType[..1] : "?");
            if (DevConfig.WorldMapEditor)
                DrawObjects(map, cam, width, EditorMap.StopPoint, StopPointColor, margin: 1, textGap: 2, StopPointLabel);
        }

        // Grönt kryss.
        private void DrawSpawn(EditorMap map, CameraView cam, int width)
        {
            if (!map.Level.HasSpawn) return;
            if (MarkerCenter(map.Level.SpawnX, map.Level.SpawnY, cam, width) is not var (x, y)) return;

            _rc.DrawLine(x - Arm, y,       x + Arm, y,       SpawnColor);
            _rc.DrawLine(x,       y - Arm, x,       y + Arm, SpawnColor);
        }

        // Gul diamant.
        private void DrawGoal(EditorMap map, CameraView cam, int width)
        {
            var goal = map.Goal;
            if (goal == null || MarkerCenter(goal.TileX, goal.TileY, cam, width) is not var (x, y)) return;

            _rc.DrawLine(x,       y - Arm, x + Arm, y,       GoalColor);
            _rc.DrawLine(x + Arm, y,       x,       y + Arm, GoalColor);
            _rc.DrawLine(x,       y + Arm, x - Arm, y,       GoalColor);
            _rc.DrawLine(x - Arm, y,       x,       y - Arm, GoalColor);
        }

        private static (int X, int Y)? MarkerCenter(int tileX, int tileY, CameraView cam, int width)
        {
            var (x, y) = EditorMath.TileToScreen(tileX, tileY, cam);
            return x < width ? (x + TileSize / 2, y + TileSize / 2) : null;
        }

        // En fylld ruta med en kort text för varje föremål av sorten.
        private void DrawObjects(EditorMap map, CameraView cam, int width, string type,
                                 RenderColor color, int margin, int textGap, Func<PlacedObject, string> label)
        {
            foreach (var obj in map.Level.Objects)
            {
                if (obj.ObjectType != type) continue;

                var (x, y) = EditorMath.TileToScreen(obj.TileX, obj.TileY, cam);
                if (x >= width) continue;

                _rc.FillRect(x + margin, y + margin, TileSize - margin * 2, TileSize - margin * 2, color);
                _rc.DrawText(label(obj), x + margin + textGap, y + margin + textGap);
            }
        }

        private static string StopPointLabel(PlacedObject stop) => stop.SubType switch
        {
            ""                => "JX",   // junction, korsning
            MapName.MapOne    => "1",
            MapName.MapTwo    => "2",
            MapName.MapThree  => "3",
            MapName.MapFour   => "4",
            MapName.MapFive   => "5",
            MapName.MapSix    => "6",
            MapName.MapSeven  => "7",
            MapName.MapEight  => "8",
            MapName.MapNine   => "9",
            MapName.MapTen    => "10",
            _                 => "?"
        };

        // ── Markören ─────────────────────────────────────────────────────────────

        /// <summary>Ritar en vit ram runt rutan under markören.</summary>
        public void DrawCursor(int tileX, int tileY, CameraView cam)
        {
            var (x, y) = EditorMath.TileToScreen(tileX, tileY, cam);
            _rc.DrawFrame(x, y, TileSize, TileSize, RenderColor.White);
        }
    }
}
