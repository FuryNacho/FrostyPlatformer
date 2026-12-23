#nullable enable
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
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
    /// Skriver trace.csv (en rad per bild) och sparar skärmdumpar.
    /// </summary>
    internal sealed class ScriptedGame : FrostyPlatformer.Program
    {
        private const int PixelHashInterval = 10;   // hasha skärmen var tionde bild — varje bild vore onödigt långsamt
        private const int TapDownFrames     = 2;
        private const int TapUpFrames       = 6;    // menyerna kräver att alla knappar släpps mellan tryck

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

        public List<string> Failures { get; } = new();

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
            => new(() => true, () => new KeyboardState(_keys), () => default, () => default);

        protected override void Update(GameTime gameTime)
        {
            if (!_started) { _started = true; Start(); }

            while (_framesLeft == 0)
            {
                if (_next >= _scenario.Steps.Count) { Exit(); return; }
                Run(_scenario.Steps[_next++]);
            }

            if (_framesLeft == _releaseAfter) _keys = Array.Empty<Keys>();
            _framesLeft--;
            if (_god) Context.Player!.Health = Context.Player.MaxHealth;

            _frame++;
            base.Update(new GameTime(_frameTime * _frame, _frameTime));
        }

        protected override void Draw(GameTime gameTime)
        {
            base.Draw(gameTime);
            if (_frame > 0) WriteTrace();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _trace.Dispose();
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
                case "wait":    Press(Array.Empty<Keys>(), step.Int(0), 0);                       break;
                case "hold":    Press(step.Keys(0), step.Int(1), 0);                              break;
                case "tap":     Press(step.Keys(0), TapDownFrames + TapUpFrames, TapUpFrames);    break;
                case "god":     _god = step.Args[0] == "on";                                      break;
                case "bosshit": Context.BossPhase!.TakeHit(step.Int(0));                          break;
                case "shot":    SaveShot(step.Args[0]);                                           break;
                case "expect":  Expect(step);                                                     break;
                default: throw new FormatException($"Okänt kommando, {step}");
            }
        }

        private void Press(Keys[] keys, int frames, int releaseAfter)
        {
            _keys         = keys;
            _framesLeft   = frames;
            _releaseAfter = releaseAfter;
        }

        private void Expect(Step step)
        {
            string actual = step.Args[0] switch
            {
                "state" => StateName,
                "map"   => Context.CurrentLevel!.Name,
                "act"   => Context.BossPhase?.CurrentAct.ToString() ?? "-",
                "count" => Context.ActiveObjects.Count(o => o.GetType().Name == step.Args[1]).ToString(),
                _       => throw new FormatException($"Okänd kontroll, {step}"),
            };
            string wanted = step.Args[^1];
            if (!string.Equals(actual, wanted, StringComparison.OrdinalIgnoreCase))
                Failures.Add($"{step} -> var {actual} (bild {_frame})");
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
            return Hash(MemoryMarshal.AsBytes(data.AsSpan()));
        }

        private static string Num(float value) => value.ToString("R", CultureInfo.InvariantCulture);
        private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes), 0, 6);
    }
}
