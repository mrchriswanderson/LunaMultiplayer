using LmpClient.Systems.SettingsSys;
using System;
using System.Collections.Generic;
using System.Linq;

namespace LmpClient.Systems.Warp
{
    // FORK: lmp-cs27 (14) -- the server's warp gate as this game knows it (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// The incident hold, the player warping and the no-warp windows, from the server's WarpGateMsgData. WarpSystem
    /// refuses a warp while WhyNoWarp() gives a reason (the game's keys and buttons, and any mod's warp, the AI Bridge's
    /// included, go through TimeWarp.SetRate). Other mods read the public members by reflection.
    /// </summary>
    public static class WarpGate
    {
        public class Window
        {
            public string Owner;
            public string Reason;
            /// <summary>DateTime.MaxValue: open until ended.</summary>
            public DateTime Until;
        }

        // FORK: lmp-cs41 (17) -- a flight hold and a shared alarm, as the server tells them (their phases come later: empty now)
        public class FlightHold
        {
            public string Owner;
            public string Reason;
            public DateTime Until;
        }

        public class Alarm
        {
            public double Ut;
            public string Owner;
            public string Name;
        }

        private static readonly object Gate = new object();
        private static List<Window> _windows = new List<Window>();

        public static bool HoldOn { get; private set; }
        public static string HoldReason { get; private set; } = string.Empty;
        public static string WarpingPlayer { get; private set; } = string.Empty;

        // FORK: lmp-cs41 (33) -- R12: the pause of the warp under way (who, why, whose warp, until when at most); empty: none
        public static string PauseBy { get; private set; } = string.Empty;
        public static string PauseReason { get; private set; } = string.Empty;
        public static string PauseWarper { get; private set; } = string.Empty;
        private static DateTime _pauseUntil = DateTime.MinValue;

        /// <summary>The pause's seconds left at most (-1: no pause).</summary>
        public static double PauseSecondsLeft { get { lock (Gate) return string.IsNullOrEmpty(PauseBy) ? -1 : Math.Max(0, (_pauseUntil - DateTime.UtcNow).TotalSeconds); } }

        /// <summary>From the message handler: the pause as the server sent it (empty from a server without R12).</summary>
        public static void ToldPause(string by, string reason, string warper, double secondsLeft)
        {
            lock (Gate)
            {
                PauseBy = by ?? string.Empty;
                PauseReason = reason ?? string.Empty;
                PauseWarper = warper ?? string.Empty;
                _pauseUntil = PauseBy.Length == 0 || secondsLeft < 0 ? DateTime.MinValue : DateTime.UtcNow.AddSeconds(secondsLeft);
            }
        }

        /// <summary>Why no warp may go on while a pause stands (for everyone, the warper too), or null; ends by this game's clock too.</summary>
        public static string Paused()
        {
            lock (Gate)
            {
                if (PauseBy.Length == 0 || DateTime.UtcNow >= _pauseUntil) return null;
                return "the warp is paused by " + PauseBy + (PauseReason.Length > 0 ? " (" + PauseReason + ")" : string.Empty) + ", "
                       + Math.Ceiling((_pauseUntil - DateTime.UtcNow).TotalSeconds) + " s left at most";
            }
        }
        /// <summary>When the gate was last told (UTC); MinValue: never (a server without the gate).</summary>
        public static DateTime ToldAt { get; private set; } = DateTime.MinValue;

        // FORK: lmp-cs41 (17) -- the warp turn and its queue (other mods read these by reflection)
        private static DateTime _turnUntil = DateTime.MinValue;
        private static double _turnLeftPaused = -1;
        private static string[] _queue = new string[0];
        private static FlightHold[] _holds = new FlightHold[0];
        private static Alarm[] _alarms = new Alarm[0];

        /// <summary>True once the server has told this game its warp turns (a server with lmp-cs41 or newer).</summary>
        public static bool ServerKeepsTurns { get; private set; }

        /// <summary>The player holding the warp turn; empty: nobody (the next warp takes it).</summary>
        public static string TurnOwner { get; private set; } = string.Empty;

        /// <summary>The turn's clock is stopped (by a flight hold, a later phase).</summary>
        public static bool TurnPaused { get; private set; }

        /// <summary>Seconds left in the warp turn, by this game's clock; -1 with no turn. 0 once its time is up (with nobody queued the server lets it run on).</summary>
        public static double TurnSecondsLeft
        {
            get
            {
                lock (Gate)
                {
                    if (string.IsNullOrEmpty(TurnOwner)) return -1;
                    return TurnPaused ? Math.Max(0, _turnLeftPaused) : Math.Max(0, (_turnUntil - DateTime.UtcNow).TotalSeconds);
                }
            }
        }

