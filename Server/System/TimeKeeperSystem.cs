using LmpCommon.Time;
using Server.Context;
using Server.Log;
using Server.Settings.Structures;
using System;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Server.System
{
    // FORK: lmp-cs26 -- the time keeper's warp request: a target UT the keeper's game (the master by default)
    // warps to; kept across a restart; done once the universe's latest time reaches it
    public static class TimeKeeperSystem
    {
        private static string RequestFile => Path.Combine(ServerContext.UniverseDirectory, "WarpRequest.txt");
        private static string KeeperFile => Path.Combine(ServerContext.UniverseDirectory, "TimeKeeper.txt");
        private static readonly object Gate = new object();
        private static bool _loaded;
        private static double _toUt = double.NaN;
        private static string _reason, _since, _keeper = "Master";

        /// <summary>The universe's latest time: the furthest subspace (as the universe query's latest_ut).</summary>
        public static double LatestUt()
        {
            return ServerClock() + WarpContext.Subspaces.Values.Select(s => s.Time).DefaultIfEmpty(0).Max();
        }

        // FORK: R4-245 (r4) -- the server clock on its own: a game's UT is this plus its time difference (a subspace's, or a
        // warping game's reported one)
        /// <summary>The server clock in seconds (a subspace's UT is this plus its time difference).</summary>
        public static double ServerClock() => TimeUtil.TicksToSeconds(LunaNetworkTime.UtcNow.Ticks - TimeContext.StartTime.Ticks);

        public static string Keeper { get { Load(); return _keeper; } }
        public static bool Pending { get { Load(); CheckDone(); return !double.IsNaN(_toUt); } }
        public static double ToUt { get { Load(); return _toUt; } }
        public static string Reason { get { Load(); return _reason; } }
        public static string Since { get { Load(); return _since; } }

        private static void Load()
        {
            lock (Gate)
            {
                if (_loaded) return;
                _loaded = true;
                // FORK: lmp-cs41 (15) -- the default keeper is the master (WarpSettings MasterPlayerName) when one is set
                var master = WarpSettings.SettingsStore.MasterPlayerName;
                if (!string.IsNullOrEmpty(master)) _keeper = master.Trim();
                try
                {
                    if (File.Exists(KeeperFile))
                    {
                        var k = File.ReadAllText(KeeperFile).Trim();
                        if (k.Length > 0) _keeper = k;
                    }
                    if (!File.Exists(RequestFile)) return;
                    var lines = File.ReadAllLines(RequestFile);
                    if (lines.Length > 1 && double.TryParse(lines[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var ut))
                    {
                        _since = lines[0].Trim();
                        _toUt = ut;
                        _reason = lines.Length > 2 ? lines[2].Trim() : string.Empty;
                        LunaLog.Normal("Warp request pending: to UT " + Fmt(_toUt) + " by " + _keeper + (string.IsNullOrEmpty(_reason) ? "" : " (" + _reason + ")"));
                    }
                }
                catch (Exception e) { LunaLog.Error("Could not read the warp request: " + e.Message); }
            }
        }

        /// <summary>Done once the universe has reached the target (the keeper got there, or anyone did).</summary>
        private static void CheckDone()
        {
            if (double.IsNaN(_toUt)) return;
            double latest;
            try { latest = LatestUt(); } catch (Exception) { return; }
            if (latest + 1 >= _toUt)
            {
                LunaLog.Normal("Warp request done: the universe reached UT " + Fmt(_toUt) + " (latest " + Fmt(latest) + ")");
                Clear(false);
            }
        }

        public static string Request(double toUt, string reason)
        {
            Load();
            var latest = LatestUt();
            if (toUt <= latest + 1) return "UT " + Fmt(toUt) + " is not ahead of the universe's latest time (" + Fmt(latest) + "): nothing to warp to";
            lock (Gate)
            {
                _toUt = Math.Round(toUt, 1);
                _reason = (reason ?? string.Empty).Trim();
                _since = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC";
                try { File.WriteAllLines(RequestFile, new[] { _since, _toUt.ToString("R", CultureInfo.InvariantCulture), _reason }); }
                catch (Exception e) { LunaLog.Error("Could not write the warp request: " + e.Message); }
            }
            var said = "Warp request: " + _keeper + " to warp to UT " + Fmt(_toUt) + " (" + Fmt(_toUt - latest) + " s ahead of the latest)" + (_reason.Length > 0 ? ": " + _reason : "");
            LunaLog.Warning(said);
            WarpTurnSystem.Log("keeper", _keeper, said); // FORK: lmp-cs41 (12) -- the warp log
            return null;
        }

        public static void Clear(bool byConsole = true)
        {
            var had = false; // FORK: lmp-cs41 (12)
            lock (Gate)
            {
                had = !double.IsNaN(_toUt);
                _toUt = double.NaN;
                _reason = null;
                _since = null;
                try { if (File.Exists(RequestFile)) File.Delete(RequestFile); }
                catch (Exception e) { LunaLog.Error("Could not delete the warp request: " + e.Message); }
            }
            if (byConsole) LunaLog.Warning("Warp request cancelled");
            if (had) WarpTurnSystem.Log("keeper", _keeper, byConsole ? "warp request cancelled at the console" : "warp request done: the universe reached it"); // FORK: lmp-cs41 (12)
        }

        public static void SetKeeper(string name)
        {
            Load();
            lock (Gate)
            {
                _keeper = name.Trim();
                try { File.WriteAllText(KeeperFile, _keeper); }
                catch (Exception e) { LunaLog.Error("Could not write the time keeper: " + e.Message); }
            }
            LunaLog.Warning("Time keeper: " + _keeper);
            WarpTurnSystem.Log("keeper", _keeper, "is the time keeper now"); // FORK: lmp-cs41 (12)
        }

        public static string Fmt(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs26: the time keeper's warp request (a new file).
//   Change set lmp-cs26
//   With a KSP game on the server, a warp can be requested there (and later other
//   scheduled tasks, such as launch windows). Set from the console; kept in
//   Universe/WarpRequest.txt as a target UT; given in every universe query reply; the time
//   keeper's AI Bridge (the master by default) warps to it; done once the universe reaches it.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (15) The default keeper is WarpSettings MasterPlayerName when it is set, else
//   "Master" as before (a keeper set with /warp keeper, kept in TimeKeeper.txt, still
//   wins).
//   (12) Requests, their end (cancelled or done) and a new keeper go to the warp log.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - R4-245: ServerClock() on its own (LatestUt uses it), for a warping game's UT
//   (the server clock plus its reported time difference) in WarpAlarmSystem.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
