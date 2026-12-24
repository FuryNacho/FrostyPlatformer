#nullable enable
using System;
using System.Collections.Generic;
using FrostyPlatformer.Commands;

namespace FrostyPlatformer.Systems
{
    /// <summary>
    /// Äger kommandokön: kartbyten som väntar på att bilden ska bli klar.
    /// </summary>
    /// <remarks>
    /// MÖNSTER: Command Queue
    ///
    /// MOTIVERING:
    /// Kön finns bara här. Den som lägger något i den behöver inte veta hur kartan byts,
    /// och den som kör den behöver inte veta vad som ligger i den.
    ///
    /// ANVÄNDNING:
    /// Skapas en gång i Program.Initialize, före banorna. Samma objekt går till banorna och till
    /// GameServices.Script, annars hamnar portalernas kartbyten i en kö som ingen kör.
    /// </remarks>
    public class ScriptSystem : IScriptSystem
    {
        private readonly Action<string, float, float> _changeMap;
        private readonly List<CommandChangeMap> _commands = new();

        /// <param name="changeMap">Det som byter karta på riktigt: kartans namn och hjältens ruta.</param>
        public ScriptSystem(Action<string, float, float> changeMap) => _changeMap = changeMap;

        /// <inheritdoc/>
        public void QueueMapChange(string mapName, float x, float y)
            => _commands.Add(new CommandChangeMap(_changeMap, mapName, x, y));

        /// <inheritdoc/>
        public void Tick()
        {
            if (_commands.Count == 0) return;

            // Ett klart kommando tas bort först nästa gång, så två i rad körs med en bild emellan.
            if (_commands[0].Completed) _commands.RemoveAt(0);
            else                        _commands[0].Start();
        }

        /// <inheritdoc/>
        public void CompleteCurrentCommand()
        {
            if (_commands.Count > 0) _commands[0].Complete();
        }
    }
}
