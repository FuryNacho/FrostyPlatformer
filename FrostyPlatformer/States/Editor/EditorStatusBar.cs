#nullable enable
using FrostyPlatformer.Models;
using FrostyPlatformer.Rendering;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Statusfältets fyra rader överst: läge och bana, rutan under markören, och vad de två knapparna gör.
    /// Tangenter och andra genvägar visas inte, allt går att nå med knapparna i panelen.
    /// </summary>
    internal static class EditorStatusBar
    {
        private const int Height = 44;
        private const int Left   = 2;

        private static readonly int[] RowTops = { 2, 12, 22, 33 };

        /// <param name="tileX">Rutan under markören. Mindre än 0 när markören är i panelen, och i den allra första bilden.</param>
        /// <param name="tileY">Rutan under markören, i höjdled.</param>
        /// <param name="width">Kartområdets bredd. Raderna kapas där, annars hamnar de under panelen.</param>
        public static void Draw(IRenderContext rc, EditorMap map, EditorTools tools, int tileX, int tileY,
                                int width, int screenWidth, string? message)
        {
            // Vänster musknapp är samma sak som A, och höger samma som X. Båda ryms inte på en rad.
            var (mode, primary, secondary) = tools.Mode switch
            {
                EditorMode.Collision => ("COL",   "solid", "clear"),
                EditorMode.Spawn     => ("SPAWN", "set",   "clear"),
                EditorMode.Goal      => ("GOAL",  "set",   "clear"),
                EditorMode.Pickup    => ("ITEM",  "add",   "del"),
                EditorMode.Enemy     => ("ENEMY", "add",   "del"),
                EditorMode.StopPoint => ("STOP",  "add",   "del"),
                _                    => ("TILES", "tile",  "erase")
            };

            string tile = tileX >= 0
                ? $"({tileX},{tileY}) id:{map.Tiles.GetIndex(tileX, tileY)}{(map.Tiles.GetSolid(tileX, tileY) ? "[S]" : "[O]")}"
                : "[palette]";

            string[] rows =
            {
                $"[{mode}] {map.Id}{(map.IsDirty ? "*" : "")} {map.Level.Width}x{map.Level.Height} b:{tools.SelectedTile}",
                $"{tile}  {ModeInfo(map, tools)}",
                tools.Undo ? $"A/LMB = {secondary} [UNDO]" : $"A/LMB = {primary}",
                $"X/RMB = {secondary}"
            };

            rc.FillRect(0, 0, screenWidth, Height, new RenderColor(0, 0, 0, 170));
            for (int i = 0; i < rows.Length; i++)
                rc.DrawText(EditorDrawing.FitText(rows[i], width - Left), Left, RowTops[i]);

            if (message != null) rc.DrawText(message, Left, Height + 1);
        }

        // Det som är relevant för verktyget: var starten eller målet är, eller hur många föremål banan har.
        private static string ModeInfo(EditorMap map, EditorTools tools) => tools.Mode switch
        {
            EditorMode.Goal      => map.Goal is { } goal ? $"g:({goal.TileX},{goal.TileY})" : "g:none",
            EditorMode.Pickup    => $"p:{map.Count(PlacedObjectNames.Pickup)}",
            EditorMode.Enemy     => $"e:{map.Count(PlacedObjectNames.Enemy)} {tools.SubTypeLabel}",
            EditorMode.StopPoint => $"sp:{map.Count(EditorMap.StopPoint)} [{tools.SubTypeLabel}]",
            _                    => map.Level.HasSpawn ? $"sp:({map.Level.SpawnX},{map.Level.SpawnY})" : "sp:none"
        };
    }
}