        /// <summary>The players waiting for the warp turn, first come first served.</summary>
        public static string[] Queue { get { lock (Gate) return (string[])_queue.Clone(); } }

        /// <summary>This game's player's place in the queue, 1 for the first; 0 when not queued.</summary>
        public static int QueuePlace => Array.IndexOf(Queue, SettingsSystem.CurrentSettings.PlayerName) + 1;

        /// <summary>The flight holds (a later phase; empty now).</summary>
        public static FlightHold[] Holds { get { lock (Gate) return _holds.Where(h => h.Until > DateTime.UtcNow).ToArray(); } }

        /// <summary>The shared alarms (a later phase; empty now), soonest first.</summary>
        public static Alarm[] Alarms { get { lock (Gate) return _alarms.ToArray(); } }

        /// <summary>
        /// Set by another mod (an autopilot, the AI Bridge): returns why this game is busy (a program or a flight plan runs and
        /// will warp again on its own), or null when it is not. LMP asks every second on Unity's thread and tells the server,
        /// which then does not end this player's warp turn after 3 minutes without a warp. An exception counts as not busy.
        /// </summary>
        public static Func<string> WarpTurnBusy;

        // FORK: lmp-cs41 (31) -- phase 3: a flight hold another mod knows of and the craft's path does not show: AI Bridge says "landing
        // under way on Minmus" while its landing program runs over a world without air (the de-orbit coast passes above the ground, so
        // the craft is in orbit until its braking). Null or empty: none. Called once a second on Unity's thread.
        public static Func<string> FlightHoldExtra;

        public static Window[] Windows
        {
            get
            {
                lock (Gate) return _windows.Where(w => w.Until > DateTime.UtcNow).ToArray();
            }
        }

        /// <summary>From the message handler (not Unity's thread).</summary>
        public static void Told(bool holdOn, string holdReason, string warping, string[] owners, string[] reasons, double[] secondsLeft)
        {
            var list = new List<Window>();
            for (var i = 0; i < owners.Length; i++)
                list.Add(new Window
                {
                    Owner = owners[i],
                    Reason = reasons[i],
                    Until = secondsLeft[i] < 0 ? DateTime.MaxValue : DateTime.UtcNow.AddSeconds(secondsLeft[i])
                });
            lock (Gate)
            {
                HoldOn = holdOn;
                HoldReason = holdReason ?? string.Empty;
                WarpingPlayer = warping ?? string.Empty;
                _windows = list;
                ToldAt = DateTime.UtcNow;
            }
        }

        // FORK: lmp-cs41 (17) -- the gate message's turn block (all empty from a server older than lmp-cs41: hasTurns false)
        /// <summary>From the message handler (not Unity's thread), before Told.</summary>
        public static void ToldTurn(bool hasTurns, string turnOwner, double turnSecondsLeft, bool turnPaused, string[] queue,
            string[] holdOwners, string[] holdReasons, double[] holdSecondsLeft, double[] alarmUts, string[] alarmOwners, string[] alarmNames)
        {
            var now = DateTime.UtcNow;
            var holds = new List<FlightHold>();
            for (var i = 0; i < (holdOwners?.Length ?? 0); i++)
                holds.Add(new FlightHold
                {
                    Owner = holdOwners[i],
                    Reason = holdReasons != null && i < holdReasons.Length ? holdReasons[i] : string.Empty,
                    Until = holdSecondsLeft != null && i < holdSecondsLeft.Length && holdSecondsLeft[i] >= 0 ? now.AddSeconds(holdSecondsLeft[i]) : DateTime.MaxValue
                });
            var alarms = new List<Alarm>();
            for (var i = 0; i < (alarmUts?.Length ?? 0); i++)
                alarms.Add(new Alarm
                {
                    Ut = alarmUts[i],
                    Owner = alarmOwners != null && i < alarmOwners.Length ? alarmOwners[i] : string.Empty,
                    Name = alarmNames != null && i < alarmNames.Length ? alarmNames[i] : string.Empty
                });
            lock (Gate)
            {
                ServerKeepsTurns = hasTurns;
                TurnOwner = turnOwner ?? string.Empty;
                TurnPaused = turnPaused;
                _turnLeftPaused = turnSecondsLeft;
                _turnUntil = turnSecondsLeft < 0 ? DateTime.MinValue : now.AddSeconds(turnSecondsLeft);
                _queue = queue ?? new string[0];
                _holds = holds.ToArray();
                _alarms = alarms.OrderBy(a => a.Ut).ToArray();
            }
        }

