using Server.Command.Command.Base;
using Server.Log;
using Server.Settings.Structures;
using Server.System;

namespace Server.Command.Command
{
    // FORK: lmp-cs27 (12) -- "stay ...": no-warp windows from the console (players type the same in LMP's chat)
    public class StayCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            // FORK: lmp-cs41 (10) -- the console's own window is owned by its ConsoleIdentifier (a name no player may take),
            // not by "server", which a player could be called (R4-126 lets a window's owner warp inside it)
            var reply = WarpGateSystem.Command(GeneralSettings.SettingsStore.ConsoleIdentifier, (commandArgs ?? string.Empty).Trim(), true);
            if (reply != null) LunaLog.Normal(reply);
            return true;
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs27: the console's /stay (a new file).
//   Change set lmp-cs27
//   A window from the console is the server's, or a player's with "for <player>";
//   "/stay off <player|all>" ends another's.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (10) The console's window is owned by GeneralSettings ConsoleIdentifier ("Server" by
//   default, reserved: no player joins with it), not by "server". With R4-126 a window's
//   owner may warp inside it, so the owner must not be a name a player could have.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
