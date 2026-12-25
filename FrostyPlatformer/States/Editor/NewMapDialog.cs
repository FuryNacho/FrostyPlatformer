#nullable enable
using System;
using System.Linq;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Rendering;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Dialogen för en ny bana: bredd, höjd och tilesheet, och sedan Create eller Back.
    /// Värdena är kvar nästa gång den öppnas.
    /// </summary>
    internal sealed class NewMapDialog
    {
        public enum Answer { None, Create, Back }

        private const int WidthRow = 0, HeightRow = 1, TilesetRow = 2, CreateRow = 3, BackRow = 4, RowCount = 5;

        private const int TitleY     = 24;
        private const int RowsTop    = 48;
        private const int LineHeight = 14;

        private static readonly int[] Widths  = { 16, 20, 24, 32, 40, 48, 64, 80, 96, 128, 192, 256 };
        private static readonly int[] Heights = { 14, 16, 20, 24, 32, 40, 48, 64, 80, 96, 128, 192, 256 };

        private static readonly string[] PlayerTilesets =
        {
            "tilesheetspring.tsx", "tilesheetsummer.tsx",
            "tilesheetfall.tsx",   "tilesheetwinter.tsx",
            "tilesheetcustom.tsx"
        };
        private static readonly string[] AllTilesets = PlayerTilesets.Append("tilesheetwm.tsx").ToArray();

        private static string[] Tilesets => DevConfig.WorldMapEditor ? AllTilesets : PlayerTilesets;

        private int _widthIndex  = Array.IndexOf(Widths, 32);
        private int _heightIndex = Array.IndexOf(Heights, 24);
        private int _tilesetIndex;
        private int _row;

        public bool   IsOpen  { get; private set; }
        /// <summary>Platsen som den nya banan ska få.</summary>
        public string MapId   { get; private set; } = "";
        public int    Width   => Widths[_widthIndex];
        public int    Height  => Heights[_heightIndex];
        public string Tileset => Tilesets[_tilesetIndex];

        public void Open(string mapId)
        {
            MapId  = mapId;
            _row   = 0;
            IsOpen = true;
        }

        public void Close() => IsOpen = false;

        public Answer Update(IInputProvider input)
        {
            if (input.IsDownPressed)  _row = (_row + 1) % RowCount;
            if (input.IsUpPressed)    _row = (_row + RowCount - 1) % RowCount;
            if (input.IsRightPressed) ChangeValue(+1);
            if (input.IsLeftPressed)  ChangeValue(-1);

            // Ctrl+S ska inte bekräfta, av samma skäl som i listan.
            if (!input.IsConfirmPressed || input.IsEditorSave) return Answer.None;
            return _row switch
            {
                CreateRow => Answer.Create,
                BackRow   => Answer.Back,
                _         => Answer.None
            };
        }

        // Storlekarna stannar i ändarna, tilesheeten går runt.
        private void ChangeValue(int step)
        {
            switch (_row)
            {
                case WidthRow:   _widthIndex   = Math.Clamp(_widthIndex  + step, 0, Widths.Length  - 1); break;
                case HeightRow:  _heightIndex  = Math.Clamp(_heightIndex + step, 0, Heights.Length - 1); break;
                case TilesetRow: _tilesetIndex = (_tilesetIndex + step + Tilesets.Length) % Tilesets.Length; break;
            }
        }

        public void Draw(IRenderContext rc, int screenWidth, int screenHeight, string? message)
        {
            rc.DimScreen(screenWidth, screenHeight);
            rc.DrawCentered($"NEW MAP  ({MapId})", screenWidth, TitleY);

            // Etiketterna fylls ut till nio tecken så att värdena ligger i linje.
            string[] rows =
            {
                $"{"Width:",-9}< {Width} >",
                $"{"Height:",-9}< {Height} >",
                $"{"Tileset:",-9}< {ShortName(Tileset)} >",
                "Create",
                "Back"
            };

            // Raderna är vänsterställda, men blocket centreras efter den bredaste. Markören tar två tecken.
            int left = screenWidth / 2 - (rows.Max(r => r.Length) + 2) * GameConstants.FontCharWidth / 2;
            int y    = RowsTop;
            for (int i = 0; i < rows.Length; i++, y += LineHeight)
                rc.DrawText((i == _row ? "> " : "  ") + rows[i], left, y);

            if (message != null) rc.DrawCentered(message, screenWidth, y + 6);
        }

        // "tilesheetspring.tsx" -> "spring"
        private static string ShortName(string tileset) => tileset["tilesheet".Length..^".tsx".Length];
    }
}