        public static void Clear()
        {
            lock (Gate)
            {
                HoldOn = false;
                HoldReason = string.Empty;
                WarpingPlayer = string.Empty;
                _windows = new List<Window>();
                ToldAt = DateTime.MinValue;
                // FORK: lmp-cs41 (17)
                ServerKeepsTurns = false;
                TurnOwner = string.Empty;
                TurnPaused = false;
                _turnLeftPaused = -1;
                _turnUntil = DateTime.MinValue;
                _queue = new string[0];
                _holds = new FlightHold[0];
                _alarms = new Alarm[0];
                PauseBy = PauseReason = PauseWarper = string.Empty; // FORK: lmp-cs41 (33)
                _pauseUntil = DateTime.MinValue;
            }
        }

        /// <summary>Why the gate is shut for everyone (the hold or a window), or null. A warp under way stops for these.</summary>
        public static string Shut()
        {
            if (HoldOn) return "the server's incident hold is on" + (HoldReason.Length > 0 ? " (" + HoldReason + ")" : string.Empty);
            var paused = Paused(); // FORK: lmp-cs41 (33) -- R12
            if (paused != null) return paused;
            var w = Windows;
            if (w.Length == 0) return null;
            return Describe(w[0]) + (w.Length > 1 ? $" (and {w.Length - 1} more)" : string.Empty);
        }

        // FORK: lmp-cs41 (17) -- R4-126: a window's owner may warp inside its own window; everyone else stays shut out
        /// <summary>Why the gate is shut for this player (the hold or another player's window), or null. A warp under way stops for these.</summary>
        public static string ShutFor(string me)
        {
            if (HoldOn) return "the server's incident hold is on" + (HoldReason.Length > 0 ? " (" + HoldReason + ")" : string.Empty);
            var paused = Paused(); // FORK: lmp-cs41 (33) -- R12: for everyone, the warper too
            if (paused != null) return paused;
            // FORK: lmp-cs41 (17) -- only a server that keeps turns lets a window's owner warp inside it (an older server's guard
            // still refuses the time that warp gains, leaving this game's clock ahead of its subspace)
            var w = Windows.Where(x => x.Owner != me || !ServerKeepsTurns).ToArray();
            if (w.Length > 0) return Describe(w[0]) + (w.Length > 1 ? $" (and {w.Length - 1} more)" : string.Empty);
            // FORK: lmp-cs41 (27) -- phase 3: another player's flight hold shuts the gate (this game's own does not: review H1); a
            // warp under way stops for it
            var h = Holds.Where(x => x.Owner != me).ToArray();
            if (h.Length > 0) return "held by " + h[0].Owner + "'s flight (" + h[0].Reason + ")" + (h.Length > 1 ? $" and {h.Length - 1} more" : string.Empty) + ": no warp until it ends";
            return null;
        }

        // FORK: lmp-cs41 (29) -- phase 2: every warp ends this long before a shared alarm (the server's WarpAlarmSystem.LeadSeconds)
        public const double AlarmLead = 60;

        /// <summary>The first shared alarm a warp from this UT would have to stop before (its stop not yet passed), or null.</summary>
        public static Alarm NextAlarm(double ut) => Alarms.FirstOrDefault(a => a.Ut > ut);

        public static string DescribeAlarm(Alarm a) => a.Owner + "'s alarm '" + a.Name + "' at UT " + a.Ut.ToString("F0");

        /// <summary>Why this game may not start a warp now, or null.</summary>
        public static string WhyNoWarp()
        {
            var me = SettingsSystem.CurrentSettings.PlayerName;
            var shut = ShutFor(me); // FORK: lmp-cs41 (17) -- R4-126 (was Shut(): this game's own window refused its warps)
            if (shut != null) return shut;
            // FORK: lmp-cs41 (29) -- phase 2: no warp inside the last 60 s before a shared alarm (it starts again once the alarm has passed)
            var now = Planetarium.fetch != null ? Planetarium.GetUniversalTime() : double.NaN;
            var alarm = double.IsNaN(now) ? null : NextAlarm(now);
            if (alarm != null && alarm.Ut - AlarmLead <= now)
                return DescribeAlarm(alarm) + " is " + (alarm.Ut - now).ToString("F0") + " s away: no warp until it has passed (its owner may remove it: /alarm off " + alarm.Name + ")";
            // FORK: lmp-cs41 (17) -- another player's warp turn
            var turn = TurnRefusal(me);
            if (turn != null) return turn;
            var warping = WarpingPlayer;
            if (!string.IsNullOrEmpty(warping) && warping != me) return warping + " is warping: one warp at a time, so wait for it to end";
            return null;
        }

