#nullable enable
using System;
using System.Collections.Generic;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Rendering;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Listan med platser där banor sparas. Håller reda på raderna och vilken som är markerad;
    /// vad som händer med den valda raden avgör EditorState.
    /// </summary>
    internal sealed class EditorMapList
    {
        private const int RowHeight = 10;
        private const int Left      = 16;
        private const int Top       = 24;

        /// <summary>En rad. MapId är null för Back.</summary>
        public sealed record Row(string Label, string? MapId, bool IsEmpty);

        private readonly List<Row> _rows = new();
        private int _selected;

        public bool IsOpen { get; private set; }

        /// <summary>Öppnar listan på första raden.</summary>
        /// <param name="savedMaps">De banor som finns sparade. Övriga platser visas som tomma.</param>
        public void Open(IEnumerable<string> savedMaps)
        {
            var saved = new HashSet<string>(savedMaps);
            _rows.Clear();
            if (DevConfig.WorldMapEditor) AddRow("World Map", MapName.WorldMap);
            for (int i = 1; i <= GameConstants.MaxUserMapSlots; i++) AddRow($"Slot {i}", $"slot{i}");
            _rows.Add(new Row("Back", null, IsEmpty: false));

            _selected = 0;
            IsOpen    = true;

            void AddRow(string name, string mapId)
            {
                bool isEmpty = !saved.Contains(mapId);
                _rows.Add(new Row($"{name}  [{(isEmpty ? "Empty" : mapId)}]", mapId, isEmpty));
            }
        }

        public void Close() => IsOpen = false;

        /// <summary>Flyttar markeringen. Svaret är raden som bekräftades, eller null.</summary>
        public Row? Update(IInputProvider input)
        {
            if (input.IsUpPressed)   _selected = Math.Max(0, _selected - 1);
            if (input.IsDownPressed) _selected = Math.Min(_rows.Count - 1, _selected + 1);

            // Ctrl+S ska inte ladda en bana, även om S någon gång blir en bekräfta-tangent igen.
            return input.IsConfirmPressed && !input.IsEditorSave ? _rows[_selected] : null;
        }

        public void Draw(IRenderContext rc, int screenWidth, int screenHeight, string? message)
        {
            rc.DimScreen(screenWidth, screenHeight);
            rc.DrawCentered("Select map to edit", screenWidth, 8);

            int y = Top;
            for (int i = 0; i < _rows.Count; i++, y += RowHeight)
                rc.DrawText((i == _selected ? "> " : "  ") + _rows[i].Label, Left, y);

            if (message != null) rc.DrawText(message, Left, y + RowHeight);
        }
    }
}
