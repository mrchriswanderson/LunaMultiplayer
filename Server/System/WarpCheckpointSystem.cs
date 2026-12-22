using Server.Client;
using Server.Context;
using Server.Settings.Structures;
using System;
using System.Globalization;
using System.Linq;

namespace Server.System
{
    // FORK: lmp-cs41 (34) -- R11 and R11b: checkpoints in a long warp (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// A long warp stops at checkpoints while another player or a spectator is online: after WarpCheckpointMinutes of real time or
    /// WarpCheckpointGameDays of game time gained in the warp, whichever comes first. A checkpoint is a pause by the server (R12's):
    /// the warper's game stops (a shut gate stops a warp within 250 ms) and makes a new subspace, every game behind is told to move
    /// forward to it (the forced sync), and once nobody is behind (at least MinSeconds, at most MaxSeconds) the pause ends and the
    /// warper may warp on; an AI Bridge program resumes its own warp. The warp's count starts with its first warp and runs while the
    /// same player keeps warping (gaps under GapSeconds: a program warps in slices); a checkpoint or a longer gap starts it again.
    /// Why real time and game time: a checkpoint every game hour would stop a 100,000x warp every 0.04 s, and an hour of real time
    /// alone does not bound the game time a fast warp covers (about 11 years at 100,000x).
    /// </summary>
    public static class WarpCheckpointSystem
    {
        public const string Server = "the server";
        private const string Reason = "checkpoint";
        private const double KerbinDay = 21600;
        private const int GapSeconds = 60;
        private const int MinSeconds = 5;
        private const int MaxSeconds = 30;
        // FORK: lmp-cs41 (35) -- R11b's guard: the game time a warp may gain past its checkpoint's limit before the server refuses it
        // is WarpCheckpointSlackSeconds (default 5 s of real time at KSP's top rate, 100,000x). A checkpoint comes at the second's tick
        // after the limit, from a warping time sent each second, and a game stops within 250 ms of the pause: up to about 3 s late at
        // that rate, never by intent.

        private static readonly object Lock = new object();
        private static string _player = string.Empty;
        private static DateTime _since, _lastSeen, _pausedAt;
        private static double _timeAt, _timeNow;
        // FORK: lmp-cs41 (35) -- the guard's start: as the count's, but started again while the warper is alone (time gained with
        // nobody else online is never refused)
        private static double _guardAt;
        private static DateTime _guardSince;
        private static bool _paused;
        private static int _count;

        /// <summary>The warping game's time, every second (WarpingTimeMsgData): the game time its warp has gained so far.</summary>
        public static void WarpingTime(string player, double serverTimeDifference)
        {
            lock (Lock)
            {
                if (player == _player) _timeNow = Math.Max(_timeNow, serverTimeDifference);
            }
        }

        /// <summary>Every second from WarpTurnSystem's tick (outside its lock).</summary>
        public static void Tick()
        {
            var settings = WarpSettings.SettingsStore;
            var minutes = settings.WarpCheckpointMinutes;
            var days = settings.WarpCheckpointGameDays;
            var now = DateTime.UtcNow;
            var warping = WarpGateSystem.WarpingPlayer ?? string.Empty;
            // (counted before the lock: it takes the gate's; _paused changes only in this tick)
            var lagging = _paused ? ForcedSyncSystem.CountLagging() : 0;
            bool end;
            string player, said = null;

            lock (Lock)
            {
                end = _paused;
                player = _player;
                if (_paused)
                {
                    var stood = (now - _pausedAt).TotalSeconds;
                    if (stood < MinSeconds || (stood < MaxSeconds && lagging > 0)) return;
                    _paused = false;
                    // the count starts again from here, at the time the warper stopped at
                    // FORK: lmp-cs41 (35) -- no later than the guard's limit: a game that went on past the pause moves no start forward
                    var cap = GuardLimit(settings.WarpCheckpointGameDays, now);
                    _since = _lastSeen = _guardSince = now;
                    _timeAt = _guardAt = double.IsNaN(cap) ? _timeNow : Math.Min(_timeNow, cap);
                }
                else
                {
                    if (!ForcedSyncSystem.Active || (minutes <= 0 && days <= 0)) { _player = string.Empty; return; }
                    if (warping.Length == 0)
                    {
                        if (_player.Length > 0 && (now - _lastSeen).TotalSeconds >= GapSeconds) _player = string.Empty;
                        return;
                    }
                    if (warping != _player)
                    {
                        _player = warping;
                        _since = _lastSeen = now;
                        _timeAt = _timeNow = _guardAt = TimeOf(warping);
                        _guardSince = now;
                        _count = 0;
                        return;
                    }
                    _lastSeen = now;
                    // FORK: lmp-cs41 (35) -- alone, the guard starts again here
                    if (!OthersOnline(warping)) { _guardAt = _timeNow; _guardSince = now; return; }
                    if (WarpPauseSystem.On) return;
                    var realMinutes = (now - _since).TotalMinutes;
                    var gameSeconds = Math.Max(0, _timeNow - _timeAt) + (now - _since).TotalSeconds;
                    var byReal = minutes > 0 && realMinutes >= minutes;
                    var byGame = days > 0 && gameSeconds >= days * KerbinDay;
                    if (!byReal && !byGame) return;
                    _paused = true;
                    _pausedAt = now;
                    _count++;
                    said = "checkpoint " + _count + " in " + player + "'s warp: +" + (gameSeconds / KerbinDay).ToString("F1", CultureInfo.InvariantCulture) +
                           " Kerbin days of game time in " + Math.Round(realMinutes) + " min";
                }
            }

            if (end)
            {
                // (the end of a checkpoint, outside the lock: the pause's own lines and the gate message)
                // (only the checkpoint's own pause: the console may have ended it, and a player paused since)
                WarpPauseSystem.Snapshot(out var by, out var reason, out _, out _);
                if (by != Server || reason != Reason) return;
                WarpTurnSystem.Log("checkpoint", player, "ended" + (lagging > 0 ? " after " + MaxSeconds + " s with " + lagging + " game(s) still behind" : ": the games behind moved forward") + "; the warp may go on");
                WarpPauseSystem.Go(Server, true);
                return;
            }

            var refused = WarpPauseSystem.Pause(Server, Reason, true);
            if (refused != null)
            {
                // (the warp ended in the same second, or a pause stood: no checkpoint now; the count goes on)
                lock (Lock) { _paused = false; _count--; }
                return;
            }
            WarpTurnSystem.Log("checkpoint", player, said);
            WarpGateSystem.Announce(char.ToUpperInvariant(said[0]) + said.Substring(1) + ". Everyone behind moves forward to " + player +
                                    "'s time, then the warp may go on (in " + MinSeconds + " to " + MaxSeconds + " s).");
        }

