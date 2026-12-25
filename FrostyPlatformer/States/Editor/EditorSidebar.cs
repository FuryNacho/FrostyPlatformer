#nullable enable
using System;
using System.Collections.Generic;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Rendering;

namespace FrostyPlatformer.States
{
    /// <summary>Det som panelen ber EditorState göra.</summary>
    internal enum EditorCommand { None, Save, OpenList, Play, Exit }

    /// <summary>
    /// Fältet till höger om banan: paletten med tiles överst och knapparna under.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Command (som returvärde)
    ///
    /// MOTIVERING:
    /// Tile, läge, sort och ljud ändrar panelen direkt. Spara, öppna listan, provspela och lämna rör hela
    /// editorn, så dem lämnar Click tillbaka som ett kommando. Då behöver panelen inte känna till EditorState.
    ///
    /// ANVÄNDNING:
    /// left är där fältet börjar, alltså kartområdets bredd. Knapparna byggs om vid varje ritning och klick
    /// med samma metod, så att det som syns och det som går att klicka på aldrig skiljer sig åt.
    /// </remarks>
    internal sealed class EditorSidebar
    {
        private const int TileSize     = GameConstants.TileSize;
        private const int Padding      = 2;
        private const int PaletteTiles = GameConstants.TileSheetColumns * TileSize;

        public const int Width = PaletteTiles + Padding * 2;

        private const int ButtonsTop   = Padding + GameConstants.TileSheetRows * TileSize + 2;
        private const int ColumnWidth  = PaletteTiles / 2;
        private const int RowHeight    = 11;
        private const int GroupGap     = 3;
        private const int SoundGap     = 10;   // ljudet hör inte till de andra knapparna och står för sig

        private static readonly RenderColor HoverColor = new(255, 220, 0, 200);

        // Högst fyra tecken, annars ryms de inte i två kolumner.
        private static readonly (EditorMode Mode, string Label)[] ModeButtons =
        {
            (EditorMode.Tiles,     "Tile"),
            (EditorMode.Collision, "Coll"),
            (EditorMode.Spawn,     "Spwn"),
            (EditorMode.Goal,      "Goal"),
            (EditorMode.Pickup,    "Item"),
            (EditorMode.Enemy,     "Enmy"),
        };

        private static readonly (EditorCommand Command, string Label)[] CommandButtons =
        {
            (EditorCommand.Save,     "Save"),
            (EditorCommand.OpenList, "Load"),
            (EditorCommand.Play,     "Play"),
            (EditorCommand.Exit,     "Back"),
        };

