using Server.Command.Command.Base;
using Server.Log;
using Server.System;
using System;
using System.Globalization;

namespace Server.Command.Command
{
    // FORK: lmp-cs26 -- "warp <seconds> [reason] | warp ut <UT> [reason] | warp off | warp keeper <player> | warp":
    // the time keeper's warp request, from the console
    public class WarpCommand : SimpleCommand
    {
        public override bool Execute(string commandArgs)
        {
            var args = (commandArgs ?? string.Empty).Trim();
            var parts = args.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            var first = parts.Length > 0 ? parts[0].ToLowerInvariant() : string.Empty;
            var rest = parts.Length > 1 ? parts[1].Trim() : string.Empty;
            string why = null;
            switch (first)
            {
                case "":
                    var latest = TimeKeeperSystem.LatestUt();
                    LunaLog.Normal(TimeKeeperSystem.Pending
                        ? "Warp request pending since " + TimeKeeperSystem.Since + ": " + TimeKeeperSystem.Keeper + " to UT " + TimeKeeperSystem.Fmt(TimeKeeperSystem.ToUt) + " (latest " + TimeKeeperSystem.Fmt(latest) + ")" + (string.IsNullOrEmpty(TimeKeeperSystem.Reason) ? "" : ": " + TimeKeeperSystem.Reason)
                        : "No warp request. Time keeper: " + TimeKeeperSystem.Keeper + "; the universe's latest UT " + TimeKeeperSystem.Fmt(latest));
                    return true;
                case "off":
                {
                    // FORK: lmp-cs41 (15) -- a keeper's warp under way when its request is called off: told to every game too
                    var running = TimeKeeperSystem.Pending && WarpGateSystem.WarpingPlayer == TimeKeeperSystem.Keeper;
                    var toUt = TimeKeeperSystem.ToUt;
                    TimeKeeperSystem.Clear();
                    if (running)
                        WarpGateSystem.Announce("The time keeper's warp to UT " + TimeKeeperSystem.Fmt(toUt) + " was called off at the server's console (" +
                                                TimeKeeperSystem.Keeper + " is warping toward it).");
                    return true;
                }
                // FORK: lmp-cs41 (33) -- R12: the console pauses the warp under way, or ends a pause (anyone's), always
                case "pause":
                    why = WarpPauseSystem.Pause(WarpPauseSystem.Console, rest, true) ?? "Paused.";
                    break;
                case "go":
                    why = WarpPauseSystem.Go(WarpPauseSystem.Console, true) ?? "The pause ended.";
                    break;
                case "keeper":
                    if (rest.Length == 0) LunaLog.Normal("Time keeper: " + TimeKeeperSystem.Keeper);
                    else TimeKeeperSystem.SetKeeper(rest);
                    return true;
                case "ut":
                {
                    // FORK: lmp-cs27 (11) -- no warp request while the gate is closed
                    // FORK: lmp-cs41 (15) -- nor during a warp turn or while players are queued for one (R9: WhyNoWarp() for everyone)
                    if ((why = WarpGateSystem.WhyNoWarp()) != null) { why = "Warp refused: " + why; break; }
                    var p = rest.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length == 0 || !double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var ut)) { why = "Usage: /warp ut <UT> [reason]"; break; }
                    why = TimeKeeperSystem.Request(AlarmCut(ut), p.Length > 1 ? p[1] : string.Empty); // FORK: lmp-cs41 (28)
                    break;
                }
                default:
                {
                    if ((why = WarpGateSystem.WhyNoWarp()) != null) { why = "Warp refused: " + why; break; } // FORK: lmp-cs27 (11), lmp-cs41 (15) (R9)
                    if (!double.TryParse(first.TrimEnd('s'), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || seconds <= 0)
                    { why = "Usage: /warp <seconds> [reason] | /warp ut <UT> [reason] | /warp off | /warp keeper <player> | /warp pause [reason] | /warp go | /warp"; break; }
                    why = TimeKeeperSystem.Request(AlarmCut(TimeKeeperSystem.LatestUt() + seconds), rest); // FORK: lmp-cs41 (28)
                    break;
                }
            }
            if (why != null) LunaLog.Normal(why);
            return true;
        }

        // FORK: lmp-cs41 (28) -- phase 2: the time keeper's target cut to 60 s before the first alarm on the way (R8: every warp)
        private static double AlarmCut(double ut)
        {
            var cut = WarpAlarmSystem.CutAt(TimeKeeperSystem.LatestUt(), ut, out var by);
            if (by == null) return ut;
            var line = "Warp target UT " + TimeKeeperSystem.Fmt(ut) + " cut to UT " + TimeKeeperSystem.Fmt(cut) + ", " + WarpAlarmSystem.LeadSeconds + " s before " + WarpAlarmSystem.Describe(by);
            LunaLog.Normal(line);
            WarpTurnSystem.Log("alarm", "server console", line);
            return cut;
        }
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
// 2026-12-06 - lmp-cs27: the warp gate.
//   Change set lmp-cs27
//   (11) /warp and /warp ut refused while the hold is on or a no-warp window is open.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (15) /warp <seconds> and /warp ut are refused during a warp turn or while players are
//   queued for one (R9: the keeper's skip only with no turn and no queue; the
//   everyone-WhyNoWarp). /warp off while the keeper is warping toward its request also
//   says so in every game's chat. The chat's /warp is the players' turn command
//   (WarpTurnSystem); this console /warp keeps its meaning.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 2): the time keeper's target cut to 60 s before the first
//   shared alarm on the way (AlarmCut), in the log and the warp log. Change set lmp-cs41 (28).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
