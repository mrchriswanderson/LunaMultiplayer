using LmpClient.Network;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.TimeSync;
using LmpClient.VesselUtilities;
using LmpCommon.Time;
using System;
using System.Collections.Concurrent;

namespace LmpClient.Systems.Warp
{
    // FORK: lmp-cs42 (3) -- B1: a spectator warps along with the pilot it watches (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// A spectator watching another player's craft used to stay at 1x while that player warped, and caught up only with a jump
    /// once the warp ended (the forced sync). Now it warps along: every player's warping time (sent every second while they warp,
    /// relayed by the server to every game) is kept here with the rate it shows; while the pilot of the watched craft warps on
    /// rails, this game sets its own rate to the pilot's plus a catch-up for the lag (the largest of the game's rates at or below
    /// that), and when the pilot stops it joins the pilot's new subspace (the clock moves by what lag is left). While following,
    /// nothing goes on the wire: no warping subspace (-1), no warping time, no new subspace; the warp guards let the follower's own
    /// rate changes through and the clock sync leaves its clock alone. Spectators only (a full player sitting on another's craft
    /// keeps the old behaviour); rails warp only (a pilot's physics warp is not followed).
    /// </summary>
    public static class WarpFollow
    {
        private sealed class Sample
        {
            public double Offset;
            public DateTime At;
            public double Rate = double.NaN;
        }

        private static readonly ConcurrentDictionary<string, Sample> Samples = new ConcurrentDictionary<string, Sample>();

        /// <summary>True while this game follows a pilot's warp (read by the warp guards and the clock sync).</summary>
        public static volatile bool Following;

        /// <summary>The player whose warp is followed (null when none).</summary>
        public static string Pilot { get; private set; }

        /// <summary>A pilot's sample older than this (real seconds) is no warp to follow.</summary>
        private const double FreshS = 2.5;
        /// <summary>The pilot's time is run on from its last sample for at most this long (the samples come every second).</summary>
        private const double AgeCapS = 1.0;
        /// <summary>The follower aims this many real seconds of the pilot's warp behind it: with AgeCapS, never past the pilot's last
        /// sample, so a sudden stop (a pause, a checkpoint) leaves it behind, and the join moves its clock forward, not back (at
        /// 100,000x one real second is about a Kerbin day).</summary>
        private const double TrailS = 1.0;
        /// <summary>The lag is caught up over about this many real seconds.</summary>
        private const double CatchUpS = 2.0;
        /// <summary>No word of the pilot's warp: held at 1x this long, waiting for its new subspace, then let go.</summary>
        private const double HoldS = 15;
        /// <summary>A pilot warping slower than this is in physics warp (or easing down): not followed.</summary>
        private const double MinRate = 5;

        private static int _asked = -1, _got = -1;
        private static bool _keptSaid;
        private static DateTime _quietSince = DateTime.MinValue;
        private static double _startUT;

        /// <summary>A player's warping time (its UT minus the server's clock), from the message handler on any thread.</summary>
        public static void Heard(string player, double offset)
        {
            if (string.IsNullOrEmpty(player)) return;
            var now = LunaComputerTime.UtcNow;
            Samples.AddOrUpdate(player, _ => new Sample { Offset = offset, At = now }, (_, prev) =>
            {
                var dt = (now - prev.At).TotalSeconds;
                var s = new Sample { Offset = offset, At = now, Rate = prev.Rate };
                // (a gap: a new warp, its rate from the next sample; samples closer than half a second keep the rate they had)
                if (dt > 3) s.Rate = double.NaN;
                else if (dt >= 0.5) s.Rate = Math.Max(0, 1 + (offset - prev.Offset) / dt);
                return s;
            });
        }

        public static void Forget(string player)
        {
            if (!string.IsNullOrEmpty(player)) Samples.TryRemove(player, out _);
        }

        public static void Clear()
        {
            Samples.Clear();
            Following = false;
            Pilot = null;
            _asked = _got = -1;
            _quietSince = DateTime.MinValue;
        }

        /// <summary>The pilot of the craft this spectator watches in flight, or null.</summary>
        private static string WatchedPilot()
        {
            if (!SpectatorRole.Active || HighLogic.LoadedScene != GameScenes.FLIGHT || !FlightGlobals.ready || FlightGlobals.ActiveVessel == null || !VesselCommon.IsSpectating)
                return null;
            var owner = LockSystem.LockQuery.GetControlLockOwner(FlightGlobals.ActiveVessel.id);
            return string.IsNullOrEmpty(owner) || owner == SettingsSystem.CurrentSettings.PlayerName ? null : owner;
        }

        private static bool Fresh(string player, DateTime now, out Sample sample)
        {
            return Samples.TryGetValue(player, out sample) && (now - sample.At).TotalSeconds < FreshS;
        }