        private readonly record struct Button(int X, int Y, int Width, string Label, bool Active, Func<EditorCommand> Click)
        {
            public const int Height = RowHeight - 1;
            public bool Contains(int x, int y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
        }

        private readonly IRenderContext _rc;
        private readonly EditorCursor   _cursor;
        private readonly EditorTools    _tools;
        private readonly EditorMusic    _music;

        public EditorSidebar(IRenderContext rc, EditorCursor cursor, EditorTools tools, EditorMusic music)
        {
            _rc     = rc;
            _cursor = cursor;
            _tools  = tools;
            _music  = music;
        }

        // ── Klicka ───────────────────────────────────────────────────────────────

        /// <summary>Hanterar ett klick vid markören. Svaret är det som panelen inte kan göra själv.</summary>
        public EditorCommand Click(int left)
        {
            if (!_cursor.PrimaryPressed) return EditorCommand.None;

            // Tiles går bara att välja när man ritar, men paletten syns alltid. Ett klick i marginalen till vänster
            // eller ovanför räknas till närmaste tile, fast den inte får gul ram när man pekar där.
            var (x, y) = CursorInPalette(left);
            if (_tools.Mode == EditorMode.Tiles && TileAt(Math.Max(0, x), Math.Max(0, y)) is { } tile) _tools.SelectedTile = tile;

            foreach (var button in Buttons(left))
                if (button.Contains(_cursor.X, _cursor.Y)) return button.Click();
            return EditorCommand.None;
        }

        private (int X, int Y) CursorInPalette(int left) => (_cursor.X - left - Padding, _cursor.Y - Padding);

        private static int? TileAt(int x, int y)
        {
            if (x < 0 || y < 0) return null;

            int column = x / TileSize;
            int row    = y / TileSize;
            if (column >= GameConstants.TileSheetColumns || row >= GameConstants.TileSheetRows) return null;
            return row * GameConstants.TileSheetColumns + column;
        }

        private List<Button> Buttons(int left)
        {
            var buttons = new List<Button>();
            int x = left + Padding;
            int y = ButtonsTop;

            // Två knappar per rad, uppifrån och ned.
            void AddHalf(int index, string label, bool active, Func<EditorCommand> click)
                => buttons.Add(new Button(x + index % 2 * ColumnWidth, y + index / 2 * RowHeight, ColumnWidth - 1, label, active, click));
            void AddWide(string label, bool active, Action click)
                => buttons.Add(new Button(x, y, PaletteTiles, label, active, () => { click(); return EditorCommand.None; }));

            int modes = 0;
            void AddMode(EditorMode mode, string label)
                => AddHalf(modes++, label, _tools.Mode == mode, () => { _tools.Select(mode); return EditorCommand.None; });
            foreach (var (mode, label) in ModeButtons) AddMode(mode, label);
            if (DevConfig.WorldMapEditor) AddMode(EditorMode.StopPoint, "Stop");
            y += (modes + 1) / 2 * RowHeight + GroupGap;

            if (_tools.HasSubTypes)
            {
                AddWide(EditorDrawing.FitText(_tools.SubTypeLabel, PaletteTiles), false, () => _tools.CycleSubType(+1));
                y += RowHeight + GroupGap;
            }

            for (int i = 0; i < CommandButtons.Length; i++)
            {
                var (command, label) = CommandButtons[i];
                AddHalf(i, label, false, () => command);
            }
            y += (CommandButtons.Length + 1) / 2 * RowHeight + SoundGap;

            AddWide(_music.IsOn ? "Sound On" : "Sound Off", _music.IsOn, _music.Toggle);
            return buttons;
        }

        // ── Rita ─────────────────────────────────────────────────────────────────

        /// <summary>Ritar fältets bakgrund och paletten. Vald tile får vit ram, den under markören gul.</summary>
        public void DrawPalette(int left, int screenHeight)
        {
            var (cursorX, cursorY) = CursorInPalette(left);
            int? hovered = TileAt(cursorX, cursorY);

            _rc.FillRect(left, 0, Width, screenHeight, RenderColor.DarkGrey);

            for (int row = 0; row < GameConstants.TileSheetRows; row++)
            {
                for (int column = 0; column < GameConstants.TileSheetColumns; column++)
                {
                    int tile = row * GameConstants.TileSheetColumns + column;
                    int x    = left + Padding + column * TileSize;
                    int y    = Padding + row * TileSize;

                    _rc.DrawPartialSprite(SpriteId.MapTileSheet, x, y, column * TileSize, row * TileSize, TileSize, TileSize);

                    if      (tile == _tools.SelectedTile) _rc.DrawFrame(x, y, TileSize, TileSize, RenderColor.White);
                    else if (tile == hovered)             _rc.DrawFrame(x, y, TileSize, TileSize, HoverColor);
                }
            }
        }

        /// <summary>Ritar knapparna. Det som är på fylls, och den under markören får gul ram.</summary>
        public void DrawButtons(int left)
        {
            foreach (var button in Buttons(left))
            {
                var fill  = button.Active ? new RenderColor(70, 110, 170, 255) : new RenderColor(40, 40, 40, 255);
                var frame = button.Active ? RenderColor.White : new RenderColor(110, 110, 110, 255);
                if (button.Contains(_cursor.X, _cursor.Y)) frame = HoverColor;

                _rc.FillRect(button.X, button.Y, button.Width, Button.Height, fill);
                _rc.DrawFrame(button.X, button.Y, button.Width, Button.Height, frame);
                _rc.DrawText(button.Label, button.X + 2, button.Y + 2);
            }
        }
    }
}
