#nullable enable
using System;
using System.IO;
using FrostyPlatformer.Core;
using FrostyPlatformer.Global;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.Models;
using FrostyPlatformer.Rendering;
using FrostyPlatformer.Systems;

namespace FrostyPlatformer.States
{
    /// <summary>
    /// Den inbyggda level editorn. Arbetar bara mot UserMaps/, spelets egna banor rörs aldrig.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: State Machine (konkret tillstånd) och Mediator
    ///
    /// MOTIVERING:
    /// Som ett vanligt IGameState behöver GameStateManager inte veta något särskilt om editorn.
    /// Den här klassen bestämmer ordningen i varje bild, var kameran står och allt som rör flera delar på
    /// en gång: öppna och spara banor, provspela och lämna. Resten sköter delarna, som inte känner till
    /// den här klassen.
    ///
    /// ANVÄNDNING:
    /// Skapas av MenuState. Var man ändrar vad:
    ///   EditorTools      lägen, sorter och vad ett klick på banan gör
    ///   EditorSidebar    paletten och knapparna till höger
    ///   EditorMapView    hur banan och föremålen ritas
    ///   EditorStatusBar  texten överst
    ///   EditorMapList    listan med platser
    ///   NewMapDialog     storlekar och tilesheet för en ny bana
    ///   EditorMusic      musiken
    ///   EditorCursor     mus och spak
    ///   EditorMap        den öppna banan
    /// </remarks>
    internal sealed class EditorState : IGameState
    {
        private const float ScrollSpeed = 8.0f;   // rutor i sekunden
        private const string DiscardWarning = "Unsaved changes! Press again to discard.";

        private readonly GameServices    _services;
        private readonly IInputProvider  _input;
        private readonly IRenderContext  _rc;

        private readonly EditorCursor    _cursor;
        private readonly EditorTools     _tools   = new();
        private readonly EditorMusic     _music;
        private readonly EditorSidebar   _sidebar;
        private readonly EditorMapView   _view;
        private readonly EditorMessage   _message = new();
        private readonly EditorMapList   _list    = new();
        private readonly NewMapDialog    _newMap  = new();

        private EditorMap? _map;              // null tills den första banan öppnas
        private float      _scrollX, _scrollY; // rutan uppe till vänster som kameran är på väg till
        private CameraView _camera;           // det som ritas, räknas om en gång per bild

        private bool _exitWarned;      // varningen inför att lämna har visats
        private bool _discardWarned;   // varningen inför att byta bana har visats

        public EditorState(GameServices services)
        {
            _services = services;
            _input    = services.Input;
            _rc       = services.RenderContext;
            _cursor   = new EditorCursor(services.Input);
            _music    = new EditorMusic(services.Audio, services.Settings);
            _sidebar  = new EditorSidebar(services.RenderContext, _cursor, _tools, _music);
            _view     = new EditorMapView(services.RenderContext, services.TileRenderer);
        }

        /// <summary>Öppnar listan med platser. Efter provspelning är banan redan öppen, då är allt kvar som det var.</summary>
        public void Enter(GameContext context)
        {
            _cursor.MoveToMouse();

            if (_map == null) OpenMapList();
            else              RegisterTilesheet(_map);
        }

        public void Exit(GameContext context) { }

        // ── En bild ──────────────────────────────────────────────────────────────

        public void Update(GameContext context, float deltaTime)
        {
            _input.Poll();
            if (!_input.IsWindowFocused) return;

            _cursor.WatchMouse();
            _message.Tick(deltaTime);

            if (_input.IsCancelPressed)
            {
                if      (_newMap.IsOpen) CancelNewMap();
                else if (_list.IsOpen)   LeaveMapList(context);
                else                     RequestExit(context);
                return;
            }

            // L och N gör samma sak: en ny bana börjar på en tom plats i listan.
            if ((_input.IsEditorLoad || _input.IsEditorNew) && !_list.IsOpen && !_newMap.IsOpen) OpenMapList();

            if (_map != null) UpdateCamera(_map, context);

            if      (_list.IsOpen)   UpdateMapList(context);
            else if (_newMap.IsOpen) UpdateNewMap();
            else if (_map != null)   UpdateEditing(_map, context, deltaTime);
        }