        /// <summary>Every 250 ms on Unity's thread (WarpSystem's routine).</summary>
        public static void Step()
        {
            if (TimeWarp.fetch == null) return;
            var w = WarpSystem.Singleton;
            var now = LunaComputerTime.UtcNow;
            var pilot = WatchedPilot();

            if (!Following)
            {
                if (pilot == null || WarpGate.HoldOn) return;
                if (!w.ClientSubspaceList.TryGetValue(pilot, out var sub) || sub != -1) return;
                if (!Fresh(pilot, now, out var first) || double.IsNaN(first.Rate) || first.Rate < MinRate) return;
                Following = true;
                Pilot = pilot;
                _asked = _got = -1;
                _keptSaid = false;
                _quietSince = DateTime.MinValue;
                _startUT = Planetarium.GetUniversalTime();
                UnityEngine.Time.timeScale = 1;   // (the clock sync may have left it skewed)
                w.DisplayMessage("Following " + pilot + "'s warp", 4f);
                LunaLog.Log($"[LMP]: Follow: {pilot} warps (about {first.Rate:F0}x): this game warps along");
            }

            if (pilot != Pilot)
            {
                Stop(pilot == null ? "this game no longer watches " + Pilot + "'s craft" : "the craft watched changed hands");
                return;
            }

            // The pilot stopped: its new subspace is where this game goes
            if (w.ClientSubspaceList.TryGetValue(Pilot, out var pilotSub) && pilotSub >= 0)
            {
                if (w.Subspaces.ContainsKey(pilotSub)) Join(pilotSub, Pilot + " stopped warping");
                else Hold(now);
                return;
            }

            if (!Fresh(Pilot, now, out var s) || double.IsNaN(s.Rate))
            {
                Hold(now);
                return;
            }
            _quietSince = DateTime.MinValue;

            // The pilot's time now: its last sample run on at its rate (not past AgeCapS), less the trail, against this game's
            var age = Math.Min(AgeCapS, (now - s.At).TotalSeconds);
            var pilotUT = TimeSyncSystem.ServerClockSec + s.Offset + (s.Rate - 1) * age;
            var lag = pilotUT - s.Rate * TrailS - Planetarium.GetUniversalTime();
            SetIndex(IndexFor(s.Rate + lag / CatchUpS));
        }

        /// <summary>The largest rails rate at or below the rate wanted (0: 1x).</summary>
        private static int IndexFor(double want)
        {
            var rates = TimeWarp.fetch.warpRates;
            var index = 0;
            for (var i = 1; i < rates.Length; i++)
                if (rates[i] <= want) index = i;
            return index;
        }

        private static void SetIndex(int index)
        {
            if (TimeWarp.WarpMode != TimeWarp.Modes.HIGH)
            {
                if (index == 0) return;
                if (TimeWarp.CurrentRateIndex != 0) TimeWarp.SetRate(0, true, false);
                TimeWarp.fetch.Mode = TimeWarp.Modes.HIGH;
                _asked = _got = -1;
            }
            // (asked again only when the rate wanted or the rate got changes: the game may hold it lower, in the air or near the ground)
            if (index == _asked && TimeWarp.CurrentRateIndex == _got) return;
            TimeWarp.SetRate(index, true, false);
            _asked = index;
            _got = TimeWarp.CurrentRateIndex;
            // (said once a follow: whether the game itself keeps a spectator at 1x, by its control lock, is for the first test to show)
            if (index > 0 && _got == 0 && !_keptSaid)
            {
                _keptSaid = true;
                LunaLog.Log($"[LMP]: Follow: the game kept 1x when asked for {TimeWarp.fetch.warpRates[index]}x (the craft watched in the air or near the ground, or a control lock)");
            }
        }

        /// <summary>No word of the pilot's warp, or its new subspace not known yet: 1x, and let go after HoldS.</summary>
        private static void Hold(DateTime now)
        {
            SetIndex(0);
            if (_quietSince == DateTime.MinValue) _quietSince = now;
            if ((now - _quietSince).TotalSeconds > HoldS) Stop("no word of " + Pilot + "'s warp for " + HoldS.ToString("F0") + " s");
        }

        private static void Join(int subspace, string why)
        {
            var w = WarpSystem.Singleton;
            SetIndex(0);
            var before = Planetarium.GetUniversalTime();
            Following = false;
            var pilot = Pilot;
            Pilot = null;
            if (w.CurrentSubspace == subspace) w.ProcessNewSubspace();
            else w.CurrentSubspace = subspace;
            var moved = Planetarium.GetUniversalTime() - before;
            LunaLog.Log($"[LMP]: Follow: {why}: joined {pilot}'s subspace {subspace} ({before - _startUT:F0} s of game time followed; the clock moved {moved:F1} s at the end)");
        }

        private static void Stop(string why)
        {
            var w = WarpSystem.Singleton;
            var pilot = Pilot;
            if (pilot != null && w.ClientSubspaceList.TryGetValue(pilot, out var sub) && sub >= 0 && w.Subspaces.ContainsKey(sub))
            {
                Join(sub, why);
                return;
            }
            SetIndex(0);
            Following = false;
            Pilot = null;
            // (no subspace of the pilot's to go to: back to this game's own, which the clock sync now holds it to; the forced sync
            // moves it forward once the pilot's warp ends)
            LunaLog.Log($"[LMP]: Follow: stopped ({why}); this game goes back to its subspace {w.CurrentSubspace}");
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-13 - lmp-cs42 (3): B1, a spectator warps along with the pilot it watches (a new
//   file). Heard keeps every player's warping time and the rate it shows (from two samples
//   half a second or more apart); Step, every 250 ms from WarpSystem: while a spectator
//   watches a craft whose pilot warps on rails (subspace -1, a fresh sample, 5x or more),
//   it sets this game's rails rate to the largest at or below the pilot's rate plus the lag
//   over 2 s (aiming a second of the pilot's warp behind the pilot's time run on from its
//   last sample for 1 s at most: never past its last sample, so the join moves forward), joins the
//   pilot's new subspace when it stops, holds at 1x without word for 15 s then lets go.
//   Following is read by the warp guards and the clock sync (lmp-cs42 (4)).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
