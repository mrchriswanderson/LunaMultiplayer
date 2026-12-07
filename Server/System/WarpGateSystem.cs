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
    /// warps until it ends (Chris: "Nobody warps"; no limit on its length). While a player warps, no other player starts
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

        /// <summary>The gate is told to the games only where forced sync is on: every game there runs this fork's client.</summary>
        public static bool Active => ForcedSyncSystem.Active;

        public static string WarpingPlayer { get { lock (Gate) return _warping; } }

        public static Window[] Current()
        {
            Load();
            Expire();
            lock (Gate) return Windows.ToArray();
        }

        /// <summary>Why no warp may start now, or null.</summary>
        public static string WhyNoWarp()
        {
            if (HoldSystem.On) return "the incident hold is on (" + HoldSystem.Reason + ")";
            var w = Current();
            if (w.Length > 0) return Describe(w[0]) + (w.Length > 1 ? " (and " + (w.Length - 1) + " more)" : string.Empty);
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
            Announce("No warps: " + Describe(w) + ". Nobody warps until it ends (/stay off).");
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
            foreach (var w in gone)
                Announce("No-warp window by " + w.Owner + " ended by " + by + (Current().Length == 0 && !HoldSystem.On ? ". Warps are open again." : "."));
            Broadcast();
            return gone.Count;
        }

        /// <summary>A /stay typed in LMP's chat by a player (the chat line itself is not relayed).</summary>
        public static void FromChat(ClientStructure client, string text)
        {
            var args = text.Length > 5 ? text.Substring(5).Trim() : string.Empty;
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
        /// named after "for" ("/stay 20 for Player1 docking") and "/stay off &lt;player|all&gt;" ends another's.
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
            var shut = newSubspace < 0 ? WhyNoWarp() : null;
            lock (Gate)
            {
                if (newSubspace < 0)
                {
                    if (shut != null) BeganShut.Add(client.PlayerName); else BeganShut.Remove(client.PlayerName);
                    if (string.IsNullOrEmpty(_warping)) { _warping = client.PlayerName; changed = true; }
                }
                else if (_warping == client.PlayerName)
                {
                    _warping = string.Empty;
                    changed = true;
                }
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
            foreach (var w in gone)
                Announce("No-warp window by " + w.Owner + " ended (its time is up)" + (Windows.Count == 0 && !HoldSystem.On ? ". Warps are open again." : "."));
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

        /// <summary>To the server's log and every game's chat.</summary>
        private static void Announce(string text)
        {
            LunaLog.Warning("Warp gate: " + text);
            var msg = ServerContext.ServerMessageFactory.CreateNewMessageData<ChatMsgData>();
            msg.From = GeneralSettings.SettingsStore.ConsoleIdentifier;
            msg.Text = text;
            msg.Relay = true;
            MessageQueuer.SendToAllClients<ChatSrvMsg>(msg);
        }

        private static void Tell(ClientStructure client, string text)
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
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs27: the warp gate (a new file).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs27-warp-gate.md
//   Chris (2026-12-06): a window means "Nobody warps"; "nothing should have worked if
//   there was a window requested"; no limit on a window ("possibly months"). Windows from
//   /stay in LMP's chat (the asker's) or the console (any player's, or "all" to end);
//   kept in Universe/Windows.txt; announced in every game's chat and the log. One warp at a
//   time: the first player to warp holds the gate until its warp ends or it disconnects.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27 (23): the server's guard (19) holds back only a warp that began
//   while the gate was shut. A warp begun with the gate open and stopped when the hold or
//   a window shut it (G2 on 8801: Player2's warp ended in a new subspace the second the
//   hold went on) keeps the time it covered; clamping it would leave that game's clock
//   ahead of its own subspace.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs20 (18): a spectator's /stay only lists.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs20-spectator.md
//   A spectator's "/stay <minutes>", "/stay open" or "/stay off" in the chat is refused
//   with a line to it: a no-warp window stops the others' warps.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
