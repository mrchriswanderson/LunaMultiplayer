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

        private static readonly object Gate = new object();
        private static List<Window> _windows = new List<Window>();

        public static bool HoldOn { get; private set; }
        public static string HoldReason { get; private set; } = string.Empty;
        public static string WarpingPlayer { get; private set; } = string.Empty;
        /// <summary>When the gate was last told (UTC); MinValue: never (a server without the gate).</summary>
        public static DateTime ToldAt { get; private set; } = DateTime.MinValue;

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

        public static void Clear()
        {
            lock (Gate)
            {
                HoldOn = false;
                HoldReason = string.Empty;
                WarpingPlayer = string.Empty;
                _windows = new List<Window>();
                ToldAt = DateTime.MinValue;
            }
        }

        /// <summary>Why the gate is shut for everyone (the hold or a window), or null. A warp under way stops for these.</summary>
        public static string Shut()
        {
            if (HoldOn) return "the server's incident hold is on" + (HoldReason.Length > 0 ? " (" + HoldReason + ")" : string.Empty);
            var w = Windows;
            if (w.Length == 0) return null;
            return Describe(w[0]) + (w.Length > 1 ? $" (and {w.Length - 1} more)" : string.Empty);
        }

        /// <summary>Why this game may not start a warp now, or null.</summary>
        public static string WhyNoWarp()
        {
            var shut = Shut();
            if (shut != null) return shut;
            var me = SettingsSystem.CurrentSettings.PlayerName;
            var warping = WarpingPlayer;
            if (!string.IsNullOrEmpty(warping) && warping != me) return warping + " is warping: one warp at a time, so wait for it to end";
            return null;
        }

        /// <summary>This game's player has a no-warp window open: forced sync does not move it (lmp-cs16 sec. 4.1 rule 5).</summary>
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
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs27: the warp gate in the client (a new file).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs27-warp-gate.md
//   The hold or a window shuts the gate for everyone, this game's own player included
//   (Chris: "Nobody warps"); another player warping shuts it for the others only.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