        /// <summary>
        /// FORK: lmp-cs41 (35) -- R11b's guard: the latest game time a new subspace of this player's may have (NaN: no limit): while
        /// another game is online and the player's warp is counted, the time it had at the count's start (or last checkpoint, or when
        /// another game came online) plus WarpCheckpointGameDays plus the slack. A game that went past a checkpoint without stopping
        /// (an old client, a path that missed the pause) gains no more than that; the subspace guard holds it there.
        /// </summary>
        public static double Ceiling(string player)
        {
            var days = WarpSettings.SettingsStore.WarpCheckpointGameDays;
            if (days <= 0 || !ForcedSyncSystem.Active || string.IsNullOrEmpty(player)) return double.NaN;
            lock (Lock)
            {
                if (player != _player || !OthersOnline(player)) return double.NaN;
                return GuardLimit(days, DateTime.UtcNow);
            }
        }

        /// <summary>
        /// FORK: lmp-cs41 (35) -- the guard's limit now, under the lock (NaN: none), as a subspace's time (an offset from the server's
        /// clock, which runs at 1x): the game time gained is the offset gained plus the real seconds gone by, as the count's, so the
        /// real seconds since the start come off the limit.
        /// </summary>
        private static double GuardLimit(double days, DateTime now) =>
            days <= 0 || _player.Length == 0 ? double.NaN
                : _guardAt + days * KerbinDay + Math.Max(0, WarpSettings.SettingsStore.WarpCheckpointSlackSeconds) - Math.Max(0, (now - _guardSince).TotalSeconds);

        /// <summary>The player left: its warp's count ends.</summary>
        public static void Disconnected(string player)
        {
            lock (Lock)
            {
                if (player == _player && !_paused) _player = string.Empty;
            }
        }

        private static bool OthersOnline(string warping) =>
            ClientRetriever.GetAuthenticatedClients().Any(c => c.PlayerName != warping);

        /// <summary>The time of the subspace the player's game was in when its warp began (its warping time comes after).</summary>
        private static double TimeOf(string player)
        {
            var client = ClientRetriever.GetAuthenticatedClients().FirstOrDefault(c => c.PlayerName == player);
            if (client != null && WarpContext.Subspaces.TryGetValue(client.Subspace, out var own)) return own.Time;
            return WarpContext.Subspaces.IsEmpty ? 0 : WarpContext.LatestSubspace.Time;
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-13 - lmp-cs41 (34): R11 and R11b, checkpoints in a long warp (a new file).
//   Change set lmp-cs41
//   While another player or a spectator is online, a warp under way stops after
//   WarpCheckpointMinutes of real time (60) or WarpCheckpointGameDays of game time (30
//   Kerbin days), whichever comes first: a pause by the server (R12's, reason
//   "checkpoint"), the forced sync moves every game behind to the warper's new subspace,
//   and the pause ends once nobody is behind (5 to 30 s); the warper may warp on. Warp log
//   kind "checkpoint"; a chat line to everyone. Not yet: the guard refusing time gained
//   past a missed checkpoint, and the client resuming a human's warp by itself.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (35): R11b's guard. Ceiling(player): while another game is online,
//   a new subspace of the counted warper may be at most its start (the warp's, the last
//   checkpoint's, or when another game came online) + WarpCheckpointGameDays +
//   WarpCheckpointSlackSeconds (500000: 5 s at 100,000x; a checkpoint can come about 3 s
//   late at that rate, never by intent);
//   WarpSystemReceiver holds it there. Time gained alone is never refused; after a
//   checkpoint the start is no later than the limit, so a game that ignored the pause
//   moves nothing forward. Tests: C5, C6 (r4-test-batch.md).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
