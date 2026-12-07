using LmpCommon;
using LmpCommon.Locks;
using LmpCommon.Time;
using Server.Client;
using Server.Context;
using Server.Settings.Structures;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace Server.System
{
    // FORK: lmp-cs24 -- the server's record of the universe as JSON, for a game's query and the "universe" command
    // (a new file). Reads only; the record is the stores the server already keeps (craft, kerbal files, subspaces,
    // locks, players)
    public static class UniverseQuerySystem
    {
        public static readonly string[] AllSections = { "subspaces", "players", "vessels", "kerbals", "locks" };

        private static readonly string[] MainResources = { "LiquidFuel", "Oxidizer", "MonoPropellant", "ElectricCharge", "XenonGas", "SolidFuel", "Ore" };

        /// <summary>
        /// The record as JSON. sections: comma separated names from AllSections; empty or null: all
        /// </summary>
        public static string Build(string sections)
        {
            var wanted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in (sections ?? string.Empty).Split(new[] { ',', ' ' }, StringSplitOptions.RemoveEmptyEntries)) wanted.Add(s.Trim());
            if (wanted.Count == 0) foreach (var s in AllSections) wanted.Add(s);

            var serverClock = TimeUtil.TicksToSeconds(LunaNetworkTime.UtcNow.Ticks - TimeContext.StartTime.Ticks);
            using (var stream = new MemoryStream())
            {
                using (var w = new Utf8JsonWriter(stream))
                {
                    w.WriteStartObject();
                    w.WriteString("server", GeneralSettings.SettingsStore.ServerName);
                    w.WriteString("build", ForkInfo.Text);
                    w.WriteString("utc", DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                    w.WriteNumber("latest_ut", Math.Round(serverClock + (WarpContext.Subspaces.Values.Select(s => s.Time).DefaultIfEmpty(0).Max()), 1));

                    // FORK: lmp-cs25 (1) the incident hold, in every reply (the AI Bridge refuses changing commands while it is on)
                    w.WriteStartObject("hold");
                    w.WriteBoolean("on", HoldSystem.On);
                    if (HoldSystem.On)
                    {
                        w.WriteString("reason", HoldSystem.Reason);
                        w.WriteString("since", HoldSystem.Since);
                    }
                    w.WriteEndObject();

                    // FORK: lmp-cs26 (1) the time keeper's warp request, in every reply (the keeper's AI Bridge warps to it)
                    w.WriteStartObject("warp_request");
                    w.WriteString("keeper", TimeKeeperSystem.Keeper);
                    w.WriteBoolean("on", TimeKeeperSystem.Pending);
                    if (TimeKeeperSystem.Pending)
                    {
                        w.WriteNumber("to_ut", TimeKeeperSystem.ToUt);
                        w.WriteString("reason", TimeKeeperSystem.Reason ?? string.Empty);
                        w.WriteString("since", TimeKeeperSystem.Since);
                    }
                    w.WriteEndObject();

                    // FORK: lmp-cs27 (13) the warp gate, in every reply: who is warping, the no-warp windows, why no warp may start
                    w.WriteStartObject("warp_gate");
                    var noWarp = WarpGateSystem.WhyNoWarp();
                    w.WriteBoolean("open", noWarp == null && string.IsNullOrEmpty(WarpGateSystem.WarpingPlayer));
                    if (noWarp != null) w.WriteString("closed_because", noWarp);
                    w.WriteString("warping", WarpGateSystem.WarpingPlayer);
                    w.WriteStartArray("windows");
                    foreach (var win in WarpGateSystem.Current())
                    {
                        w.WriteStartObject();
                        w.WriteString("owner", win.Owner);
                        w.WriteString("reason", win.Reason ?? string.Empty);
                        w.WriteString("since", win.Since.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC");
                        if (win.Open) w.WriteString("until", "open");
                        else w.WriteString("until", win.Until.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + " UTC");
                        w.WriteEndObject();
                    }
                    w.WriteEndArray();
                    w.WriteEndObject();

                    if (wanted.Contains("subspaces")) Subspaces(w, serverClock);
                    if (wanted.Contains("players")) Players(w);
                    if (wanted.Contains("vessels")) Vessels(w);
                    if (wanted.Contains("kerbals")) Kerbals(w);
                    if (wanted.Contains("locks")) Locks(w);
                    w.WriteEndObject();
                }
                return Encoding.UTF8.GetString(stream.ToArray());
            }
        }

        private static void Subspaces(Utf8JsonWriter w, double serverClock)
        {
            var clients = ClientRetriever.GetAuthenticatedClients();
            w.WriteStartArray("subspaces");
            foreach (var s in WarpContext.Subspaces.ToArray().OrderBy(s => s.Key))
            {
                w.WriteStartObject();
                w.WriteNumber("id", s.Key);
                w.WriteNumber("ut", Math.Round(serverClock + s.Value.Time, 1));
                w.WriteStartArray("players");
                foreach (var c in clients.Where(c => c.Subspace == s.Key)) w.WriteStringValue(c.PlayerName);
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }

        private static void Players(Utf8JsonWriter w)
        {
            w.WriteStartArray("players");
            foreach (var c in ClientRetriever.GetAuthenticatedClients().OrderBy(c => c.PlayerName))
            {
                w.WriteStartObject();
                w.WriteString("name", c.PlayerName);
                w.WriteNumber("subspace", c.Subspace);
                w.WriteString("status", c.PlayerStatus?.StatusText ?? string.Empty);
                w.WriteString("vessel", c.PlayerStatus?.VesselText ?? string.Empty);
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }

        private static void Vessels(Utf8JsonWriter w)
        {
            w.WriteStartArray("vessels");
            foreach (var keyVal in VesselStoreSystem.CurrentVessels.ToArray().OrderBy(k => k.Value.Fields.GetSingle("name")?.Value))
            {
                try
                {
                    var v = keyVal.Value;
                    string F(string key) => v.Fields.GetSingle(key)?.Value;
                    w.WriteStartObject();
                    w.WriteString("guid", keyVal.Key.ToString());
                    w.WriteString("name", F("name"));
                    w.WriteString("type", F("type"));
                    w.WriteString("situation", F("sit"));
                    w.WriteString("body", BodyName(v));
                    var control = LockSystem.LockQuery.GetControlLockOwner(keyVal.Key);
                    if (!string.IsNullOrEmpty(control)) w.WriteString("control", control);
                    var update = LockSystem.LockQuery.GetUpdateLockOwner(keyVal.Key);
                    if (!string.IsNullOrEmpty(update)) w.WriteString("update", update);

                    var parts = v.Parts.GetAllValues().ToList();
                    w.WriteNumber("parts", parts.Count);
                    w.WriteStartArray("crew");
                    foreach (var p in parts)
                        foreach (var f in p.Fields.GetAll())
                            if (f.Key == "crew") w.WriteStringValue(f.Value);
                    w.WriteEndArray();

                    var landed = F("landed") == "True" || F("splashed") == "True";
                    if (landed)
                    {
                        Num(w, "lat", F("lat"));
                        Num(w, "lon", F("lon"));
                        Num(w, "alt", F("alt"));
                    }
                    w.WriteStartObject("orbit");
                    foreach (var key in new[] { "SMA", "ECC", "INC", "LAN", "LPE", "MNA", "EPH", "REF" })
                    {
                        var value = v.Orbit.GetSingle(key)?.Value;
                        if (value != null) Num(w, key.ToLowerInvariant(), value);
                    }
                    w.WriteEndObject();

                    var totals = new SortedDictionary<string, double[]>(StringComparer.Ordinal);
                    foreach (var p in parts)
                        foreach (var r in p.Resources.GetAllValues())
                        {
                            var name = r.GetValue("name")?.Value;
                            if (name == null || !MainResources.Contains(name)) continue;
                            double.TryParse(r.GetValue("amount")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var amount);
                            double.TryParse(r.GetValue("maxAmount")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var max);
                            if (max <= 0) continue;
                            if (!totals.TryGetValue(name, out var t)) totals[name] = t = new double[3];
                            t[0] += amount; t[1] += max;
                            if (r.GetValue("flowState")?.Value == "False") t[2] += 1;
                        }
                    w.WriteStartObject("resources");
                    foreach (var t in totals)
                        w.WriteString(t.Key, Math.Round(t.Value[0], 1).ToString(CultureInfo.InvariantCulture) + "/" + Math.Round(t.Value[1], 0).ToString(CultureInfo.InvariantCulture)
                                             + (t.Value[2] > 0 ? " (" + t.Value[2] + " locked)" : string.Empty));
                    w.WriteEndObject();
                    // FORK: lmp-cs24 (2) last_ut is the stored lastUT (-1, never flown: left out); launched is lct
                    var lastUt = F("lastUT");
                    if (!string.IsNullOrEmpty(lastUt) && lastUt != "-1") Num(w, "last_ut", lastUt);
                    Num(w, "launched", F("lct"));
                    w.WriteEndObject();
                }
                catch (Exception)
                {
                    // one bad record must not spoil the reply
                }
            }
            w.WriteEndArray();
        }

        // KSP's stock bodies by their flightGlobalsIndex (the orbit's REF), for craft whose stored orbit names no body
        private static readonly string[] StockBodies = { "Sun", "Kerbin", "Mun", "Minmus", "Moho", "Eve", "Duna", "Ike", "Jool", "Laythe", "Vall", "Bop", "Tylo", "Gilly", "Pol", "Dres", "Eeloo" };

        // FORK: lmp-cs24 (3) a stored number as a JSON number; anything else stays a string
        private static void Num(Utf8JsonWriter w, string name, string value)
        {
            if (string.IsNullOrEmpty(value)) return;
            if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && !double.IsNaN(d) && !double.IsInfinity(d))
                w.WriteNumber(name, d);
            else
                w.WriteString(name, value);
        }

        private static string BodyName(Vessel.Classes.Vessel v)
        {
            var name = v.GetOrbitingBodyName();
            if (name != "Unknown") return name;
            if (int.TryParse(v.Orbit.GetSingle("REF")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) && index >= 0 && index < StockBodies.Length)
                return StockBodies[index];
            return name;
        }

        private static void Kerbals(Utf8JsonWriter w)
        {
            w.WriteStartArray("kerbals");
            if (Directory.Exists(KerbalSystem.KerbalsPath))
                foreach (var file in Directory.GetFiles(KerbalSystem.KerbalsPath, "*.txt").OrderBy(f => f))
                {
                    string name = null, state = null, type = null, trait = null;
                    foreach (var raw in File.ReadAllLines(file))
                    {
                        var line = raw.Trim();
                        if (line.StartsWith("name = ")) name = name ?? line.Substring(7);
                        else if (line.StartsWith("state = ")) state = state ?? line.Substring(8);
                        else if (line.StartsWith("type = ")) type = type ?? line.Substring(7);
                        else if (line.StartsWith("trait = ")) trait = trait ?? line.Substring(8);
                    }
                    w.WriteStartObject();
                    w.WriteString("name", name ?? Path.GetFileNameWithoutExtension(file));
                    w.WriteString("state", state ?? string.Empty);
                    w.WriteString("type", type ?? string.Empty);
                    w.WriteString("trait", trait ?? string.Empty);
                    w.WriteEndObject();
                }
            w.WriteEndArray();
        }

        private static void Locks(Utf8JsonWriter w)
        {
            w.WriteStartArray("locks");
            foreach (var l in LockSystem.LockQuery.GetAllLocks().OrderBy(l => l.Type).ThenBy(l => l.PlayerName))
            {
                w.WriteStartObject();
                w.WriteString("type", l.Type.ToString());
                w.WriteString("player", l.PlayerName);
                if (l.VesselId != Guid.Empty) w.WriteString("vessel", l.VesselId.ToString());
                if (!string.IsNullOrEmpty(l.KerbalName)) w.WriteString("kerbal", l.KerbalName);
                w.WriteEndObject();
            }
            w.WriteEndArray();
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
// 2026-12-06 - lmp-cs24: the server's universe as a query point (a new file).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs24-universe-query.md
//   A game asks the server for its record of the universe (craft, kerbals, times, locks,
//   players) over the LMP connection (Chris: "the master is always available ... the
//   final place of information"; the owner's choice: the server's record).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs24: the server's universe as a query point.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs24-universe-query.md
//   (2) last_ut read the launch time (lct); it now reads the stored lastUT, and lct is
//       given as "launched" (found by MLP Master KSP Co-op and Player1 in the first test).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs24: the server's universe as a query point.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs24-universe-query.md
//   (3) Orbit elements, lat/lon/alt, last_ut and launched are JSON numbers (were strings, like
//       the game's own list; a developer); a value that does not parse stays a string.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs24: the server's universe as a query point.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs25-incident-hold.md
//   (1) "hold" {on, reason, since} in every reply, sections or not.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs26: the time keeper's warp request.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs26-time-keeper.md
//   (1) "warp_request" {keeper, on, to_ut, reason, since} in every reply, sections or not.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: the warp gate.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs27-warp-gate.md
//   (13) "warp_gate" {open, closed_because, warping, windows[{owner, reason, since, until}]}
//   in every reply, for the AI Bridge (ksp_multiplayer status and the keeper's warp).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