        // FORK: lmp-cs41 (17)
        /// <summary>Another player holds the warp turn: why this player may not warp (its place in the queue), or null.</summary>
        public static string TurnRefusal(string me)
        {
            var owner = TurnOwner;
            if (string.IsNullOrEmpty(owner) || owner == me) return null;
            if (TurnSpent()) return null; // FORK: lmp-cs41 (30) -- a spent turn gives way (the server hands it over at the warp)
            // FORK: lmp-cs41 (36) -- R4-234: this game's own flight hold lets it warp past another's turn (the hold stops the owner)
            if (Holds.Any(h => h.Owner == me)) return null;
            var place = Array.IndexOf(Queue, me) + 1;
            return owner + " has the warp turn (" + Span(TurnSecondsLeft) + " left): " +
                   (place > 0 ? "you are queued " + Ordinal(place) : "asked for a turn for you");
        }

        // FORK: lmp-cs41 (30) -- the turn's time is up, nobody is queued and no flight hold stands: the next warp takes it
        public static bool TurnSpent() => !string.IsNullOrEmpty(TurnOwner) && TurnSecondsLeft <= 0 && Queue.Length == 0 && Holds.Length == 0;

        public static string Ordinal(int n) => n + (n % 100 >= 11 && n % 100 <= 13 ? "th" : n % 10 == 1 ? "st" : n % 10 == 2 ? "nd" : n % 10 == 3 ? "rd" : "th");

        private static string Span(double s) => s < 120 ? $"{Math.Max(0, s):F0} s" : $"{s / 60:F0} min";

        /// <summary>This game's player has a no-warp window open: forced sync does not move it (a forced-sync rule of lmp-cs16).</summary>
        public static bool OwnWindow() => Windows.Any(w => w.Owner == SettingsSystem.CurrentSettings.PlayerName);

        public static string Describe(Window w)
        {
            var text = "no-warp window by " + w.Owner + (string.IsNullOrEmpty(w.Reason) ? string.Empty : " (" + w.Reason + ")");
            if (w.Until == DateTime.MaxValue) return text + ", open until ended";
            var s = (w.Until - DateTime.UtcNow).TotalSeconds;
            return text + (s < 120 ? $", {s:F0} s left" : s < 7200 ? $", {s / 60:F0} min left" : $", {s / 3600:F1} h left");
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs27: the warp gate in the client (a new file).
//   Change set lmp-cs27
//   The hold or a window shuts the gate for everyone, this game's own player included
//   (nobody warps); another player warping shuts it for the others only.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (17) The gate's turn block (ToldTurn): the turn's owner and its end (from the seconds
//   left, by this game's clock), paused, the queue, the flight holds and the alarms (the
//   last two empty until their phases), and ServerKeepsTurns. ShutFor(me): the hold or a
//   window not owned by this player (R4-126: a window's owner may warp inside it; Shut()
//   stays for everyone). WhyNoWarp adds another player's turn ("<owner> has the warp
//   turn (<left> left): you are queued 2nd"). For other mods, by reflection: the static
//   properties TurnOwner, TurnSecondsLeft, TurnPaused, Queue, QueuePlace, Holds, Alarms,
//   ServerKeepsTurns, and the static field WarpTurnBusy (Func<string>: why this game is
//   busy, or null), which an autopilot sets so its owner's turn is not ended idle.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 3): ShutFor(me) adds another player's flight hold (not
//   this game's own: review H1), so a warp is refused and a warp under way stops for it.
//   Change set lmp-cs41 (27).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 2): AlarmLead, NextAlarm, DescribeAlarm; WhyNoWarp refuses a
//   warp within 60 s of the next shared alarm. Change set lmp-cs41 (29).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 3): FlightHoldExtra (Func<string>): a flight hold another mod
//   reports (AI Bridge: a landing under way over a world without air). Change set lmp-cs41 (31).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (36): R4-234, a flight warps inside its own hold past another
//   player's turn. TurnRefusal: none while this game holds the warp with its own flight.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
