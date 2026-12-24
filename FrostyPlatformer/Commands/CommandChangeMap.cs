#nullable enable
using System;

namespace FrostyPlatformer.Commands
{
    /// <summary>
    /// Ett kartbyte som väntar på sin tur i kommandokön.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Command
    ///
    /// MOTIVERING:
    /// En portal får inte byta karta direkt. Då töms objektlistan medan spelloopen går igenom den.
    ///
    /// ANVÄNDNING:
    /// Skapas och körs av ScriptSystem. Banorna anropar IScriptSystem.QueueMapChange.
    /// </remarks>
    public class CommandChangeMap
    {
        private readonly Action<string, float, float> _changeMap;
        private readonly string _mapName;
        private readonly float _x;
        private readonly float _y;

        /// <param name="changeMap">Det som byter karta på riktigt: kartans namn och hjältens ruta.</param>
        public CommandChangeMap(Action<string, float, float> changeMap, string mapName, float x, float y)
        {
            _changeMap = changeMap;
            _mapName   = mapName;
            _x         = x;
            _y         = y;
        }

        /// <summary>Sant när kommandot är klart och kan tas bort ur kön.</summary>
        public bool Completed { get; private set; }

        /// <summary>Byter karta. Kommandot är klart direkt efteråt.</summary>
        public void Start()
        {
            _changeMap(_mapName, _x, _y);
            Complete();
        }

        /// <summary>Markerar kommandot som klart. Har det inte körts än så körs det aldrig.</summary>
        public void Complete() => Completed = true;
    }
}
