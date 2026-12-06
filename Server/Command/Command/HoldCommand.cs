using Server.Command.Command.Base;
using Server.Log;
using Server.System;

namespace Server.Command.Command
{
    // FORK: lmp-cs25 -- "hold [reason | off]": the incident hold, from the console only
    public class HoldCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            var args = (commandArgs ?? string.Empty).Trim();
            if (args.Length == 0)
                LunaLog.Normal(HoldSystem.On ? "Incident hold is ON since " + HoldSystem.Since + ": " + HoldSystem.Reason : "Incident hold is off");
            else if (args == "off")
                HoldSystem.Clear();
            else
                HoldSystem.Set(args);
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
// 2026-12-06 - lmp-cs25: the incident hold (a new file).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs25-incident-hold.md
//   Set from the server's console only (the owner's choice Q1 "a"); kept in
//   Universe/Hold.txt; given in every universe query reply, which each game's AI Bridge
//   reads to refuse changing commands (r2 plan A13).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
