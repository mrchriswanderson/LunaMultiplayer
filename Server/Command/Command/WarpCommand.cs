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
                    TimeKeeperSystem.Clear();
                    return true;
                case "keeper":
                    if (rest.Length == 0) LunaLog.Normal("Time keeper: " + TimeKeeperSystem.Keeper);
                    else TimeKeeperSystem.SetKeeper(rest);
                    return true;
                case "ut":
                {
                    // FORK: lmp-cs27 (11) -- no warp request while the gate is closed
                    if ((why = WarpGateSystem.WhyNoWarp()) != null) { why = "Warp refused: " + why; break; }
                    var p = rest.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                    if (p.Length == 0 || !double.TryParse(p[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var ut)) { why = "Usage: /warp ut <UT> [reason]"; break; }
                    why = TimeKeeperSystem.Request(ut, p.Length > 1 ? p[1] : string.Empty);
                    break;
                }
                default:
                {
                    if ((why = WarpGateSystem.WhyNoWarp()) != null) { why = "Warp refused: " + why; break; } // FORK: lmp-cs27 (11)
                    if (!double.TryParse(first.TrimEnd('s'), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds) || seconds <= 0)
                    { why = "Usage: /warp <seconds> [reason] | /warp ut <UT> [reason] | /warp off | /warp keeper <player> | /warp"; break; }
                    why = TimeKeeperSystem.Request(TimeKeeperSystem.LatestUt() + seconds, rest);
                    break;
                }
            }
            if (why != null) LunaLog.Normal(why);
            return true;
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
// 2026-12-06 - lmp-cs26: the time keeper's warp request (a new file).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs26-time-keeper.md
//   Chris: "Now that we have a KSP in the server, we can request a Warp there ... and will
//   need for other schedule tasks like launch windows." Set from the console; kept in
//   Universe/WarpRequest.txt as a target UT; given in every universe query reply; the time
//   keeper's AI Bridge (the master by default) warps to it; done once the universe reaches it.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: the warp gate.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs27-warp-gate.md
//   (11) /warp and /warp ut refused while the hold is on or a no-warp window is open.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
