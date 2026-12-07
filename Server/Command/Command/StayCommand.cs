using Server.Command.Command.Base;
using Server.Log;
using Server.System;

namespace Server.Command.Command
{
    // FORK: lmp-cs27 (12) -- "stay ...": no-warp windows from the console (players type the same in LMP's chat)
    public class StayCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            var reply = WarpGateSystem.Command("server", (commandArgs ?? string.Empty).Trim(), true);
            if (reply != null) LunaLog.Normal(reply);
            return true;
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs27: the console's /stay (a new file).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs27-warp-gate.md
//   A window from the console is the server's, or a player's with "for <player>";
//   "/stay off <player|all>" ends another's.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
