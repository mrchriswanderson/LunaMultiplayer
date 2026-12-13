using Server.Client;
using Server.Context;
using Server.Log;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Server.System
{
    // FORK: lmp-cs41 (6) -- warp turns, the queue and the warp log (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// One player warps at a time, in turns. A player who starts a warp while the gate is open for it (no incident hold, no
    /// other player's no-warp window) and nobody holds the turn takes the turn: for TurnSeconds of real time it may warp, stop
    /// and warp again. Anyone else who warps or asks (/warp turn) meanwhile is queued, first come first served, and told its
    /// place, again whenever it moves. The turn ends at /warp done, when its owner leaves, after IdleSeconds without a warp by
    /// its owner (not while it warps, nor while its game says it is busy: a program or a flight plan runs), or at TurnSeconds
    /// while someone waits; with nobody waiting it is never cut at TurnSeconds and lapses quietly once idle. The first player
    /// queued then gets it. Every change is told to every game (WarpGateSystem.Broadcast); the server's subspace guard refuses
    /// the time gained by a warp begun during another player's turn. Turns and the queue are not kept across a restart (every
    /// game joins again). Turn, queue, warp, clamp, window, hold and keeper events go to Universe/WarpLog.txt.
    /// No chat or gate message is sent while the lock is held (Outcome, Deliver).
    /// </summary>
    public static class WarpTurnSystem
    {
        /// <summary>A turn's length while someone waits, in seconds of real time.</summary>
        public const int TurnSeconds = 300;
        /// <summary>A turn ends this long after its owner's last warp (not while it warps or its game says busy).</summary>
        public const int IdleSeconds = 180;
        /// <summary>A busy report not renewed for this long is dropped (a game renews it every 60 s).</summary>
        private const int BusyStaleSeconds = 150;
        /// <summary>While a turn runs, every game is told the gate again this often.</summary>
        private const int RetellSeconds = 10;
        private const int LogMaxLines = 5000;
        private const int LogKeepLines = 4000;

        private const string YourTurn = "Your warp turn: 5 minutes (/warp done ends it early)";
        private const string NoTurnsHere = "This server keeps no warp turns (they need WarpMode Subspace with WarpSettings MasterPlayerName set or GeneralSettings MinimumWarpProtocol 41)";

        private class Waiting
        {
            public string Name;
            public DateTime Since;
        }

        private class Report
        {
            public string Why;
            public DateTime At;
        }

        // FORK: lmp-cs41 (25) -- phase 3: a flight hold, as the player's game reports it (WarpStateMsgData HoldOn, HoldReason)
        private class FlightHold
        {
            public string Reason;
            public DateTime Since, At;
        }

        /// <summary>What a change has to say, delivered once the lock is released.</summary>
        private class Outcome
        {
            public readonly List<string> Announce = new List<string>();
            public readonly List<KeyValuePair<string, string>> Tell = new List<KeyValuePair<string, string>>();
            public bool Changed;

            public void TellTo(string player, string text) => Tell.Add(new KeyValuePair<string, string>(player, text));
        }

        private static readonly object Turn = new object();
        private static string _owner = string.Empty;
        private static DateTime _start, _lastWarp, _toldAt;
        private static readonly List<Waiting> Queue = new List<Waiting>();
        private static readonly Dictionary<string, Report> Busy = new Dictionary<string, Report>();
        // FORK: lmp-cs41 (25) -- the flight holds, by player; dropped when not renewed for HoldStaleSeconds (a game renews every 60 s)
        private static readonly Dictionary<string, FlightHold> Holds = new Dictionary<string, FlightHold>();
        private const int HoldStaleSeconds = 150;
        private static DateTime _lastTick = DateTime.MinValue;

        private static string LogFile => Path.Combine(ServerContext.UniverseDirectory, "WarpLog.txt");
        private static readonly object LogLock = new object();
        private static int _logLines = -1;

        /// <summary>The player holding the warp turn; empty: none.</summary>
        public static string Owner { get { lock (Turn) return _owner; } }

        /// <summary>The turn's owner, its seconds left (-1: no turn) and the queue, for the gate message.</summary>
        public static void Snapshot(out string owner, out double secondsLeft, out string[] queue)
        {
            lock (Turn)
            {
                owner = _owner;
                secondsLeft = _owner.Length == 0 ? -1 : LeftSeconds();
                queue = Queue.Select(q => q.Name).ToArray();
            }
        }

        // FORK: lmp-cs41 (25) -- phase 3: the flight holds for the gate message, and whether the turn's clock stands still
        /// <summary>The flight holds (owner, reason, -1: while it lasts) and whether a turn is paused by them.</summary>
        public static void HoldSnapshot(out string[] owners, out string[] reasons, out double[] secondsLeft, out bool turnPaused)
        {
            lock (Turn)
            {
                owners = Holds.Keys.ToArray();
                reasons = owners.Select(o => Holds[o].Reason).ToArray();
                secondsLeft = owners.Select(o => -1.0).ToArray();
                turnPaused = _owner.Length > 0 && (Holds.Count > 0 || WarpPauseSystem.On); // FORK: lmp-cs41 (33) -- R12: a pause too
            }
        }

        /// <summary>Another player's flight hold that keeps this player from warping (never its own: review H1), or null; with player
        /// null, any hold (the time keeper's skip, the announcements).</summary>
        public static string HeldFor(string player)
        {
            lock (Turn)
            {
                var others = Holds.Where(h => h.Key != player).ToList();
                if (others.Count == 0) return null;
                var first = others[0];
                return "held by " + first.Key + "'s flight (" + first.Value.Reason + ", " + Span((DateTime.UtcNow - first.Value.Since).TotalSeconds) + " so far)"
                       + (others.Count > 1 ? " and " + (others.Count - 1) + " more" : string.Empty) + ": no warp until it ends";
            }
        }

        /// <summary>Why this player may not warp because another player holds the warp turn, or null.</summary>
        public static string WhyNoWarpFor(string player)
        {
            lock (Turn)
            {
                if (_owner.Length == 0 || _owner == player) return null;
                if (Spent()) return null; // FORK: lmp-cs41 (30) -- a spent turn gives way at once
                // FORK: lmp-cs41 (36) -- R4-234: a player with a flight hold of its own warps inside it past another's turn: the hold
                // keeps the turn's owner from warping anyway (one warp at a time stands) and stands its clock still, so the turn never
                // ran out and the holding flight (a lander's coast to its burn) could not warp either: nobody could
                if (Holds.ContainsKey(player)) return null;
                var place = PlaceOf(player);
                return _owner + " has the warp turn (" + Span(LeftSeconds()) + " left): " + (place > 0 ? "you are queued " + Ordinal(place) : "/warp turn queues you");
            }
        }

        /// <summary>A turn or a queue in progress, for everyone (the time keeper's skip waits for both: R9), or null.</summary>
        public static string InProgress()
        {
            lock (Turn)
            {
                if (_owner.Length > 0) return _owner + " has the warp turn (" + Span(LeftSeconds()) + " left)" + (Queue.Count > 0 ? ", " + Queue.Count + " queued" : string.Empty);
                return Queue.Count > 0 ? Queue.Count + " queued for the warp turn" : null;
            }
        }

        /// <summary>
        /// A player's warp started while the gate is open for it (no hold, no other player's window): it takes the turn when nobody
        /// holds it; during another player's turn it is queued and told (the server's guard refuses the time that warp gains).
        /// </summary>
        public static void WarpStarted(ClientStructure client)
        {
            var o = new Outcome();
            var player = client.PlayerName;
            lock (Turn)
            {
                if (_owner.Length == 0)
                {
                    Grant(player, "took it by warping", o);
                    o.Announce.Add(player + " has the warp turn (" + Span(TurnSeconds) + ").");
                }
                else if (_owner == player)
                {
                    _lastWarp = DateTime.UtcNow;
                }
                else if (Spent())
                {
                    // FORK: lmp-cs41 (30) -- a turn whose time is up, with nobody waiting and no hold, gives way to the next warp at once
                    EndTurn("ended: its " + TurnSeconds / 60 + " minutes are up", o);
                    Grant(player, "took it by warping", o);
                    o.Announce.Add(player + " has the warp turn (" + Span(TurnSeconds) + ").");
                }
                else if (Holds.ContainsKey(player))
                {
                    // FORK: lmp-cs41 (36) -- R4-234: a flight warping inside its own hold: the turn stays with its owner, not queued
                }
                else
                {
                    var place = Enqueue(player, o);
                    o.TellTo(player, _owner + " has the warp turn (" + Span(LeftSeconds()) + " left): you are queued " + Ordinal(place) + " of " + Queue.Count + "; /warp done leaves the queue");
                }
            }
            Deliver(o);
        }

        /// <summary>A player's warp ended (or it moved to a subspace): for the turn's owner, its last warp is now.</summary>
        public static void WarpEnded(string player)
        {
            lock (Turn)
            {
                if (_owner == player) _lastWarp = DateTime.UtcNow;
            }
        }

        /// <summary>"/warp turn": the turn now when nobody holds it, else a place in the queue. Returns the line for the asker.</summary>
        public static string Request(ClientStructure client)
        {
            var player = client.PlayerName;
            var shut = WarpGateSystem.ShutFor(player);
            if (shut != null) return "No warp turn now: " + shut + ". Nobody is queued while it lasts; ask again when it ends.";

            var o = new Outcome();
            string reply;
            lock (Turn)
            {
                if (_owner.Length == 0)
                {
                    Grant(player, "asked with /warp turn", o);
                    o.Announce.Add(player + " has the warp turn (" + Span(TurnSeconds) + ").");
                    reply = YourTurn;
                }
                else if (_owner == player)
                {
                    reply = "Your warp turn: " + Span(LeftSeconds()) + " left (/warp done ends it)";
                }
                else if (Spent())
                {
                    // FORK: lmp-cs41 (30) -- a spent turn gives way at once
                    EndTurn("ended: its " + TurnSeconds / 60 + " minutes are up", o);
                    Grant(player, "asked with /warp turn", o);
                    o.Announce.Add(player + " has the warp turn (" + Span(TurnSeconds) + ").");
                    reply = YourTurn;
                }
                else
                {
                    var place = Enqueue(player, o);
                    reply = _owner + " has the warp turn (" + Span(LeftSeconds()) + " left): you are queued " + Ordinal(place) + " of " + Queue.Count + "; /warp done leaves the queue";
                }
            }
            Deliver(o);
            return reply;
        }

        /// <summary>"/warp done": ends the player's turn (the first queued gets it) or takes it out of the queue. A line for the asker, or null.</summary>
        public static string Done(string player)
        {
            var o = new Outcome();
            string reply = null;
            lock (Turn)
            {
                if (_owner == player) EndTurn("ended by " + player, o);
                else if (PlaceOf(player) > 0)
                {
                    Dequeue(player, "left the queue (/warp done)", o);
                    reply = "You left the warp queue.";
                }
                else reply = "You have no warp turn and are not queued.";
            }
            Deliver(o);
            return reply;
        }

        /// <summary>A game's busy report (WarpStateMsgData): while busy, its owner's turn does not end for lack of warps.</summary>
        public static void SetBusy(string player, string why)
        {
            why = (why ?? string.Empty).Trim();
            string before;
            lock (Turn)
            {
                before = Busy.TryGetValue(player, out var was) ? was.Why : string.Empty;
                if (why.Length == 0) Busy.Remove(player);
                else Busy[player] = new Report { Why = why, At = DateTime.UtcNow };
            }
            if (before != why)
                LunaLog.Normal("Warp turn: " + player + (why.Length == 0 ? " is no longer busy" : " is busy: " + why));
        }

        // FORK: lmp-cs41 (25) -- phase 3: a game's flight hold (the craft it flies is in the air, coming down into it, coming down
        // to an airless ground, or under power): the gate shuts for every other player, a turn's clock stands still; told to all
        /// <summary>A game's flight hold report (WarpStateMsgData): on with its reason, renewed every 60 s, or off.</summary>
        public static void SetHold(string player, bool on, string reason)
        {
            reason = (reason ?? string.Empty).Trim();
            if (reason.Length > 120) reason = reason.Substring(0, 120);
            if (on && reason.Length == 0) reason = "a flight";
            var o = new Outcome();
            var now = DateTime.UtcNow;
            lock (Turn)
            {
                Holds.TryGetValue(player, out var was);
                if (on && was == null)
                {
                    Holds[player] = new FlightHold { Reason = reason, Since = now, At = now };
                    Log("hold", player, "began: " + reason);
                    o.Announce.Add(player + "'s flight holds the warp: " + reason + ".");
                    o.Changed = true;
                }
                else if (on)
                {
                    was.At = now;
                    if (was.Reason != reason)
                    {
                        Log("hold", player, "now: " + reason);
                        was.Reason = reason;
                        o.Changed = true;
                    }
                }
                else if (was != null)
                {
                    Holds.Remove(player);
                    Log("hold", player, "ended after " + Span((now - was.Since).TotalSeconds));
                    o.Announce.Add(player + "'s flight hold ended" + (Holds.Count == 0 ? ": the warp is open again." : "."));
                    o.Changed = true;
                }
            }
            Deliver(o);
        }

        /// <summary>A player left: out of the queue; its turn passes on.</summary>
        public static void Disconnected(string player)
        {
            var o = new Outcome();
            lock (Turn)
            {
                Busy.Remove(player);
                // FORK: lmp-cs41 (25) -- its flight hold ends with it
                if (Holds.Remove(player)) { Log("hold", player, "ended: the player left"); o.Announce.Add(player + "'s flight hold ended (left the server)."); o.Changed = true; }
                if (PlaceOf(player) > 0) Dequeue(player, "left the queue (left the server)", o);
                if (_owner == player) EndTurn("ended: its owner left", o);
            }
            Deliver(o);
        }

        /// <summary>The turn's clock, every second.</summary>
        public static async Task TickAsync(CancellationToken token)
        {
            while (ServerContext.ServerRunning)
            {
                try { Tick(); }
                catch (Exception e) { LunaLog.Error("Warp turn: " + e.Message); }
                try { await Task.Delay(1000, token); }
                catch (TaskCanceledException) { break; }
            }
        }

        private static void Tick()
        {
            WarpPauseSystem.Tick(); // FORK: lmp-cs41 (33) -- R12: a pause ends by itself (outside the turn's lock)
            WarpCheckpointSystem.Tick(); // FORK: lmp-cs41 (34) -- R11: a checkpoint in a long warp, and its end
            var paused = WarpPauseSystem.On;
            var active = WarpGateSystem.Active;
            var warping = WarpGateSystem.WarpingPlayer;
            var connected = ConnectedNames();
            var now = DateTime.UtcNow;
            var o = new Outcome();
            lock (Turn)
            {
                foreach (var stale in Busy.Where(b => (now - b.Value.At).TotalSeconds > BusyStaleSeconds || !connected.Contains(b.Key)).Select(b => b.Key).ToList())
                    Busy.Remove(stale);
                // FORK: lmp-cs41 (25) -- a hold not renewed (its game stopped saying) ends; while any hold stands, a turn's clock and
                // its idle clock stand still (the turn is paused, not used up)
                foreach (var stale in Holds.Where(h => (now - h.Value.At).TotalSeconds > HoldStaleSeconds || !connected.Contains(h.Key)).Select(h => h.Key).ToList())
                {
                    Holds.Remove(stale);
                    Log("hold", stale, "ended: no word from its game for " + HoldStaleSeconds + " s");
                    o.Announce.Add(stale + "'s flight hold ended (no word from its game).");
                    o.Changed = true;
                }
                if (_lastTick != DateTime.MinValue && (Holds.Count > 0 || paused) && _owner.Length > 0) // FORK: lmp-cs41 (33) -- R12: a pause too
                {
                    var stood = now - _lastTick;
                    if (stood.TotalSeconds > 0 && stood.TotalSeconds < 30) { _start += stood; _lastWarp += stood; }
                }
                _lastTick = now;

                if (!active)
                {
                    // (the settings changed: no gate is told to the games, so no turns either)
                    if (_owner.Length > 0 || Queue.Count > 0)
                    {
                        Log("turn", _owner, "dropped with the queue: the warp gate is off (settings)");
                        _owner = string.Empty;
                        Queue.Clear();
                    }
                    return;
                }

                var from = -1;
                for (var i = Queue.Count - 1; i >= 0; i--)
                {
                    if (connected.Contains(Queue[i].Name)) continue;
                    Log("queue", Queue[i].Name, "left the queue (left the server)");
                    Queue.RemoveAt(i);
                    from = i;
                    o.Changed = true;
                }

                var ended = false;
                if (_owner.Length > 0 && !connected.Contains(_owner))
                {
                    EndTurn("ended: its owner left", o);
                    ended = true;
                }
                else if (_owner.Length > 0)
                {
                    var idle = warping != _owner && !Busy.ContainsKey(_owner) && (now - _lastWarp).TotalSeconds >= IdleSeconds;
                    if (Queue.Count > 0 && (now - _start).TotalSeconds >= TurnSeconds)
                    {
                        EndTurn("ended: its " + TurnSeconds / 60 + " minutes are up", o);
                        ended = true;
                    }
                    else if (Queue.Count > 0 && idle)
                    {
                        EndTurn("ended: " + IdleSeconds / 60 + " minutes without a warp", o);
                        ended = true;
                    }
                    else if (idle)
                    {
                        // nobody waits: the turn lapses quietly (the next warp takes it)
                        Log("turn", _owner, "lapsed: " + IdleSeconds / 60 + " minutes without a warp, nobody queued");
                        LunaLog.Normal("Warp turn: " + _owner + "'s turn lapsed (" + IdleSeconds / 60 + " minutes without a warp, nobody queued)");
                        _owner = string.Empty;
                        o.Changed = true;
                        ended = true;
                    }
                }
                else if (Queue.Count > 0)
                {
                    // (a queue without a turn: its first player gets it)
                    var next = Queue[0].Name;
                    Grant(next, "the first queued", o);
                    o.Announce.Add(next + " has the warp turn (" + Span(TurnSeconds) + ").");
                    o.TellTo(next, YourTurn);
                    TellPlaces(o, 0);
                    ended = true;
                }
                if (from >= 0 && !ended) TellPlaces(o, from);

                if (!o.Changed && _owner.Length > 0 && (now - _toldAt).TotalSeconds >= RetellSeconds) o.Changed = true;
            }
            Deliver(o);
        }

        /// <summary>(under Turn)</summary>
        private static void Grant(string player, string how, Outcome o)
        {
            _owner = player;
            _start = _lastWarp = DateTime.UtcNow;
            Queue.RemoveAll(q => q.Name == player);
            o.Changed = true;
            Log("turn", player, "has the turn (" + how + ")");
        }

        /// <summary>(under Turn) Ends the turn and hands it to the first player queued and still connected.</summary>
        private static void EndTurn(string why, Outcome o)
        {
            var was = _owner;
            _owner = string.Empty;
            o.Changed = true;
            var connected = ConnectedNames();
            for (var i = Queue.Count - 1; i >= 0; i--)
            {
                if (connected.Contains(Queue[i].Name)) continue;
                Log("queue", Queue[i].Name, "left the queue (left the server)");
                Queue.RemoveAt(i);
            }
            var next = Queue.Count > 0 ? Queue[0].Name : null;
            Log("turn", was, why + (next != null ? "; handed to " + next : "; nobody queued"));
            if (next == null)
            {
                o.Announce.Add(was + "'s warp turn " + why + ". Nobody is queued: the next warp takes the turn.");
                return;
            }
            Grant(next, "handed over from " + was, o);
            o.Announce.Add(was + "'s warp turn " + why + ". " + next + " has the warp turn (" + Span(TurnSeconds) + ").");
            o.TellTo(next, YourTurn);
            TellPlaces(o, 0);
        }

        /// <summary>(under Turn) The player's place in the queue (1-based); a new place at its end when not queued yet.</summary>
        private static int Enqueue(string player, Outcome o)
        {
            var place = PlaceOf(player);
            if (place > 0) return place;
            Queue.Add(new Waiting { Name = player, Since = DateTime.UtcNow });
            o.Changed = true;
            Log("queue", player, "queued " + Ordinal(Queue.Count) + " (" + _owner + " has the turn)");
            return Queue.Count;
        }

        /// <summary>(under Turn)</summary>
        private static void Dequeue(string player, string why, Outcome o)
        {
            var i = Queue.FindIndex(q => q.Name == player);
            if (i < 0) return;
            Queue.RemoveAt(i);
            o.Changed = true;
            Log("queue", player, why);
            TellPlaces(o, i);
        }

        /// <summary>(under Turn) Each player queued from this index on is told its new place.</summary>
        private static void TellPlaces(Outcome o, int from)
        {
            for (var i = Math.Max(0, from); i < Queue.Count; i++)
                o.TellTo(Queue[i].Name, "You are queued " + Ordinal(i + 1) + " of " + Queue.Count + " for the warp turn (" +
                                        (_owner.Length == 0 ? "nobody" : _owner) + " has it, " + Span(LeftSeconds()) + " left)");
        }

        // FORK: lmp-cs41 (30) -- test-14: a turn sat at "0 s left" after a hold ended, and the next player was refused once and queued
        // before it passed (a second later). Its time is up, nobody waits, no hold stands: it gives way to the next warp or ask at once
        // (with nobody wanting it, it still lapses only when idle, so its owner may warp on)
        /// <summary>(under Turn) The turn's time is up, nobody is queued and no flight hold stands.</summary>
        private static bool Spent() => _owner.Length > 0 && Queue.Count == 0 && Holds.Count == 0 && LeftSeconds() <= 0;

        /// <summary>(under Turn) 1-based; 0 when not queued.</summary>
        private static int PlaceOf(string player) => Queue.FindIndex(q => q.Name == player) + 1;

        /// <summary>(under Turn) The turn's seconds left, 0 once its time is up (with nobody waiting it runs on).</summary>
        private static double LeftSeconds() => Math.Max(0, TurnSeconds - (DateTime.UtcNow - _start).TotalSeconds);

        private static HashSet<string> ConnectedNames() => new HashSet<string>(ClientRetriever.GetAuthenticatedClients().Select(c => c.PlayerName));

        /// <summary>After the lock: the gate to every game, then the chat lines.</summary>
        private static void Deliver(Outcome o)
        {
            if (o.Changed)
            {
                lock (Turn) _toldAt = DateTime.UtcNow;
                WarpGateSystem.Broadcast();
            }
            foreach (var text in o.Announce) WarpGateSystem.Announce(text);
            foreach (var t in o.Tell)
            {
                var client = ClientRetriever.GetClientByName(t.Key);
                if (client != null) WarpGateSystem.Tell(client, t.Value);
            }
        }

        // ------------------------------------------------------------------ the chat's and the console's texts

        /// <summary>"/warp", "/warp turn", "/warp done" typed in LMP's chat (answered to the asker, not relayed).</summary>
        public static void WarpFromChat(ClientStructure client, string args)
        {
            var first = (args ?? string.Empty).Trim().ToLowerInvariant();
            string reply;
            if (first.Length > 0 && client.IsSpectator) reply = "A spectator follows the newest time and takes no warp turn";
            else if (!WarpGateSystem.Active) reply = NoTurnsHere;
            else if (first.Length == 0) reply = StatusFor(client.PlayerName);
            else if (first == "turn") reply = Request(client);
            else if (first == "done") reply = Done(client.PlayerName);
            // FORK: lmp-cs41 (33) -- R12: pause the warp under way, and let it go on
            else if (first == "go" || first == "pause" || first.StartsWith("pause ")) reply = WarpPauseSystem.FromChat(client, first == "go" ? "go" : "pause", (args ?? string.Empty).Trim().Length > 5 ? (args ?? string.Empty).Trim().Substring(5).Trim() : string.Empty);
            else reply = "Usage: /warp (your turn or place) | /warp turn (ask for the turn) | /warp done (end your turn or leave the queue) | /warp pause [reason] (stop the warp under way for up to 5 minutes) | /warp go (end your pause)";
            if (reply != null) WarpGateSystem.Tell(client, reply);
        }

        /// <summary>"/queue" typed in LMP's chat.</summary>
        public static void QueueFromChat(ClientStructure client, string args) => WarpGateSystem.Tell(client, QueueText());

        /// <summary>"/time" typed in LMP's chat.</summary>
        public static void TimeFromChat(ClientStructure client, string args) => WarpGateSystem.Tell(client, TimeText(client));

        /// <summary>"/warplog [n]" typed in LMP's chat.</summary>
        public static void LogFromChat(ClientStructure client, string args) => WarpGateSystem.Tell(client, LogText(args));

        /// <summary>"/warp" alone: this player's turn or place, or how to get one.</summary>
        public static string StatusFor(string player)
        {
            var shut = WarpGateSystem.ShutFor(player);
            string text;
            lock (Turn)
            {
                var place = PlaceOf(player);
                if (_owner == player) text = "Your warp turn: " + Span(LeftSeconds()) + " left (/warp done ends it)";
                else if (place > 0) text = _owner + " has the warp turn (" + Span(LeftSeconds()) + " left): you are queued " + Ordinal(place) + " of " + Queue.Count + " (/warp done leaves the queue)";
                else if (_owner.Length > 0) text = _owner + " has the warp turn (" + Span(LeftSeconds()) + " left): /warp turn queues you";
                else text = "Nobody has the warp turn: your next warp takes it (/warp turn takes it now)";
            }
            return shut == null ? text : "No warp now: " + shut + ". " + text;
        }

        /// <summary>The turn and the queue in one line (/queue, /time, the console).</summary>
        public static string QueueText()
        {
            if (!WarpGateSystem.Active) return NoTurnsHere;
            var warping = WarpGateSystem.WarpingPlayer;
            var now = DateTime.UtcNow;
            lock (Turn)
            {
                var turn = _owner.Length == 0
                    ? "Warp turn: nobody (the next warp takes it)"
                    : "Warp turn: " + _owner + " (" + Span(LeftSeconds()) + " left, " +
                      (warping == _owner ? "warping" : "last warp " + Span((now - _lastWarp).TotalSeconds) + " ago") +
                      (Busy.TryGetValue(_owner, out var busy) ? ", busy: " + busy.Why : string.Empty) + ")";
                var queue = Queue.Count == 0
                    ? "nobody queued"
                    : "queue: " + string.Join(", ", Queue.Select((q, i) => Ordinal(i + 1) + " " + q.Name + " (waiting " + Span((now - q.Since).TotalSeconds) + ")"));
                return turn + "; " + queue + ".";
            }
        }

        /// <summary>"/time": the newest time, this player's place in time (client null: the console), the gate, the turn and the queue.</summary>
        public static string TimeText(ClientStructure client)
        {
            var lines = new List<string>();
            if (!WarpContext.Subspaces.IsEmpty)
            {
                var latest = WarpContext.LatestSubspace;
                var latestUt = TimeKeeperSystem.LatestUt();
                lines.Add("Newest time: UT " + TimeKeeperSystem.Fmt(latestUt) + " (subspace " + latest.Id + ", by " + latest.Creator + ")");
                if (client != null)
                {
                    if (WarpGateSystem.WarpingPlayer == client.PlayerName) lines.Add("You: warping");
                    else if (WarpContext.Subspaces.TryGetValue(client.Subspace, out var own))
                    {
                        var behind = latest.Time - own.Time;
                        lines.Add("You: subspace " + own.Id + (behind < 1 ? ", at the newest time"
                            : ", " + Span(behind) + " behind it (" + TimeKeeperSystem.Fmt(behind) + " s; your UT " + TimeKeeperSystem.Fmt(latestUt - behind) + ")"));
                    }
                    else lines.Add("You: not in a subspace yet");
                }
            }
            var gate = new List<string>();
            if (HoldSystem.On) gate.Add("the incident hold is on (" + HoldSystem.Reason + ")");
            gate.AddRange(WarpGateSystem.Current().Select(WarpGateSystem.Describe));
            var warping = WarpGateSystem.WarpingPlayer;
            if (!string.IsNullOrEmpty(warping)) gate.Add(warping + " is warping");
            lines.Add("Gate: " + (gate.Count == 0 ? "open" : string.Join("; ", gate)));
            lines.Add(QueueText());
            if (client != null) lines.Add("Your warp: " + (client.IsSpectator ? "none (a spectator follows the newest time)" : WarpGateSystem.WhyNoWarp(client.PlayerName) ?? "open"));
            return string.Join("\n", lines);
        }

        // ------------------------------------------------------------------ the warp log

        /// <summary>
        /// One line in Universe/WarpLog.txt: the UTC time (ISO), the kind (turn, queue, warp, clamp, window, hold, keeper), the
        /// player and what happened, separated by tabs. Cut to the last LogKeepLines lines once it passes LogMaxLines.
        /// </summary>
        public static void Log(string kind, string player, string text)
        {
            var line = string.Join("\t", DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), kind, OneField(player), OneField(text));
            LunaLog.Debug("Warp log: " + line.Replace('\t', ' '));
            lock (LogLock)
            {
                try
                {
                    if (_logLines < 0) _logLines = File.Exists(LogFile) ? File.ReadLines(LogFile).Count() : 0;
                    File.AppendAllText(LogFile, line + Environment.NewLine);
                    if (++_logLines > LogMaxLines)
                    {
                        var all = File.ReadAllLines(LogFile);
                        var keep = all.Skip(Math.Max(0, all.Length - LogKeepLines)).ToArray();
                        File.WriteAllLines(LogFile, keep);
                        _logLines = keep.Length;
                    }
                }
                catch (Exception e) { LunaLog.Error("Could not write " + LogFile + ": " + e.Message); }
            }
        }

        /// <summary>"/warplog [n]": the warp log's last n lines (default 10, at most 50), one per line.</summary>
        public static string LogText(string args)
        {
            var a = (args ?? string.Empty).Trim();
            var n = 10;
            if (a.Length > 0 && (!int.TryParse(a, NumberStyles.Integer, CultureInfo.InvariantCulture, out n) || n < 1))
                return "Usage: /warplog [n] (the last n lines of the warp log, default 10, at most 50)";
            n = Math.Min(n, 50);
            string[] all;
            lock (LogLock)
            {
                try { all = File.Exists(LogFile) ? File.ReadAllLines(LogFile) : new string[0]; }
                catch (Exception e) { return "Could not read the warp log: " + e.Message; }
            }
            if (all.Length == 0) return "The warp log is empty.";
            var shown = all.Skip(Math.Max(0, all.Length - n)).Select(Readable).ToArray();
            return "Warp log, the last " + shown.Length + " of " + all.Length + " lines (UTC):\n" + string.Join("\n", shown);
        }

        private static string Readable(string line)
        {
            var f = line.Split('\t');
            return f.Length < 4 ? line : f[0].Replace('T', ' ').TrimEnd('Z') + " " + f[1] + " " + f[2] + ": " + f[3];
        }

        private static string OneField(string s) => string.IsNullOrEmpty(s) ? "-" : s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');

        // ------------------------------------------------------------------ words

        public static string Ordinal(int n) => n + (n % 100 >= 11 && n % 100 <= 13 ? "th" : n % 10 == 1 ? "st" : n % 10 == 2 ? "nd" : n % 10 == 3 ? "rd" : "th");

        /// <summary>Seconds as people read them: "45 s", "4 min", "2.5 h", "3 days".</summary>
        public static string Span(double s)
        {
            if (s < 120) return Math.Max(0, s).ToString("0", CultureInfo.InvariantCulture) + " s";
            if (s < 7200) return (s / 60).ToString("0", CultureInfo.InvariantCulture) + " min";
            if (s < 172800) return (s / 3600).ToString("0.#", CultureInfo.InvariantCulture) + " h";
            return (s / 86400).ToString("0.#", CultureInfo.InvariantCulture) + " days";
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue (a new file).
//   Change set lmp-cs41
//   (6) One player warps at a time, in turns of 5 minutes of real time. The first warp
//   with the gate open takes the turn (no extra step for a human); /warp turn asks ahead.
//   Anyone warping or asking during another's turn is queued, first come first served,
//   told its place and told again when it moves. A turn ends at /warp done, when its
//   owner leaves, after 3 minutes without a warp (never while its owner warps or its game
//   reports busy: a program or flight plan runs), or at 5 minutes while someone waits;
//   with nobody waiting it is never cut at 5 minutes and lapses quietly once idle. The
//   first player queued then gets it. A 1 s clock (TickAsync) drops players who left,
//   ends turns and tells every game the gate (at each change and every 10 s while a turn
//   runs). The warp log (Universe/WarpLog.txt, tab-separated: UTC time, kind, player,
//   text; at most 5,000 lines, cut to the last 4,000): turns, the queue, each new newest
//   time, the guard's clamps, windows, the incident hold and the time keeper. The chat's
//   and the console's /warp, /queue, /time and /warplog texts are here. Turns and the
//   queue are not kept across a restart (every game joins again).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 3): flight holds.
//   Change set lmp-cs41
//   (25) SetHold (from a game's State message): a flight hold on, renewed, changed or
//   off, logged ("hold") and announced; HeldFor(player): another player's hold (never
//   the player's own: review H1), HeldFor(null) any; HoldSnapshot for the gate message.
//   A hold not renewed for 150 s, or whose player left, ends. While any hold stands the
//   turn's clock and its idle clock stand still (TurnPaused).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (30): a spent turn (time up, nobody queued, no hold) gives way
//   at once to the next player who warps or asks (test-14: it sat at 0 s until a queue).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (36): R4-234, a flight warps inside its own hold past another
//   player's turn. WhyNoWarpFor: no turn refusal for a player that holds; WarpStarted:
//   such a warp neither takes the turn nor queues (the owner keeps it, its clock still).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
