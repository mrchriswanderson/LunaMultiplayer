using LmpCommon.Enums;
using LmpCommon.Message.Data.Chat;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Server.System
{
    // FORK: lmp-cs27 (4) -- the warp gate: no-warp windows, one warp at a time, the hold, told to every game (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// The control tower's first part. A no-warp window (asked with /stay in LMP's chat or at the console) means nobody
    /// warps until it ends (no limit on its length). While a player warps, no other player starts
    /// a warp. The incident hold closes the gate too. Each game is told the gate's state at its join and on every change
    /// (WarpGateMsgData) and refuses warps itself, with the reason; the server refuses /warp while the gate is closed.
    /// Windows are kept in Universe/Windows.txt across a restart, and survive their owner's disconnect.
    /// </summary>
    public static class WarpGateSystem
    {
        public class Window
        {
            public string Owner;
            public string Reason;
            public DateTime Since;
            /// <summary>DateTime.MaxValue: open until ended.</summary>
            public DateTime Until;
            public bool Open => Until == DateTime.MaxValue;
        }

        private static string WindowsFile => Path.Combine(ServerContext.UniverseDirectory, "Windows.txt");
        private static readonly object Gate = new object();
        private static readonly List<Window> Windows = new List<Window>();
        private static bool _loaded;
        private static string _warping = string.Empty;
        // FORK: lmp-cs27 (23) -- players whose warp began while the gate was shut (the hold or a window)
        private static readonly HashSet<string> BeganShut = new HashSet<string>();

        // FORK: lmp-cs41 (5) -- R5: also on a server without a master that refuses every game older than lmp-cs41 (the gate,
        // its turns and its queue then work for every game, as with a master)
        /// <summary>
        /// The gate is told to the games only where every game runs this fork's client: forced sync on (a master), or WarpMode
        /// Subspace with GeneralSettings MinimumWarpProtocol 41 or more (older games are refused at the join).
        /// </summary>
        public static bool Active => ForcedSyncSystem.Active ||
                                     (WarpSettings.SettingsStore.WarpMode == WarpMode.Subspace && GeneralSettings.SettingsStore.MinimumWarpProtocol >= 41);

        public static string WarpingPlayer { get { lock (Gate) return _warping; } }

        public static Window[] Current()
        {
            Load();
            Expire();
            lock (Gate) return Windows.ToArray();
        }

        // FORK: lmp-cs41 (7) -- for everyone (the time keeper's skip, the announcements, the universe query): the hold, any
        // window, or a warp turn or queue in progress (R9: the keeper's skip only with no turn and no queue)
        /// <summary>Why no warp may start now, or null.</summary>
        public static string WhyNoWarp()
        {
            if (HoldSystem.On) return "the incident hold is on (" + HoldSystem.Reason + ")";
            var paused = WarpPauseSystem.Why(); // FORK: lmp-cs41 (33) -- R12: a pause stops every warp
            if (paused != null) return paused;
            var w = Current();
            if (w.Length > 0) return Describe(w[0]) + (w.Length > 1 ? " (and " + (w.Length - 1) + " more)" : string.Empty);
            var held = WarpTurnSystem.HeldFor(null); // FORK: lmp-cs41 (25) -- phase 3: any flight hold
            if (held != null) return held;
            return WarpTurnSystem.InProgress();
        }

        // FORK: lmp-cs41 (7) -- R4-126: a window's owner may warp inside its own window; everyone else stays shut out
        /// <summary>Why the gate is shut for this player by the incident hold or another player's no-warp window, or null.</summary>
        public static string ShutFor(string player)
        {
            if (HoldSystem.On) return "the incident hold is on (" + HoldSystem.Reason + ")";
            var paused = WarpPauseSystem.Why(); // FORK: lmp-cs41 (33) -- R12: for everyone, the warper too
            if (paused != null) return paused;
            var w = Current().Where(x => x.Owner != player).ToArray();
            if (w.Length > 0) return Describe(w[0]) + (w.Length > 1 ? " (and " + (w.Length - 1) + " more)" : string.Empty);
            // FORK: lmp-cs41 (25) -- phase 3: another player's flight hold shuts the gate as a window does (its own does not: H1)
            return WarpTurnSystem.HeldFor(player);
        }

        // FORK: lmp-cs41 (7) -- per player (the server's guard and the warp turns): the hold, another's window, another's
        // turn, another player warping ("one warp at a time" is now the server's rule too, not only the games')
        /// <summary>Why this player may not start a warp now, or null.</summary>
        public static string WhyNoWarp(string player)
        {
            var shut = ShutFor(player);
            if (shut != null) return shut;
            var turn = WarpTurnSystem.WhyNoWarpFor(player);
            if (turn != null) return turn;
            var warping = WarpingPlayer;
            if (!string.IsNullOrEmpty(warping) && warping != player) return warping + " is warping: one warp at a time";
            return null;
        }

        public static bool OwnsWindow(string player) => Current().Any(w => w.Owner == player);

        /// <summary>This player's warp under way began while the gate was shut (a client that refused nothing). A warp begun
        /// while the gate was open and stopped when it shut keeps the time it covered.</summary>
        public static bool WarpBeganWhileShut(string player) { lock (Gate) return BeganShut.Contains(player); }

        public static string Describe(Window w) =>
            "no-warp window by " + w.Owner + (string.IsNullOrEmpty(w.Reason) ? string.Empty : " (" + w.Reason + ")") +
            (w.Open ? ", open until ended" : ", until " + w.Until.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " UTC (" + Left(w) + " left)");

        private static string Left(Window w)
        {
            var s = (w.Until - DateTime.UtcNow).TotalSeconds;
            if (s < 120) return Math.Max(0, s).ToString("0", CultureInfo.InvariantCulture) + " s";
            if (s < 7200) return (s / 60).ToString("0", CultureInfo.InvariantCulture) + " min";
            if (s < 172800) return (s / 3600).ToString("0.#", CultureInfo.InvariantCulture) + " h";
            return (s / 86400).ToString("0.#", CultureInfo.InvariantCulture) + " days";
        }

        /// <summary>Open a window for owner: minutes > 0, or NaN for open until ended. A second window by the same owner replaces the first.</summary>
        public static string Open(string owner, double minutes, string reason)
        {
            Load();
            if (string.IsNullOrWhiteSpace(owner)) return "No owner for the window";
            var w = new Window
            {
                Owner = owner.Trim(),
                Reason = (reason ?? string.Empty).Trim(),
                Since = DateTime.UtcNow,
                Until = double.IsNaN(minutes) ? DateTime.MaxValue : DateTime.UtcNow.AddMinutes(minutes)
            };
            lock (Gate)
            {
                Windows.RemoveAll(x => x.Owner == w.Owner);
                Windows.Add(w);
                Save();
            }
            WarpTurnSystem.Log("window", w.Owner, "opened: " + Describe(w)); // FORK: lmp-cs41 (12) -- the warp log
            // FORK: lmp-cs41 (7) -- R4-126: its owner may still warp (the console's own window shuts everyone out)
            Announce("No warps: " + Describe(w) + ". " + (w.Owner == GeneralSettings.SettingsStore.ConsoleIdentifier ? "Nobody" : "Nobody but " + w.Owner) +
                     " warps until it ends (/stay off).");
            Broadcast();
            return null;
        }

        /// <summary>End owner's window (or every window, for "all"); returns how many ended.</summary>
        public static int End(string owner, string by)
        {
            Load();
            List<Window> gone;
            lock (Gate)
            {
                gone = Windows.Where(w => owner == "all" || w.Owner == owner).ToList();
                if (gone.Count == 0) return 0;
                Windows.RemoveAll(gone.Contains);
                Save();
            }
            // FORK: lmp-cs41 (10) -- "open again" only when nothing else shuts the gate (the hold, another window, a turn or queue)
            var open = WhyNoWarp() == null;
            foreach (var w in gone)
            {
                WarpTurnSystem.Log("window", w.Owner, "ended by " + by); // FORK: lmp-cs41 (12)
                Announce("No-warp window by " + w.Owner + " ended by " + by + (open ? ". Warps are open again." : "."));
            }
            Broadcast();
            return gone.Count;
        }

        // FORK: lmp-cs41 (13) -- given the words after "/stay" (the chat's table of warp commands splits the line)
        /// <summary>A /stay typed in LMP's chat by a player (the chat line itself is not relayed).</summary>
        public static void FromChat(ClientStructure client, string args)
        {
            args = (args ?? string.Empty).Trim();
            // FORK: lmp-cs20 (18) -- a spectator may list the no-warp windows but not open or end one (it would stop
            // the others' warps: a change to the shared universe)
            if (client.IsSpectator && args.Length > 0)
            {
                Tell(client, "A spectator cannot open or end a no-warp window (/stay alone lists them)");
                return;
            }
            var reply = Command(client.PlayerName, args, false);
            if (reply != null) Tell(client, reply);
        }

        /// <summary>
        /// "/stay" (list), "/stay &lt;minutes&gt; [reason]", "/stay open [reason]", "/stay off". At the console the owner may be
        /// named after "for" ("/stay 20 for Jeb docking") and "/stay off &lt;player|all&gt;" ends another's.
        /// Returns a line for the asker, or null.
        /// </summary>
        public static string Command(string asker, string args, bool console)
        {
            var parts = args.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            var first = parts.Length > 0 ? parts[0].ToLowerInvariant() : string.Empty;
            var rest = parts.Length > 1 ? parts[1].Trim() : string.Empty;
            if (first.Length == 0)
            {
                var w = Current();
                return w.Length == 0 ? "No no-warp windows." : string.Join("; ", w.Select(Describe)) + ".";
            }
            if (first == "off")
            {
                var who = console && rest.Length > 0 ? rest : asker;
                return End(who, console ? "the server" : asker) == 0 ? (who == "all" ? "No windows to end." : who + " has no no-warp window.") : null;
            }

            double minutes;
            if (first == "open") minutes = double.NaN;
            else if (!double.TryParse(first, NumberStyles.Float, CultureInfo.InvariantCulture, out minutes) || minutes <= 0 || double.IsInfinity(minutes))
                return "Usage: /stay <minutes> [reason] | /stay open [reason] | /stay off | /stay" + (console ? " (console: /stay <minutes> for <player> [reason], /stay off <player|all>)" : string.Empty);

            var owner = asker;
            if (console && rest.StartsWith("for ", StringComparison.OrdinalIgnoreCase))
            {
                var p = rest.Substring(4).Trim().Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
                if (p.Length > 0) owner = p[0];
                rest = p.Length > 1 ? p[1] : string.Empty;
            }
            return Open(owner, minutes, rest);
        }

        /// <summary>A client's subspace changed: -1 is a warp starting; anything else ends its warp.</summary>
        public static void SubspaceChanged(ClientStructure client, int newSubspace)
        {
            var changed = false;
            // FORK: lmp-cs41 (8) -- shut for this player (its own window does not count, another's turn does), and only where
            // the games are told the gate (where they are not, a window held back warps that no game had refused)
            var active = Active;
            var shut = newSubspace < 0 && active ? WhyNoWarp(client.PlayerName) : null;
            var shutByGate = newSubspace < 0 && active ? ShutFor(client.PlayerName) : null;
            lock (Gate)
            {
                if (newSubspace < 0)
                {
                    if (shut != null) BeganShut.Add(client.PlayerName); else BeganShut.Remove(client.PlayerName);
                    // FORK: lmp-cs41 (8) -- only a warp that may run holds "one warp at a time": one begun while shut gains no
                    // time (the guard) and does not keep the turn's owner waiting
                    if (string.IsNullOrEmpty(_warping) && shut == null) { _warping = client.PlayerName; changed = true; }
                }
                else if (_warping == client.PlayerName)
                {
                    _warping = string.Empty;
                    changed = true;
                }
            }
            // FORK: lmp-cs41 (8) -- a warp starting with the gate open for this player takes the turn, or queues it during
            // another's turn; a warp's end is the turn owner's last warp (the idle clock)
            if (active && !client.IsSpectator)
            {
                if (newSubspace < 0)
                {
                    if (shutByGate == null) WarpTurnSystem.WarpStarted(client);
                }
                else WarpTurnSystem.WarpEnded(client.PlayerName);
            }
            if (changed)
            {
                LunaLog.Normal(string.IsNullOrEmpty(WarpingPlayer) ? "Warp gate: " + client.PlayerName + " stopped warping" : "Warp gate: " + client.PlayerName + " is warping; other warps wait for its end");
                Broadcast();
            }
        }

        public static void Disconnected(string playerName)
        {
            var changed = false;
            lock (Gate)
            {
                if (_warping == playerName) { _warping = string.Empty; changed = true; }
                BeganShut.Remove(playerName);
            }
            if (changed) Broadcast();
            // FORK: lmp-cs41 (10) -- the forced sync forgets what it last told the player (it was never called), and the
            // player leaves the queue or its turn passes on
            ForcedSyncSystem.Forget(playerName);
            WarpTurnSystem.Disconnected(playerName);
            WarpCheckpointSystem.Disconnected(playerName); // FORK: lmp-cs41 (34)
        }

        /// <summary>Every game is told the gate's state.</summary>
        public static void Broadcast()
        {
            if (!Active) return;
            foreach (var client in ClientRetriever.GetAuthenticatedClients())
                SendTo(client);
        }

        public static void SendTo(ClientStructure client)
        {
            if (!Active) return;
            var w = Current();
            var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<WarpGateMsgData>();
            msg.HoldOn = HoldSystem.On;
            msg.HoldReason = HoldSystem.Reason ?? string.Empty;
            msg.WarpingPlayer = WarpingPlayer;
            msg.WindowCount = w.Length;
            msg.WindowOwners = w.Select(x => x.Owner).ToArray();
            msg.WindowReasons = w.Select(x => x.Reason).ToArray();
            msg.WindowSecondsLeft = w.Select(x => x.Open ? -1 : Math.Max(0, (x.Until - DateTime.UtcNow).TotalSeconds)).ToArray();
            // FORK: lmp-cs41 (9) -- the warp turn and its queue; the flight holds and the shared alarms (later phases) empty
            WarpTurnSystem.Snapshot(out var turnOwner, out var turnLeft, out var queue);
            msg.TurnOwner = turnOwner;
            msg.TurnSecondsLeft = turnLeft;
            // FORK: lmp-cs41 (25) -- phase 3: the flight holds, and the turn's clock standing still while one stands
            WarpTurnSystem.HoldSnapshot(out var holdOwners, out var holdReasons, out var holdLeft, out var turnPaused);
            msg.TurnPaused = turnPaused;
            msg.QueueCount = queue.Length;
            msg.Queue = queue;
            msg.HoldCount = holdOwners.Length;
            msg.HoldOwners = holdOwners;
            msg.HoldReasons = holdReasons;
            msg.HoldSecondsLeft = holdLeft;
            // FORK: lmp-cs41 (28) -- phase 2: the shared alarms
            var alarms = WarpAlarmSystem.Current();
            msg.AlarmCount = alarms.Length;
            msg.AlarmUts = alarms.Select(a => a.Ut).ToArray();
            msg.AlarmOwners = alarms.Select(a => a.Owner).ToArray();
            msg.AlarmNames = alarms.Select(a => a.Name).ToArray();
            // FORK: lmp-cs41 (33) -- R12: the pause
            WarpPauseSystem.Snapshot(out var pauseBy, out var pauseReason, out var pauseWarper, out var pauseLeft);
            msg.PauseBy = pauseBy;
            msg.PauseReason = pauseReason;
            msg.PauseWarper = pauseWarper;
            msg.PauseSecondsLeft = pauseLeft;
            MessageQueuer.SendToClient<WarpSrvMsg>(client, msg);
        }

        /// <summary>Ends windows whose time is up, every 5 s.</summary>
        public static async Task ExpireAsync(CancellationToken token)
        {
            while (ServerContext.ServerRunning)
            {
                try { Load(); Expire(); }
                catch (Exception e) { LunaLog.Error("Warp gate: " + e.Message); }
                try { await Task.Delay(5000, token); }
                catch (TaskCanceledException) { break; }
            }
        }

        private static void Expire()
        {
            List<Window> gone;
            lock (Gate)
            {
                gone = Windows.Where(w => !w.Open && w.Until <= DateTime.UtcNow).ToList();
                if (gone.Count == 0) return;
                Windows.RemoveAll(gone.Contains);
                Save();
            }
            // FORK: lmp-cs41 (10) -- Windows.Count was read here outside the lock; "open again" only when nothing else shuts the gate
            var open = WhyNoWarp() == null;
            foreach (var w in gone)
            {
                WarpTurnSystem.Log("window", w.Owner, "ended (its time is up)"); // FORK: lmp-cs41 (12)
                Announce("No-warp window by " + w.Owner + " ended (its time is up)" + (open ? ". Warps are open again." : "."));
            }
            Broadcast();
        }

        private static void Load()
        {
            lock (Gate)
            {
                if (_loaded) return;
                _loaded = true;
                try
                {
                    if (!File.Exists(WindowsFile)) return;
                    foreach (var line in File.ReadAllLines(WindowsFile))
                    {
                        var f = line.Split('\t');
                        if (f.Length < 3) continue;
                        var w = new Window
                        {
                            Owner = f[0],
                            Since = DateTime.ParseExact(f[1], "o", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                            Until = f[2] == "open" ? DateTime.MaxValue : DateTime.ParseExact(f[2], "o", CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind),
                            Reason = f.Length > 3 ? f[3] : string.Empty
                        };
                        Windows.Add(w);
                        LunaLog.Warning("Warp gate: " + Describe(w));
                    }
                }
                catch (Exception e) { LunaLog.Error("Could not read " + WindowsFile + ": " + e.Message); }
            }
        }

        /// <summary>(under Gate)</summary>
        private static void Save()
        {
            try
            {
                if (Windows.Count == 0) { if (File.Exists(WindowsFile)) File.Delete(WindowsFile); return; }
                File.WriteAllLines(WindowsFile, Windows.Select(w => string.Join("\t", w.Owner, w.Since.ToString("o", CultureInfo.InvariantCulture),
                    w.Open ? "open" : w.Until.ToString("o", CultureInfo.InvariantCulture), (w.Reason ?? string.Empty).Replace('\t', ' ').Replace('\n', ' '))));
            }
            catch (Exception e) { LunaLog.Error("Could not write " + WindowsFile + ": " + e.Message); }
        }

        // FORK: lmp-cs41 (11) -- public: the warp turns and the incident hold are announced through it too
        /// <summary>To the server's log and every game's chat.</summary>
        public static void Announce(string text)
        {
            LunaLog.Warning("Warp gate: " + text);
            var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<ChatMsgData>();
            msg.From = GeneralSettings.SettingsStore.ConsoleIdentifier;
            msg.Text = text;
            msg.Relay = true;
            MessageQueuer.SendToAllClients<ChatSrvMsg>(msg);
        }

        // FORK: lmp-cs41 (11) -- public: the warp turns' replies go through it too
        /// <summary>To one game's chat (not relayed).</summary>
        public static void Tell(ClientStructure client, string text)
        {
            var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<ChatMsgData>();
            msg.From = GeneralSettings.SettingsStore.ConsoleIdentifier;
            msg.Text = text;
            msg.Relay = false;
            MessageQueuer.SendToClient<ChatSrvMsg>(client, msg);
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs27: the warp gate (a new file).
//   Change set lmp-cs27
//   A window means nobody warps: nothing should work while a window is open; no limit
//   on a window (possibly months). Windows from /stay in LMP's chat (the asker's) or
//   the console (any player's, or "all" to end);
//   kept in Universe/Windows.txt; announced in every game's chat and the log. One warp at a
//   time: the first player to warp holds the gate until its warp ends or it disconnects.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27 (23): the server's guard (19) holds back only a warp that began
//   while the gate was shut. A warp begun with the gate open and stopped when the hold or
//   a window shut it (in a test a player's warp ended in a new subspace the second the
//   hold went on) keeps the time it covered; clamping it would leave that game's clock
//   ahead of its own subspace.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs20 (18): a spectator's /stay only lists.
//   Change set lmp-cs20
//   A spectator's "/stay <minutes>", "/stay open" or "/stay off" in the chat is refused
//   with a line to it: a no-warp window stops the others' warps.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (5) Active (R5): also with WarpMode Subspace and GeneralSettings MinimumWarpProtocol 41
//   or more, without a master: every game there speaks the gate and its turns.
//   (7) R4-126: a window's owner may warp inside its own window (ShutFor); everyone else
//   stays shut out. WhyNoWarp(player), for the server's guard and the turns: the hold,
//   another's window, another's turn (WarpTurnSystem), another player warping, so "one
//   warp at a time" is the server's rule too. WhyNoWarp() for everyone (the time keeper,
//   the announcements, the universe query) adds a turn or queue in progress (R9).
//   (8) SubspaceChanged: a warp begun while shut for its player (per player) is marked for
//   the guard and does not hold the gate; a warp with the gate open for its player takes
//   the turn or is queued (WarpTurnSystem.WarpStarted); a warp's end feeds the turn's idle
//   clock. Nothing is marked where the games are not told the gate (Active false): a
//   window there clamped warps that no game had refused.
//   (9) SendTo fills the gate message's turn and queue (holds and alarms empty).
//   (10) Small faults: Expire read Windows.Count outside its lock; "Warps are open again"
//   only when nothing else shuts the gate; at a disconnect ForcedSyncSystem.Forget (never
//   called before) and WarpTurnSystem.Disconnected.
//   (11) Announce and Tell public (the turns and the incident hold speak through them).
//   (12) Windows opened and ended go to the warp log. A window's announcement says its
//   owner may still warp (R4-126).
//   (13) FromChat takes the words after "/stay" (the chat's command table splits them).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 3): flight holds in the gate.
//   Change set lmp-cs41
//   (25) ShutFor(player) and WhyNoWarp() add another player's (any, for everyone) flight
//   hold, so the subspace guard, the turn taking and the time keeper's /warp all see it;
//   SendTo fills the gate message's hold block and TurnPaused.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 2): SendTo fills the gate message's alarm block.
//   Change set lmp-cs41 (28).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
