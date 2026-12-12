using System;
using System.Globalization;

namespace LmpCommon
{
    // FORK: lmp-cs17 (2) -- which fork build this is: the newest change set in it, its commit, when it was built
    /// <summary>
    /// The fork's build, shown in the client's status window and the server's log, and sent by the server to every
    /// game in the handshake reply. Upstream's own number (LmpVersioning, "0.30.0") is the same in every fork build,
    /// so it cannot tell builds apart; this can. The commit and the build time are compiled in by LmpCommon.csproj
    /// (target ForkBuildStamp), so copying the DLL to another computer does not change them.
    /// </summary>
    public static class ForkInfo
    {
        /// <summary>The fork change sets that set this build apart (lmp-csNN): the newest, or a "+" list on a branch that combines them. Bump it with each change set.</summary>
        public const string ChangeSet = "lmp-cs26+lmp-cs27+lmp-cs15+lmp-cs20+lmp-cs41"; // FORK: lmp-cs20 (3), lmp-cs41 (3)

        // FORK: lmp-cs41 (3) -- the warp-turn protocol of lmp-cs41, sent in the handshake request
        /// <summary>
        /// The warp protocol this build speaks: 41 = warp turns and the queue (change set lmp-cs41). Sent at the join; a server
        /// whose GeneralSettings MinimumWarpProtocol is above it refuses the game. Raise it only for a change whose rule the server
        /// cannot enforce alone (fields appended to the gate message need no raise: older builds ignore them).
        /// </summary>
        public const int WarpProtocol = 41;

        // FORK: lmp-cs19 (1) -- the fork's release, "r1", "r2" ...: shown as "0.30.0r1" (upstream's number stays the protocol version)
        /// <summary>The fork's release (change set lmp-cs19). Bump it with each release, tag the commit with it.</summary>
        public const string Release = "r4-pre"; // FORK: lmp-cs15 (9), R4-27 (r4): r4 in work

        /// <summary>Upstream's version with the fork's release: "0.30.0r1". For people and logs only; games and servers still compare LmpVersioning.</summary>
        public static string Version => LmpVersioning.CurrentVersion.ToString(3) + Release;

        /// <summary>The git commit built, short; "+changes" when the working copy had uncommitted changes; "unknown" without git.</summary>
        public static string Commit => ForkBuildStamp.Commit;

        /// <summary>When it was built, "yy-MM-dd HH:mm" Pacific time (the project's clock), or UTC when that zone is not known.</summary>
        public static string Built
        {
            get
            {
                if (_built != null) return _built;
                try
                {
                    var utc = DateTime.SpecifyKind(DateTime.ParseExact(ForkBuildStamp.BuiltUtc, "yyyyMMddHHmm", CultureInfo.InvariantCulture), DateTimeKind.Utc);
                    var zone = Pacific();
                    _built = zone != null
                        ? TimeZoneInfo.ConvertTimeFromUtc(utc, zone).ToString("yy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " PT"
                        : utc.ToString("yy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC";
                }
                catch (Exception)
                {
                    _built = "unknown";
                }
                return _built;
            }
        }

        /// <summary>One line: "lmp-cs17, built 26-12-06 07:05 PT, commit 1a2b3c4".</summary>
        public static string Text => $"{Version} ({ChangeSet}), built {Built}, commit {Commit}"; // FORK: lmp-cs19 (1)

        // FORK: R4-30 (r4) -- releases put in order, for the server's version check at each join
        /// <summary>
        /// Orders two fork releases: "r3-pre" before "r3", "r3" before "r4-pre". Negative when a is older, 0 the same,
        /// positive newer; null when either is not a release (empty: a game older than r4 or upstream LMP).
        /// </summary>
        public static int? CompareReleases(string a, string b)
        {
            var ra = ReleaseRank(a);
            var rb = ReleaseRank(b);
            if (ra < 0 || rb < 0) return null;
            return ra.CompareTo(rb);
        }

        /// <summary>"r4" 9, "r4-pre" 8 (any "-" suffix is a pre-release), -1 when it is not a release.</summary>
        private static int ReleaseRank(string release)
        {
            if (string.IsNullOrEmpty(release)) return -1;
            var text = release.Trim().ToLowerInvariant();
            if (text.Length < 2 || text[0] != 'r') return -1;
            var dash = text.IndexOf('-');
            var digits = dash < 0 ? text.Substring(1) : text.Substring(1, dash - 1);
            if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var number) || number > 100000) return -1;
            return number * 2 + (dash < 0 ? 1 : 0);
        }

        /// <summary>The commit without the "+changes" mark, for telling two builds apart; empty when not known.</summary>
        public static string CommitBase(string commit)
        {
            if (string.IsNullOrEmpty(commit) || commit == "unknown") return string.Empty;
            var plus = commit.IndexOf('+');
            return plus < 0 ? commit : commit.Substring(0, plus);
        }

        private static string _built;

        private static TimeZoneInfo Pacific()
        {
            foreach (var id in new[] { "America/Los_Angeles", "Pacific Standard Time" })
            {
                try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
                catch (Exception) { }
            }
            return null;
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs17: which server, which build (a new file).
//   Change set lmp-cs17
//   The fork build's change set, commit and build time, for the status window, the
//   server's log and the handshake reply (to see which build runs).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs19: the fork's releases (r1, r2 ...).
//   Change set lmp-cs19
//   The release shown as "0.30.0r1" (ForkInfo.Version) where people read the version:
//   the status window, the start lines, the console titles, the master server's page
//   (so that each release of this fork is seen clearly).
//   Upstream's 0.30.0 stays the version games and servers compare.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs24: the server's universe as a query point.
//   Change set lmp-cs25
//   (1) ChangeSet lmp-cs25.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs15: co-op career (r3).
//   Change set lmp-cs15
//   ChangeSet lmp-cs26+lmp-cs27+lmp-cs15.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs20 (3): ChangeSet lmp-cs26+lmp-cs27+lmp-cs15+lmp-cs20 (the spectator role, merged into r3).
//   Change set lmp-cs20
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs15 (9): Release "r3-pre" (r3's builds said "r2-pre": finding N16 at the r3 install).
//   Change set lmp-cs15
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (3) ChangeSet gains lmp-cs41; WarpProtocol = 41, sent in the handshake request so a
//   server with GeneralSettings MinimumWarpProtocol 41 refuses a game without warp turns.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
