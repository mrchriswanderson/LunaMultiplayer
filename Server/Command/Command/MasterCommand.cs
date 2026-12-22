using Server.Command.Command.Base;
using Server.Log;
using Server.Settings.Structures;
using Server.System;

namespace Server.Command.Command
{
    // FORK: lmp-cs15 (11) -- "master [hold | hold off]": keep the master out for a test, from the console only
    public class MasterCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            var args = (commandArgs ?? string.Empty).Trim().ToLowerInvariant();
            if (args == "hold" || args == "hold on")
                MasterHoldSystem.Set(true);
            else if (args == "hold off")
                MasterHoldSystem.Set(false);
            else if (args.Length == 0)
                LunaLog.Normal("The master is '" + WarpSettings.SettingsStore.MasterPlayerName + "'; " + (MasterHoldSystem.On ? "held off (its join is refused)" : "not held"));
            else
                LunaLog.Normal("Usage: /master | /master hold | /master hold off");
            return true;
        }
    }
}
//=====================================================================================\
// Fork Change Notes: see Server/System/MasterHoldSystem.cs, lmp-cs15 (11).
//-------------------------------------------------------------------------------------/
