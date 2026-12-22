using Server.Command.Command.Base;
using Server.Log;
using Server.System;

namespace Server.Command.Command
{
    // FORK: lmp-cs41 (14) -- "warplog [n]": the warp log's last lines, from the console (players type the same in LMP's chat) (a new file)
    //   (see the Fork Change Notes at the end of this file)
    public class WarpLogCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            foreach (var line in WarpTurnSystem.LogText(commandArgs).Split('\n')) LunaLog.Normal(line);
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
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue (a new file).
//   Change set lmp-cs41
//   (14) "warplog [n]": the warp log's last n lines (default 10, at most 50;
//   Universe/WarpLog.txt).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