        private void UpdateEditing(EditorMap map, GameContext context, float deltaTime)
        {
            _music.Update();
            _cursor.Move(deltaTime, context.ScreenWidth, context.ScreenHeight);
            Scroll(map, context, deltaTime);   // syns i nästa bild, markören räknar med den kamera som visas nu

            if (_input.IsEditorSave) HandleSave(map);
            _tools.HandleKeys(_input);

            if (_input.IsEditorPreviewPlay)
            {
                HandlePreviewPlay(map, context);
                return;
            }

            int mapAreaWidth = MapAreaWidth(context);
            if (_cursor.X < mapAreaWidth)
            {
                var (x, y) = EditorMath.ScreenToTile(_cursor.X, _cursor.Y, _camera);
                _tools.Use(map, _cursor, x, y);
                return;
            }

            switch (_sidebar.Click(mapAreaWidth))
            {
                case EditorCommand.Save:     HandleSave(map);                 break;
                case EditorCommand.OpenList: OpenMapList();                   break;
                case EditorCommand.Play:     HandlePreviewPlay(map, context); break;
                case EditorCommand.Exit:     RequestExit(context);            break;
            }
        }

        public void Draw(IRenderContext renderContext, GameContext context)
        {
            int mapAreaWidth = MapAreaWidth(context), width = context.ScreenWidth, height = context.ScreenHeight;
            bool isEditing   = !_list.IsOpen && !_newMap.IsOpen;

            if (_map != null)
            {
                _view.DrawMap(_map, _camera, mapAreaWidth, height, showSolid: isEditing && _tools.Mode == EditorMode.Collision);
                if (isEditing) DrawMarkersAndStatus(_map, mapAreaWidth, width);
                _sidebar.DrawPalette(mapAreaWidth, height);
                if (isEditing) _sidebar.DrawButtons(mapAreaWidth);
            }

            if (_list.IsOpen)   _list.Draw(_rc, width, height, _message.Visible);
            if (_newMap.IsOpen) _newMap.Draw(_rc, width, height, _message.Visible);
        }

        private void DrawMarkersAndStatus(EditorMap map, int mapAreaWidth, int screenWidth)
        {
            _view.DrawMarkers(map, _camera, mapAreaWidth);

            int x = -1, y = -1;
            if (_cursor.X < mapAreaWidth)
            {
                (x, y) = EditorMath.ScreenToTile(_cursor.X, _cursor.Y, _camera);
                _view.DrawCursor(x, y, _camera);
            }
            EditorStatusBar.Draw(_rc, map, _tools, x, y, mapAreaWidth, screenWidth, _message.Visible);
        }

        // ── Kameran ──────────────────────────────────────────────────────────────

        private static int MapAreaWidth(GameContext context) => context.ScreenWidth - EditorSidebar.Width;

        private static (int X, int Y) VisibleTiles(GameContext context)
            => (MapAreaWidth(context) / GameConstants.TileSize, context.ScreenHeight / GameConstants.TileSize);

        private void UpdateCamera(EditorMap map, GameContext context)
        {
            // Kameran siktar på mitten av bilden, men här räknas det från hörnet uppe till vänster.
            var (visibleX, visibleY) = VisibleTiles(context);
            _camera = _services.Camera.Calculate(
                _scrollX + visibleX / 2f, _scrollY + visibleY / 2f,
                map.Level.Width, map.Level.Height,
                MapAreaWidth(context), context.ScreenHeight);
        }

        private void Scroll(EditorMap map, GameContext context, float deltaTime)
        {
            float step = ScrollSpeed * deltaTime;
            if (_input.IsEditorScrollRight) _scrollX += step;
            if (_input.IsEditorScrollLeft)  _scrollX -= step;
            if (_input.IsEditorScrollDown)  _scrollY += step;
            if (_input.IsEditorScrollUp)    _scrollY -= step;

            var (visibleX, visibleY) = VisibleTiles(context);
            _scrollX = Math.Clamp(_scrollX, 0f, Math.Max(0f, map.Level.Width  - visibleX));
            _scrollY = Math.Clamp(_scrollY, 0f, Math.Max(0f, map.Level.Height - visibleY));
        }

        // ── Öppna och spara ──────────────────────────────────────────────────────

        private void OpenMap(EditorMap map)
        {
            _map     = map;
            _scrollX = 0f;
            _scrollY = 0f;
            RegisterTilesheet(map);
        }

        // Banans egen tilesheet, i den genomskinliga varianten. Annars syns inte bakgrunden vid provspel.
        private void RegisterTilesheet(EditorMap map)
        {
            string? path = _services.Assets.GetSpritePath(SpriteRef.TileSheetForTileset(map.Level.TilesetSource));
            if (path != null) _rc.RegisterSprite(SpriteId.MapTileSheet, path);
        }

        private void HandleSave(EditorMap map)
        {
            if (map.NeedsSpawn && !map.Level.HasSpawn)
            {
                _message.Show("No spawn set - place spawn (G) before saving!");
                return;
            }

            try
            {
                _services.UserMaps.Save(map.Id, map.Level);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Banan är kvar i editorn och räknas fortfarande som osparad, så det går att försöka igen.
                _message.Show($"Could not save '{map.Id}'");
                return;
            }
            map.MarkSaved();
            _exitWarned = false;
            _message.Show($"Saved: UserMaps/{map.Id}.json");
        }

