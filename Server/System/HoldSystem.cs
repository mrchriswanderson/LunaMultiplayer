using Server.Context;
using Server.Log;
using Server.Settings.Structures;
using System;
using System.Globalization;
using System.IO;

namespace Server.System
{
    // FORK: lmp-cs25 -- the incident hold: on, with a reason, until lifted; kept across a restart
    public static class HoldSystem
    {
        private static string HoldFile => Path.Combine(ServerContext.UniverseDirectory, "Hold.txt");
        private static readonly object Gate = new object();
        private static bool _loaded;
        private static string _reason;
        private static string _since;

        public static bool On { get { Load(); return _reason != null; } }
        public static string Reason { get { Load(); return _reason; } }
        public static string Since { get { Load(); return _since; } }

        private static void Load()
        {
            lock (Gate)
            {
                if (_loaded) return;
                _loaded = true;
                try
                {
                    if (!File.Exists(HoldFile)) return;
                    var lines = File.ReadAllLines(HoldFile);
                    _since = lines.Length > 0 ? lines[0].Trim() : string.Empty;
                    _reason = lines.Length > 1 ? lines[1].Trim() : "on hold";
                    if (_reason.Length == 0) _reason = "on hold";
                    LunaLog.Warning("Incident hold is ON (since " + _since + "): " + _reason);
                }
                catch (Exception e) { LunaLog.Error("Could not read " + HoldFile + ": " + e.Message); }
            }
        }

        public static void Set(string reason)
        {
            Load();
            lock (Gate)
            {
                _reason = string.IsNullOrWhiteSpace(reason) ? "on hold" : reason.Trim();
                _since = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC";
                try { File.WriteAllLines(HoldFile, new[] { _since, _reason }); }
                catch (Exception e) { LunaLog.Error("Could not write " + HoldFile + ": " + e.Message); }
            }
            LunaLog.Warning("Incident hold ON: " + _reason);
            WarpGateSystem.Broadcast(); // FORK: lmp-cs27 (6) -- every game stops warping and holds forced sync
            // FORK: lmp-cs41 (11) -- said in every game's chat (it was only in the log and the gate's state), and in the warp log
            WarpGateSystem.Announce("Incident hold ON: " + _reason + ". No warps and no forced syncs until it is lifted.");
            WarpTurnSystem.Log("hold", GeneralSettings.SettingsStore.ConsoleIdentifier, "on: " + _reason);
        }

        public static void Clear()
        {
            Load();
            lock (Gate)
            {
                _reason = null;
                _since = null;
                try { if (File.Exists(HoldFile)) File.Delete(HoldFile); }
                catch (Exception e) { LunaLog.Error("Could not delete " + HoldFile + ": " + e.Message); }
            }
            LunaLog.Warning("Incident hold OFF");
            WarpGateSystem.Broadcast(); // FORK: lmp-cs27 (6)
            // FORK: lmp-cs41 (11)
            WarpGateSystem.Announce("Incident hold OFF" + (WarpGateSystem.WhyNoWarp() == null ? ". Warps are open again." : "."));
            WarpTurnSystem.Log("hold", GeneralSettings.SettingsStore.ConsoleIdentifier, "off");
            ForcedSyncSystem.PushLagging("the incident hold ended"); // FORK: lmp-cs27 (6) -- the games behind catch up
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs25: the incident hold (a new file).
//   Change set lmp-cs25
//   Set from the server's console only; kept in
//   Universe/Hold.txt; given in every universe query reply, which each game's AI Bridge
//   reads to refuse changing commands (r2 plan A13).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: the warp gate.
//   Change set lmp-cs27
//   (6) The hold's change is told to every game (WarpGateSystem.Broadcast): under it no
//   game warps and no forced sync moves anyone (the 2026-12-06 incident: warps from the
//   game's own keys went on under the hold). When it ends, the games behind catch up.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (11) The hold's start and end are said in every game's chat (WarpGateSystem.Announce)
//   and written to the warp log.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
