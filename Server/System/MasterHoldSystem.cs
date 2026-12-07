using Server.Context;
using Server.Log;
using System;
using System.IO;

namespace Server.System
{
    // FORK: lmp-cs15 (11) -- "/master hold": keep the master out on purpose (tests C0 and C11), kept across a restart
    public static class MasterHoldSystem
    {
        private static string HoldFile => Path.Combine(ServerContext.UniverseDirectory, "MasterHold.txt");
        private static readonly object Gate = new object();
        private static bool _loaded;
        private static bool _on;

        public static bool On
        {
            get
            {
                lock (Gate)
                {
                    if (!_loaded)
                    {
                        _loaded = true;
                        try { _on = File.Exists(HoldFile); }
                        catch (Exception e) { LunaLog.Error("Could not read " + HoldFile + ": " + e.Message); }
                        if (_on) LunaLog.Warning("The master is held off (MasterHold.txt): its join is refused until /master hold off");
                    }
                    return _on;
                }
            }
        }

        public static void Set(bool on)
        {
            var _ = On;
            lock (Gate)
            {
                _on = on;
                try
                {
                    if (on) File.WriteAllText(HoldFile, DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss") + " UTC\n");
                    else if (File.Exists(HoldFile)) File.Delete(HoldFile);
                }
                catch (Exception e) { LunaLog.Error("Could not write " + HoldFile + ": " + e.Message); }
            }
            LunaLog.Warning(on ? "The master is held off: its join is refused until /master hold off" : "The master hold is off: the master may join");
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
// 2026-12-07 - lmp-cs15 (11): the master hold (a new file).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   The master's game now joins by itself (bridge cs53), so tests that need the master
//   away (C0: a player refused while the master is not online; C11) need a way to keep
//   it out: "/master hold" at the server console refuses the master's handshake with a
//   reason containing "held" (its auto join then waits 60 s between tries); "/master
//   hold off" lets it in. Kept in Universe/MasterHold.txt, so a universe reset clears it.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
