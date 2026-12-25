#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using FrostyPlatformer.Engine.MonoGame;
using FrostyPlatformer.Global.GlobalNamespace;
using FrostyPlatformer.States;
using FrostyPlatformer.Systems;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace PlayTest
{
    /// <summary>
    /// Det riktiga spelet, men med tangenter från ett manus, fast tid och låst slump.
    /// Skriver trace.csv (en rad per bild), sound.csv (bilder där ett ljud startar eller stoppas) och sparar skärmdumpar.
    /// </summary>
    internal sealed class ScriptedGame : FrostyPlatformer.Program
    {
        private const int PixelHashInterval = 10;   // hasha skärmen var tionde bild — varje bild vore onödigt långsamt
        private const int TapDownFrames     = 2;
        private const int TapUpFrames       = 6;    // menyerna kräver att alla knappar släpps mellan tryck
        private const string PadPrefix      = "pad.";

        // Sparplatsernas datum visas på skärmen. Låses så att körningar olika dagar blir lika.
        private static readonly DateTime SaveDate = new DateTime(2020, 1, 1);

        private readonly Scenario     _scenario;
        private readonly string       _outDir;
        private readonly StreamWriter _trace;
        private readonly TimeSpan     _frameTime;

        private Keys[] _keys = Array.Empty<Keys>();
        private int    _next;            // nästa manusrad
        private int    _framesLeft;      // bilder kvar av pågående wait/hold/tap
        private int    _releaseAfter;    // tap: släpp tangenterna när så här många bilder återstår
        private int    _frame;
        private bool   _started;
        private bool   _god;
        private Point  _mouse;           // i spelets pixlar (480x270)
        private bool   _leftButton, _rightButton;
        private bool      _padConnected; // blir sant första gången manuset rör handkontrollen
        private Vector2   _stick;        // vänster spak, -1 till 1, uppåt är plus
        private Buttons[] _padButtons = Array.Empty<Buttons>();
        private MonoGameInputProvider _input = null!;
        private SoundLog _sound = null!;

        public List<string> Failures { get; } = new();
        /// <summary>Falskt om körningen avbröts innan manuset var slut, till exempel om fönstret stängdes.</summary>
        public bool Completed { get; private set; }

        public ScriptedGame(Scenario scenario, string outDir)
        {
            _scenario  = scenario;
            _outDir    = outDir;
            _frameTime = TimeSpan.FromSeconds(1.0 / scenario.Fps);
            _trace     = new StreamWriter(Path.Combine(outDir, "trace.csv"));
            _trace.WriteLine("frame,state,map,px,py,vx,vy,health,act,bosshealth,objects,objecthash,pixelhash");

            InactiveSleepTime = TimeSpan.Zero;   // kör i full fart även när fönstret ligger bakom
            ((GraphicsDeviceManager)Services.GetService(typeof(IGraphicsDeviceManager))).SynchronizeWithVerticalRetrace = false;
        }

        protected override MonoGameInputProvider CreateInput()
            => _input = new(() => true, () => new KeyboardState(_keys), ReadPad, ReadMouse);

        protected override void LoadContent()
        {
            base.LoadContent();
            _sound = SoundLog.Install(GameServices, Path.Combine(_outDir, PlayTestMain.SoundFile));
        }

        private GamePadState ReadPad()
            => _padConnected ? new GamePadState(_stick, Vector2.Zero, 0f, 0f, _padButtons) : default;

        private MouseState ReadMouse()
        {
            if (_input == null) return default;   // spelet läser musen redan medan inmatningen skapas
            static ButtonState Button(bool down) => down ? ButtonState.Pressed : ButtonState.Released;
            // Spelet räknar om från fönstrets pixlar, så vi räknar åt andra hållet (mitt i pixeln).
            int x = _input.ViewportOffsetX + (int)((_mouse.X + 0.5f) * _input.ViewportScale);
            int y = _input.ViewportOffsetY + (int)((_mouse.Y + 0.5f) * _input.ViewportScale);
            return new MouseState(x, y, 0, Button(_leftButton), ButtonState.Released, Button(_rightButton),
                                  ButtonState.Released, ButtonState.Released);
        }

        protected override void Update(GameTime gameTime)
        {
            if (!_started) { _started = true; Start(); }

            while (_framesLeft == 0)
            {
                if (_next >= _scenario.Steps.Count) { Completed = true; Exit(); return; }
                Run(_scenario.Steps[_next++]);
            }

            if (_framesLeft == _releaseAfter) ReleaseAll();
            _framesLeft--;
            if (_god) Context.Player!.Health = Context.Player.MaxHealth;

            _frame++;
            base.Update(new GameTime(_frameTime * _frame, _frameTime));
            LockSaveDates();
            _sound.EndFrame(_frame, _frameTime.TotalSeconds);
        }

        private void LockSaveDates()
        {
            var slots = GameServices.Settings.SaveSlots;
            slots.SlotOne.DateTime = slots.SlotTwo.DateTime = slots.SlotThree.DateTime = SaveDate;
        }

        protected override void Draw(GameTime gameTime)
        {
            base.Draw(gameTime);
            if (_frame > 0) WriteTrace();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _trace.Dispose(); _sound?.Dispose(); }
            base.Dispose(disposing);
        }

        private void Start()
        {
            Step? start = _scenario.Start;
            if (start == null || start.Args[0] == "menu") return;

            GameServices.Reset();
            switch (start.Args[0])
            {
                case "map":
                    GameServices.ChangeMap(start.Args[1], start.Float(2), start.Float(3));
                    break;
                case "boss":
                    DevConfig.BossStartAct = System.Enum.Parse<BossAct>(start.Args[1], ignoreCase: true);
                    var (map, x, y) = GameServices.WorldMap.GetStageEntry(9)!.Value;
                    GameServices.ChangeMap(map, x, y);
                    break;
                default:
                    throw new FormatException($"Okänd start, {start}");
            }
            GameServices.StateManager.SetInitial(new GameplayState(GameServices), Context);
        }

        private void Run(Step step)
        {
            switch (step.Command)
            {
                case "wait":    Press("", step.Int(0), 0);                                        break;
                case "hold":    Press(step.Args[0], step.Int(1), 0);                              break;
                case "tap":     Press(step.Args[0], TapDownFrames + TapUpFrames, TapUpFrames);    break;
                case "mouse":   _mouse = new Point(step.Int(0), step.Int(1));                     break;
                case "stick":   _padConnected = true; _stick = new Vector2(step.Float(0), step.Float(1)); break;
                case "place":   Place(step.Float(0), step.Float(1));                              break;
                case "above":   Above(step.Args[0], step.Float(1), step.Args.Length > 2 ? step.Float(2) : 0f); break;
                case "health":  Context.Player!.Health = step.Int(0);                             break;
                case "god":     _god = step.Args[0] == "on";                                      break;
                case "bosshit": Context.BossPhase!.TakeHit(step.Int(0));                          break;
                case "shot":    SaveShot(step.Args[0]);                                           break;
                case "expect":  Expect(step);                                                     break;
                default: throw new FormatException($"Okänt kommando, {step}");
            }
        }

        // Flyttar hjälten direkt, så att ett manus slipper spela sig fram till det som ska visas.
        private void Place(float x, float y)
        {
            var hero = Context.Player!;
            hero.px = x;
            hero.py = y;
            hero.vx = hero.vy = 0f;
            GameServices.Camera.SnapTo(x, y);
        }

        // Flyttar hjälten ovanför (eller under, med minus) det första objektet av en sort, för träffar på det som rör sig.
        private void Above(string type, float height, float right)
        {
            var target = Context.ActiveObjects.First(o => o.GetType().Name == type && !o.Redundant);
            Place(target.px + right, target.py - height);
        }

        // buttons är tangenter med + emellan. lmouse och rmouse är musens knappar, pad.a och liknande är handkontrollens.
        private void Press(string buttons, int frames, int releaseAfter)
        {
            var names = buttons.Split('+', StringSplitOptions.RemoveEmptyEntries).ToList();
            _leftButton   = names.Remove("lmouse");
            _rightButton  = names.Remove("rmouse");
            _padButtons   = names.Where(IsPadButton).Select(n => System.Enum.Parse<Buttons>(n[PadPrefix.Length..], ignoreCase: true)).ToArray();
            _padConnected |= _padButtons.Length > 0;
            names.RemoveAll(IsPadButton);
            _keys         = names.Select(k => System.Enum.Parse<Keys>(k, ignoreCase: true)).ToArray();
            _framesLeft   = frames;
            _releaseAfter = releaseAfter;
        }

        private static bool IsPadButton(string name) => name.StartsWith(PadPrefix, StringComparison.OrdinalIgnoreCase);

        private void ReleaseAll()
        {
            _keys = Array.Empty<Keys>();
            _padButtons = Array.Empty<Buttons>();
            _leftButton = _rightButton = false;
        }

        private void Expect(Step step)
        {
            string[] args = step.Args;
            if (args[0] == "near") { ExpectNear(step); return; }

            var player = GameServices.Settings.ActivePlayer;
            string actual = args[0] switch
            {
                "state"    => StateName,
                "map"      => Context.CurrentLevel!.Name,
                "act"      => Context.BossPhase?.CurrentAct.ToString() ?? "-",
                "bosshealth" => Context.BossPhase?.BossHealth.ToString() ?? "-",
                "count"    => Context.ActiveObjects.Count(o => o.GetType().Name == args[1]).ToString(),
                "health"   => Context.Player!.Health.ToString(),
                "stage"    => player.StageCompleted.ToString(),
                "played"   => _sound.Starts(args[1]).ToString(),
                "energi"   => Context.CollectedEnergiIds.Count.ToString(),
                "saved"    => SavedSetting(args[1]),
                "usermap"  => GameServices.UserMaps.Load(args[1])?.Objects.Count(o => o.ObjectType == args[2]).ToString() ?? "-",
                "record"   => GameServices.UserMapScores.GetRecord(args[1])?.Handle ?? "-",
                "topscore" => GameServices.Score.GetList()[0].Handle,
                _          => throw new FormatException($"Okänd kontroll, {step}"),
            };
            if (!string.Equals(actual, args[^1], StringComparison.OrdinalIgnoreCase))
                Failures.Add($"{step} -> var {actual} (bild {_frame})");
        }

        // expect near Klassnamn x y tolerans: minst ett objekt av sorten finns så nära rutan.
        private void ExpectNear(Step step)
        {
            float x = step.Float(2), y = step.Float(3), tolerance = step.Float(4);
            var found = Context.ActiveObjects.Where(o => o.GetType().Name == step.Args[1]).ToList();
            if (found.Any(o => Math.Abs(o.px - x) <= tolerance && Math.Abs(o.py - y) <= tolerance)) return;

            string places = found.Count == 0 ? "inget sådant objekt"
                : string.Join(" ", found.Take(5).Select(o => FormattableString.Invariant($"({o.px:0.00}, {o.py:0.00})")));
            Failures.Add($"{step} -> var {places} (bild {_frame})");
        }

        // Läser från disken, så att det syns att inställningen verkligen sparades.
        private static string SavedSetting(string name)
        {
            string path = Path.Combine(AppContext.BaseDirectory, "Resources", "Settings", "settings.json");
            using var json = JsonDocument.Parse(File.ReadAllText(path));
            return json.RootElement.GetProperty(name).ToString();
        }

        private string StateName => GameServices.StateManager.Current!.GetType().Name;

        private void SaveShot(string name)
        {
            using var file = File.Create(Path.Combine(_outDir, name + ".png"));
            VirtualScreen.SaveAsPng(file, VirtualScreen.Width, VirtualScreen.Height);
        }

        private void WriteTrace()
        {
            var hero    = Context.Player!;
            var boss    = Context.BossPhase;
            var types   = Context.ActiveObjects.GroupBy(o => o.GetType().Name)
                                 .OrderBy(g => g.Key, StringComparer.Ordinal).Select(g => $"{g.Key}:{g.Count()}");
            var objects = Context.ActiveObjects.Select(o => FormattableString.Invariant($"{o.GetType().Name} {o.px:R} {o.py:R} {o.vx:R} {o.vy:R}"));
            string pixels = _frame % PixelHashInterval == 0 ? PixelHash() : "";

            _trace.WriteLine(string.Join(',', new[]
            {
                _frame.ToString(), StateName, Context.CurrentLevel!.Name,
                Num(hero.px), Num(hero.py), Num(hero.vx), Num(hero.vy), hero.Health.ToString(),
                boss?.CurrentAct.ToString() ?? "-", boss?.BossHealth.ToString() ?? "-",
                string.Join(' ', types),
                Hash(System.Text.Encoding.UTF8.GetBytes(string.Join('\n', objects))), pixels,
            }));
        }

        private string PixelHash()
        {
            var data = new Color[VirtualScreen.Width * VirtualScreen.Height];
            VirtualScreen.GetData(data);
            return ScreenHash(MemoryMarshal.Cast<Color, ulong>(data));
        }

        // Skärmen är 8 MB, så SHA256 tog det mesta av körtiden. Här räcker det att upptäcka ändringar:
        // FNV på 8 byte i taget, där rotationen sprider även de högsta bitarna.
        private static string ScreenHash(ReadOnlySpan<ulong> words)
        {
            ulong hash = 14695981039346656037;
            foreach (ulong word in words) hash = System.Numerics.BitOperations.RotateLeft((hash ^ word) * 1099511628211, 29);
            return hash.ToString("X16")[..12];
        }

        private static string Num(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes), 0, 6);
    }
}
