using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Server.System
{
    // FORK: R4-43 (r4) -- crew respawn decided by the server (a new file). With GameplaySettings CrewRespawnSeconds set,
    //   the server keeps each lost kerbal's state and return time (the kerbal file's "state" and "ToD") by its own rule,
    //   refuses a game that brings a lost kerbal back before that time (or at all, under -1), and returns the kerbal
    //   itself when the universe's time passes it. Empty: nothing here is active (upstream behaviour).
    //   The clock is the universe's latest time (the furthest-ahead subspace, TimeKeeperSystem.LatestUt): no game's
    //   clock is ahead of it (except during its own warp), so a game that returns a kerbal on its own clock is never
    //   refused as early, and the time runs on with no game online.
    public static class CrewRespawnSystem
    {
        private static readonly object Gate = new object();

        /// <summary>Seconds a game's own return of a kerbal may come before the server's clock reaches its time.</summary>
        private const double ClockGraceSeconds = 5;

        /// <summary>
        /// The server's rule: null when CrewRespawnSeconds is empty (or not a number of seconds of -1 or more), so the
        /// difficulty decides; -1 no respawn; 0 or more the seconds of game time a lost kerbal stays missing.
        /// </summary>
        public static int? Seconds()
        {
            var raw = GameplaySettings.SettingsStore?.CrewRespawnSeconds?.Trim();
            if (string.IsNullOrEmpty(raw)) return null;
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) && s >= -1 ? s : (int?)null;
        }

        /// <summary>The rule in words: "off (-1)", "600 s" or "difficulty preset".</summary>
        public static string RuleText()
        {
            var s = Seconds();
            return s == null ? "difficulty preset" : s == -1 ? "off (-1)" : $"{s} s";
        }

        /// <summary>The rule in the log, at the server's start.</summary>
        public static void LogRule()
        {
            var raw = GameplaySettings.SettingsStore?.CrewRespawnSeconds?.Trim();
            if (!string.IsNullOrEmpty(raw) && Seconds() == null)
                LunaLog.Warning($"Crew respawn: GameplaySettings CrewRespawnSeconds \"{raw}\" is not a number of seconds (-1 or more); the difficulty preset is used");
            LunaLog.Normal($"Crew respawn: {RuleText()}");
        }

        /// <summary>
        /// A kerbal record from a game, under the server's rule. True when it was handled here (stored with the server's
        /// state and return time and sent to every game, or refused and the stored kerbal sent back to the sender);
        /// false when the record goes on as upstream stores and relays it.
        /// </summary>
        public static bool HandleKerbal(ClientStructure client, KerbalProtoMsgData data)
        {
            var s = Seconds();
            if (s == null) return false;

            var name = data.Kerbal.KerbalName;
            var text = Encoding.UTF8.GetString(data.Kerbal.KerbalData, 0, Math.Min(data.Kerbal.NumBytes, data.Kerbal.KerbalData.Length));
            if (!IsCrew(text)) return false;

            var incoming = TopValue(text, "state");
            lock (Gate)
            {
                var path = Path.Combine(KerbalSystem.KerbalsPath, $"{name}.txt");
                var storedText = FileHandler.FileExists(path) ? Encoding.UTF8.GetString(FileHandler.ReadFile(path)) : null;
                var stored = storedText != null ? TopValue(storedText, "state") : null;
                var storedTod = storedText != null ? ReadUt(TopValue(storedText, "ToD")) : 0;
                var now = TimeKeeperSystem.LatestUt();

                if (incoming == "Missing" || incoming == "Dead")
                {
                    var corrected = LossRecord(text, stored, storedTod, now, s.Value, out var newLoss);
                    if (corrected == text) return false;

                    var bytes = Encoding.UTF8.GetBytes(corrected);
                    FileHandler.WriteToFile(path, bytes, bytes.Length);
                    SendToAll(name, bytes);
                    if (newLoss)
                        LunaLog.Normal(s.Value == -1
                            ? $"Kerbal {name} lost ({incoming} from {client.PlayerName}): dead, no respawn on this server; sent to every game (R4-43)"
                            : $"Kerbal {name} lost ({incoming} from {client.PlayerName}): missing until UT {Fmt(ReadUt(TopValue(corrected, "ToD")))} ({s.Value} s); sent to every game (R4-43)");
                    else
                        LunaLog.Debug($"Kerbal {name} {incoming} from {client.PlayerName}: the server's record kept ({TopValue(corrected, "state")}, UT {Fmt(ReadUt(TopValue(corrected, "ToD")))}); sent to every game (R4-43)");
                    return true;
                }

                if (incoming != "Available" && incoming != "Assigned") return false;

                // A game's clock can run a moment ahead of the server's (time sync): within ClockGraceSeconds of the return
                // time its own respawn is accepted, not refused and put right 10 s later by ReturnDue
                string why;
                if (stored == "Missing" && s.Value != -1 && storedTod > now + ClockGraceSeconds)
                    why = $"missing until UT {Fmt(storedTod)} ({Math.Ceiling(storedTod - now):0} s from now)";
                else if ((stored == "Missing" || stored == "Dead") && s.Value == -1)
                    why = "dead (no respawn on this server)";
                else
                    return false;

                // A kerbal aboard a craft the server stores is not lost: the stored craft is the server's own record
                // (as lmp-cs21 trusts it for a false Missing)
                if (incoming == "Assigned" && KerbalSystem.IsAboardStoredVessel(name, out var vesselName))
                {
                    LunaLog.Normal($"Kerbal {name} as Assigned from {client.PlayerName} accepted although {why}: aboard {vesselName} (R4-43)");
                    return false;
                }

                LunaLog.Normal($"Refused kerbal {name} as {incoming} from {client.PlayerName}: {why}; sent the stored kerbal back (R4-43)");
                KerbalSystem.SendStoredKerbal(client, name);
                return true;
            }
        }

        /// <summary>
        /// A Missing accepted later (lmp-cs21 c2's second look), under the server's rule: the record to store and send.
        /// </summary>
        public static byte[] AcceptedLoss(string name, byte[] data)
        {
            var s = Seconds();
            if (s == null) return data;

            var text = Encoding.UTF8.GetString(data);
            if (!IsCrew(text)) return data;
            lock (Gate)
            {
                var path = Path.Combine(KerbalSystem.KerbalsPath, $"{name}.txt");
                var storedText = FileHandler.FileExists(path) ? Encoding.UTF8.GetString(FileHandler.ReadFile(path)) : null;
                var corrected = LossRecord(text, storedText != null ? TopValue(storedText, "state") : null,
                    storedText != null ? ReadUt(TopValue(storedText, "ToD")) : 0, TimeKeeperSystem.LatestUt(), s.Value, out _);
                if (corrected == text) return data;
                LunaLog.Normal($"Kerbal {name} lost: {TopValue(corrected, "state")}" + (s.Value == -1 ? ", no respawn on this server" : $" until UT {Fmt(ReadUt(TopValue(corrected, "ToD")))}") + " (R4-43)");
                return Encoding.UTF8.GetBytes(corrected);
            }
        }

        /// <summary>
        /// The server's own return: every 10 s, a Missing kerbal whose return time the universe's time has passed is
        /// stored and sent to every game as Available (under -1: as Dead), with no game needed.
        /// </summary>
        public static async Task ReturnAsync(CancellationToken token)
        {
            while (ServerContext.ServerRunning)
            {
                try { ReturnDue(); }
                catch (Exception e) { LunaLog.Error($"Crew respawn check failed: {e.Message}"); }
                try { await Task.Delay(10000, token); }
                catch (TaskCanceledException) { break; }
            }
        }

        private static void ReturnDue()
        {
            var s = Seconds();
            if (s == null || !FileHandler.FolderExists(KerbalSystem.KerbalsPath)) return;

            foreach (var path in FileHandler.GetFilesInPath(KerbalSystem.KerbalsPath))
            {
                lock (Gate)
                {
                    var text = Encoding.UTF8.GetString(FileHandler.ReadFile(path));
                    if (TopValue(text, "state") != "Missing" || !IsCrew(text)) continue;

                    var name = Path.GetFileNameWithoutExtension(path);
                    var tod = ReadUt(TopValue(text, "ToD"));
                    var now = TimeKeeperSystem.LatestUt();
                    string corrected;
                    if (s.Value == -1)
                    {
                        if (KerbalSystem.IsAboardStoredVessel(name, out _)) continue; // a stale Missing for a kerbal still flying
                        corrected = SetTopValue(SetTopValue(text, "state", "Dead"), "ToD", "0");
                        LunaLog.Normal($"Kerbal {name} was missing on a server with no respawn: dead; sent to every game (R4-43)");
                    }
                    else if (tod <= now)
                    {
                        corrected = SetTopValue(text, "state", "Available");
                        LunaLog.Normal($"Kerbal {name} is back: missing until UT {Fmt(tod)}, now UT {Fmt(now)}; sent to every game as Available (R4-43)");
                    }
                    else continue;

                    var bytes = Encoding.UTF8.GetBytes(corrected);
                    FileHandler.WriteToFile(path, bytes, bytes.Length);
                    SendToAll(name, bytes);
                }
            }
        }

        /// <summary>
        /// A lost kerbal's record by the server's rule: under -1 Dead with no return time; otherwise Missing, back at
        /// the loss's time plus the rule's seconds (a kerbal the server already holds Missing keeps its return time).
        /// </summary>
        private static string LossRecord(string text, string stored, double storedTod, double now, int seconds, out bool newLoss)
        {
            newLoss = stored != "Missing" && stored != "Dead";
            string state;
            double tod;
            if (seconds == -1)
            {
                state = "Dead";
                tod = 0;
            }
            else if (stored == "Missing" && storedTod > 0)
            {
                state = "Missing";
                tod = storedTod;
            }
            else
            {
                newLoss = true;
                state = "Missing";
                tod = now + seconds;
            }

            // The same record (the return time compared as a number: a game writes it back in its own format) is left as sent
            if (TopValue(text, "state") == state && Math.Abs(ReadUt(TopValue(text, "ToD")) - tod) < 0.01) return text;
            return SetTopValue(SetTopValue(text, "state", state), "ToD", tod == 0 ? "0" : tod.ToString("R", CultureInfo.InvariantCulture));
        }

        private static void SendToAll(string name, byte[] bytes)
        {
            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<KerbalProtoMsgData>();
            msgData.Kerbal.KerbalName = name;
            msgData.Kerbal.KerbalData = bytes;
            msgData.Kerbal.NumBytes = bytes.Length;
            MessageQueuer.SendToAllClients<KerbalSrvMsg>(msgData);
        }

        /// <summary>Only crew members are lost and come back (a tourist's loss removes it; applicants are never lost).</summary>
        private static bool IsCrew(string text)
        {
            var type = TopValue(text, "type");
            return type == null || type == "Crew";
        }

        private static double ReadUt(string value)
        {
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ut) ? ut : 0;
        }

        private static string Fmt(double ut) => ut.ToString("F0", CultureInfo.InvariantCulture);

        /// <summary>A top-level value ("key = value", outside any { } node) of a kerbal record, or null.</summary>
        private static string TopValue(string text, string key)
        {
            var depth = 0;
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (depth == 0 && IsKey(line, key)) return line.Substring(key.Length).TrimStart().Substring(1).Trim();
                depth += Braces(line);
            }
            return null;
        }

        /// <summary>The record with a top-level value set (the line replaced, or added first when there is none).</summary>
        private static string SetTopValue(string text, string key, string value)
        {
            var lines = text.Split('\n');
            var depth = 0;
            for (var i = 0; i < lines.Length; i++)
            {
                var line = lines[i].Trim();
                if (depth == 0 && IsKey(line, key))
                {
                    lines[i] = $"{key} = {value}" + (lines[i].EndsWith("\r") ? "\r" : string.Empty);
                    return string.Join("\n", lines);
                }
                depth += Braces(line);
            }
            return $"{key} = {value}" + (text.Contains("\r\n") ? "\r\n" : "\n") + text;
        }

        private static bool IsKey(string line, string key)
        {
            return line.StartsWith(key, StringComparison.Ordinal) && line.Substring(key.Length).TrimStart().StartsWith("=", StringComparison.Ordinal);
        }

        private static int Braces(string line)
        {
            var n = 0;
            foreach (var c in line)
            {
                if (c == '{') n++;
                else if (c == '}') n--;
            }
            return n;
        }
    }
}