        // ── Listan med platser och dialogen för en ny bana ───────────────────────

        private void OpenMapList()
        {
            _discardWarned = false;
            _list.Open(_services.UserMaps.GetAvailableMapIds());
        }

        // Utan öppen bana finns inget att gå tillbaka till, då lämnar man editorn.
        private void LeaveMapList(GameContext context)
        {
            if (_map == null) GoToMenu(context);
            else              _list.Close();
        }

        private void UpdateMapList(GameContext context)
        {
            var row = _list.Update(_input);
            if (row == null) return;

            if (row.MapId == null)
            {
                LeaveMapList(context);
            }
            else if (row.IsEmpty)
            {
                _discardWarned = false;
                _list.Close();
                _newMap.Open(row.MapId);
            }
            else if (MayDiscardChanges())
            {
                var level = _services.UserMaps.Load(row.MapId);
                if (level == null)
                {
                    _message.Show($"Could not load '{row.MapId}'");   // listan är kvar, så det går att välja en annan
                    return;
                }

                OpenMap(new EditorMap(row.MapId, level));
                _list.Close();
                _tools.Select(EditorMode.Tiles);
            }
        }

        private void UpdateNewMap()
        {
            switch (_newMap.Update(_input))
            {
                case NewMapDialog.Answer.Create when MayDiscardChanges():
                    OpenMap(EditorMap.CreateNew(_newMap.MapId, _newMap.Width, _newMap.Height, _newMap.Tileset));
                    _newMap.Close();
                    _tools.Select(EditorMode.Tiles);
                    _message.Show($"New map '{_newMap.MapId}' created - save to keep it.");
                    break;

                case NewMapDialog.Answer.Back:
                    CancelNewMap();
                    break;
            }
        }

        private void CancelNewMap()
        {
            _newMap.Close();
            OpenMapList();
        }

        /// <summary>
        /// Varnar om den öppna banan är osparad. Nästa försök går igenom bara medan just den varningen syns.
        /// Har den slocknat, eller har listan eller dialogen öppnats på nytt, ställs frågan igen.
        /// </summary>
        private bool MayDiscardChanges()
        {
            bool confirmed = _discardWarned && _message.Visible == DiscardWarning;
            if (_map is not { IsDirty: true } || confirmed) return true;

            _message.Show(DiscardWarning);
            _discardWarned = true;
            return false;
        }

        // ── Lämna ────────────────────────────────────────────────────────────────

        private void RequestExit(GameContext context)
        {
            // Ett andra försök räknas bara så länge ett meddelande syns. Har det slocknat ställs frågan igen.
            bool confirmed = _exitWarned && _message.Visible != null;
            if (_map is { IsDirty: true } && !confirmed)
            {
                _message.Show("Unsaved changes! Press again to exit.");
                _exitWarned = true;
                return;
            }
            _exitWarned = false;
            _music.Stop();
            GoToMenu(context);
        }

        private void GoToMenu(GameContext context)
        {
            context.MenuNavigation = Enum.MenuState.StartMenu;
            _services.StateManager.Transition(new MenuState(_services), context);
        }

        // ── Provspela ────────────────────────────────────────────────────────────

        /// <summary>Provspelar banan som den är nu, även osparad. GameplayState kommer sedan tillbaka hit.</summary>
        private void HandlePreviewPlay(EditorMap map, GameContext context)
        {
            const int HeroHealth       = 9;
            const int FirstUserMapCoin = 1000;   // UserMap numrerar energin härifrån

            if (!map.Level.HasSpawn)
            {
                _message.Show("Preview: no spawn - place spawn (G)");
                return;
            }
            if (!map.Level.HasGoal)
            {
                _message.Show("Preview: no goal - place goal (T)");
                return;
            }

            var level = new UserMap(map.Level, map.Id, _services.Assets, _services.EffectsRandom, _services.Script);

            var hero = context.Player!;
            hero.px     = map.Level.SpawnX;
            hero.py     = map.Level.SpawnY;
            hero.vx     = 0f;
            hero.vy     = 0f;
            hero.Health = HeroHealth;

            // Annars tar GameplayState bort den energi som plockades i förra provspelningen.
            context.CollectedEnergiIds.RemoveWhere(id => id >= FirstUserMapCoin);

            context.ActiveObjects.Clear();
            context.ActiveObjects.Add(hero);
            level.PopulateDynamics(context.ActiveObjects);

            context.CurrentLevel        = level;
            context.IsPreviewMode       = true;
            context.PreviewReturnState  = this;
            context.UserMapRunStartTime = context.GameTotalTime;

            RegisterTilesheet(map);
            _music.Pause();
            _services.StateManager.Transition(new GameplayState(_services), context);
        }
    }
}
