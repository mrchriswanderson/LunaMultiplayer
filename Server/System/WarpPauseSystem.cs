using Server.Client;
using System;
using System.Collections.Generic;

namespace Server.System
{
    // FORK: lmp-cs41 (33) -- R12: a warp under way paused, and continued (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// A pause of the warp under way: a player ("/warp pause [reason]" in the chat), the time keeper or the server's console stops
    /// it for everyone, the warper too, without blocking warps for a long time as a /stay window or the incident hold would. The
    /// warper keeps its warp turn and the turn's clock stands still. It ends when the one who paused says "/warp go" (or the console
    /// or the time keeper), or by itself after MaxSeconds; the warper's game may then warp on (an AI Bridge program resumes its own
    /// warp). One pause per player per EverySeconds, so two games cannot pause each other in a loop; never a spectator; the console
    /// and the time keeper always may.
    /// </summary>
    public static class WarpPauseSystem
    {
        public const int MaxSeconds = 300;
        private const int EverySeconds = 60;
        public const string Console = "the server console";

        private static readonly object Lock = new object();
        private static string _by = string.Empty, _reason = string.Empty, _warper = string.Empty;
        private static DateTime _until;
        private static readonly Dictionary<string, DateTime> LastBy = new Dictionary<string, DateTime>();

        /// <summary>A pause stands.</summary>
        public static bool On { get { lock (Lock) return _by.Length > 0; } }

        /// <summary>The pause for the gate message: who paused, why, whose warp, the seconds left (-1 and empty: none).</summary>
        public static void Snapshot(out string by, out string reason, out string warper, out double secondsLeft)
        {
            lock (Lock)
            {
                by = _by;
                reason = _reason;
                warper = _warper;
                secondsLeft = _by.Length == 0 ? -1 : Math.Max(0, (_until - DateTime.UtcNow).TotalSeconds);
            }
        }

        /// <summary>Why no warp may go on or start while a pause stands (for everyone, the warper too), or null.</summary>
        public static string Why()
        {
            lock (Lock)
            {
                if (_by.Length == 0) return null;
                return "the warp is paused by " + _by + (_reason.Length > 0 ? " (" + _reason + ")" : string.Empty) + ", " +
                       WarpTurnSystem.Span(Math.Max(0, (_until - DateTime.UtcNow).TotalSeconds)) + " left at most";
            }
        }

        /// <summary>Pauses the warp under way; the line for the asker. always: the console or the time keeper (no limit).</summary>
        public static string Pause(string by, string reason, bool always)
        {
            reason = (reason ?? string.Empty).Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (reason.Length > 120) reason = reason.Substring(0, 120);
            var warping = WarpGateSystem.WarpingPlayer;
            if (string.IsNullOrEmpty(warping))
                return "No warp is under way: nothing to pause (/stay keeps warps from starting).";
            var now = DateTime.UtcNow;
            lock (Lock)
            {
                if (_by.Length > 0) return "The warp is paused already, by " + _by + ".";
                if (!always && LastBy.TryGetValue(by, out var at) && (now - at).TotalSeconds < EverySeconds)
                    return "One pause per player per minute: again in " + Math.Ceiling(EverySeconds - (now - at).TotalSeconds) + " s.";
                _by = by;
                _reason = reason;
                _warper = warping;
                _until = now.AddSeconds(MaxSeconds);
                LastBy[by] = now;
            }
            var why = reason.Length > 0 ? " (" + reason + ")" : string.Empty;
            WarpTurnSystem.Log("pause", by, "paused " + warping + "'s warp" + why);
            WarpGateSystem.Announce(by + " paused " + warping + "'s warp" + why + ": nobody warps until " + (by == Console ? "the console" : by) +
                                    " says /warp go, or for " + MaxSeconds / 60 + " minutes at most; " + warping + " keeps the warp turn.");
            WarpGateSystem.Broadcast();
            return null;
        }

        /// <summary>Ends the pause; the line for the asker (null: told to everyone). always: the console or the time keeper.</summary>
        public static string Go(string by, bool always)
        {
            string warper;
            lock (Lock)
            {
                if (_by.Length == 0) return "No warp is paused.";
                if (!always && _by != by) return "Only " + _by + " (or the server console, or the time keeper) ends this pause; it ends by itself within " + MaxSeconds / 60 + " minutes.";
                warper = _warper;
                _by = _reason = _warper = string.Empty;
            }
            WarpTurnSystem.Log("pause", by, "ended the pause of " + warper + "'s warp");
            WarpGateSystem.Announce(by + " ended the pause: " + warper + " may warp on.");
            WarpGateSystem.Broadcast();
            return null;
        }

        /// <summary>Every second (WarpTurnSystem's tick, outside its lock): a pause past MaxSeconds ends by itself.</summary>
        public static void Tick()
        {
            string by, warper;
            lock (Lock)
            {
                if (_by.Length == 0 || DateTime.UtcNow < _until) return;
                by = _by;
                warper = _warper;
                _by = _reason = _warper = string.Empty;
            }
            WarpTurnSystem.Log("pause", by, "the pause of " + warper + "'s warp ended after " + MaxSeconds / 60 + " minutes");
            WarpGateSystem.Announce("The pause of " + warper + "'s warp ended after " + MaxSeconds / 60 + " minutes: " + warper + " may warp on.");
            WarpGateSystem.Broadcast();
        }

        /// <summary>"/warp pause [reason]" and "/warp go" from LMP's chat.</summary>
        public static string FromChat(ClientStructure client, string word, string rest)
        {
            if (client.IsSpectator) return "A spectator pauses no warp.";
            var always = client.PlayerName == TimeKeeperSystem.Keeper;
            return word == "go" ? Go(client.PlayerName, always) : Pause(client.PlayerName, rest, always);
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-13 - lmp-cs41 (33): R12, pause a warp under way and continue it (a new file).
//   Change set lmp-cs41
//   "/warp pause [reason]" (players in the chat; the console's /warp pause) stops the warp
//   under way for everyone, the warper too (a gate reason, WarpGateSystem.ShutFor), keeps
//   the warper's turn with its clock standing still, and ends at "/warp go" from the one who
//   paused, the console or the time keeper, or by itself after 5 minutes. One pause per
//   player per minute; never a spectator. Warp log kind "pause"; chat lines to everyone.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
