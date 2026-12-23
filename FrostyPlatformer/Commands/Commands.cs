using FrostyPlatformer.Models.Objects;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace FrostyPlatformer.Commands
{
    public class Command
    {
        public Command()
        {
            Completed = false;
            Started = false;
        }

        public bool Completed { get; set; }
        public bool Started { get; set; }
        public Quest? Quest { get; set; }
        public virtual void Start() { }
        public virtual void Update(float elapsedTime) { }

        public virtual void AddQuest(Quest quest)
        {
        }

        //public static Program Engine { get; set; }
        public static Program Engine { get
            {
                return Core.Aggregate.Instance.ThisGame!;
            }
        }

    }

    public class ScriptProcessor
    {
        public ScriptProcessor()
        {
            UserControlEnabled = true;
        }

        private List<Command> listCommands { get; set; } = new List<Command>();

        public bool UserControlEnabled { get; set; }

        public virtual void AddCommand(Command cmd)
        {
            listCommands.Add(cmd);
        }

        public void ProcessCommands(float elapsedTime)
        {
            UserControlEnabled = listCommands.Count == 0;

            if (!UserControlEnabled)
            {
                var cmd = listCommands[0];
                if (!cmd.Completed)
                {
                    if (!cmd.Started)
                    {
                        cmd.Start();
                        cmd.Started = true;
                    }
                    else
                    {
                        cmd.Update(elapsedTime);
                    }
                }
                else
                {
                    listCommands.RemoveAt(0);
                }
            }
        }

        public void CompletedCommand()
        {
            if (listCommands.Count > 0)
                listCommands[0].Completed = true;
        }
    }


    public class CommandChangeMap : Command
    {
        public CommandChangeMap(string mapName, float mapPosX, float mapPosY)
        {
            MapName = mapName;
            MapPosX = mapPosX;
            MapPosY = mapPosY;
        }

        public override void Start()
        {
            Engine.ChangeMap(MapName, MapPosX, MapPosY);
            Completed = true;
        }

        public string MapName { get; set; }
        public float MapPosX { get; set; }
        public float MapPosY { get; set; }
    }
}
