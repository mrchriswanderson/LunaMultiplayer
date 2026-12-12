using Server.Command.Command.Base;
using Server.Log;
using Server.System;

namespace Server.Command.Command
{
    // FORK: lmp-cs41 (14) -- "time": the newest time, the warp gate, the turn and the queue, from the console (players type the same in LMP's chat) (a new file)
    //   (see the Fork Change Notes at the end of this file)
    public class TimeCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            foreach (var line in WarpTurnSystem.TimeText(null).Split('\n')) LunaLog.Normal(line);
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
//   (14) "time": the newest time, the warp gate, the turn and the queue (the text a
//   player gets from /time in the chat, without its own place in time).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
