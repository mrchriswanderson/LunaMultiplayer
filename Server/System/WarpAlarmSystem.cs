using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Server.System
{
    // FORK: lmp-cs41 (28) -- phase 2: shared alarms (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// Shared alarms: a game time (UT) that every warp stops before, LeadSeconds ahead of it, whoever warps (the alarm's owner
    /// too: R8), the time keeper's skip included. A player or a program sets one for an event (a burn, a landing, a reading), so
    /// another game's warp, and the forced sync that follows it, cannot carry its game past the event. Any player may add one;
    /// its owner or the console removes it; one passed by more than DropAfterSeconds of game time (the newest time) is dropped.
    /// Kept in Universe/Alarms.txt (id, UT, owner, set at UTC, name), told to every game in the gate message, and written to the
    /// warp log. The server's subspace guard holds a warp's new time to LeadSeconds before the first alarm it would pass.
    /// </summary>
    public static class WarpAlarmSystem
    {
        public const double LeadSeconds = 60;
        private const double DropAfterSeconds = 600;
        private const int MaxAlarms = 100;

        public class Alarm
        {
            public int Id;
            public double Ut;
            public string Owner = string.Empty;
            public string Name = string.Empty;
            public DateTime Set;
        }

        private static readonly object Lock = new object();
        private static List<Alarm> _alarms;
        private static int _nextId = 1;
        private static string FilePath => Path.Combine(ServerContext.UniverseDirectory, "Alarms.txt");

        /// <summary>The alarms not yet dropped, earliest first.</summary>
        public static Alarm[] Current()
        {
            Load();
            Prune();
            lock (Lock) return _alarms.OrderBy(a => a.Ut).ToArray();
        }

        /// <summary>The first alarm after this UT (by more than a second), or null.</summary>
        public static Alarm NextAfter(double ut) => Current().FirstOrDefault(a => a.Ut > ut + 1);

        /// <summary>The UT a warp from fromUt toward toUt must end at for the alarms (LeadSeconds before the first one it would
        /// pass), and that alarm; toUt and null when none is in the way.</summary>
        public static double CutAt(double fromUt, double toUt, out Alarm by)
        {
            by = Current().FirstOrDefault(a => a.Ut - LeadSeconds > fromUt && a.Ut - LeadSeconds < toUt);
            return by == null ? toUt : by.Ut - LeadSeconds;
        }

        public static string Describe(Alarm a) => "alarm " + a.Id + " '" + a.Name + "' by " + a.Owner + " at UT " + TimeKeeperSystem.Fmt(a.Ut);

        /// <summary>Adds an alarm; the line for the asker.</summary>
        public static string Add(string owner, double ut, string name)
        {
            name = (name ?? string.Empty).Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ').Trim();
            if (name.Length == 0) name = "alarm";
            if (name.Length > 80) name = name.Substring(0, 80);
            var latest = TimeKeeperSystem.LatestUt();
            if (double.IsNaN(ut) || double.IsInfinity(ut)) return "Give the alarm's time: a UT, or +seconds from the newest time.";
            if (ut <= latest + LeadSeconds) return "UT " + TimeKeeperSystem.Fmt(ut) + " is not ahead of the newest time (UT " + TimeKeeperSystem.Fmt(latest) + ") by more than " + LeadSeconds + " s: no warp could stop before it.";
            Alarm added;
            Load();
            lock (Lock)
            {
                if (_alarms.Count >= MaxAlarms) return "There are " + MaxAlarms + " alarms already: remove some first (/alarm off <id>).";
                var same = _alarms.FirstOrDefault(a => a.Owner == owner && string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
                if (same != null) { same.Ut = ut; same.Set = DateTime.UtcNow; added = same; }
                else { added = new Alarm { Id = _nextId++, Ut = ut, Owner = owner, Name = name, Set = DateTime.UtcNow }; _alarms.Add(added); }
                Save();
            }
            WarpTurnSystem.Log("alarm", owner, "set: " + Describe(added) + " (+" + TimeKeeperSystem.Fmt(ut - latest) + " s from the newest time)");
            WarpGateSystem.Broadcast();
            return "Set " + Describe(added) + ": every warp stops " + LeadSeconds + " s before it.";
        }

        /// <summary>Removes the alarm named (id, or name; "all" for all of the asker's), by its owner or the console.</summary>
        public static string Remove(string asker, string which, bool console)
        {
            which = (which ?? string.Empty).Trim();
            if (which.Length == 0) return "Give the alarm's id or name (/alarms lists them).";
            Load();
            var removed = new List<Alarm>();
            string refused = null;
            lock (Lock)
            {
                var all = which.Equals("all", StringComparison.OrdinalIgnoreCase);
                foreach (var a in _alarms.ToList())
                {
                    var match = all ? a.Owner == asker || console : a.Id.ToString(CultureInfo.InvariantCulture) == which || string.Equals(a.Name, which, StringComparison.OrdinalIgnoreCase);
                    if (!match) continue;
                    if (!console && a.Owner != asker) { refused = Describe(a) + " is " + a.Owner + "'s: only its owner or the server console removes it"; continue; }
                    _alarms.Remove(a);
                    removed.Add(a);
                }
                if (removed.Count > 0) Save();
            }
            foreach (var a in removed) WarpTurnSystem.Log("alarm", asker, "removed: " + Describe(a));
            if (removed.Count > 0) WarpGateSystem.Broadcast();
            if (removed.Count == 0) return refused ?? "No alarm '" + which + "' (/alarms lists them).";
            return "Removed " + string.Join(", ", removed.Select(Describe)) + (refused != null ? "; " + refused : string.Empty) + ".";
        }

        public static string ListText()
        {
            var list = Current();
            var latest = TimeKeeperSystem.LatestUt();
            if (list.Length == 0) return "No alarms. /alarm <UT or +seconds> <name> sets one: every warp stops " + LeadSeconds + " s before it.";
            return list.Length + " alarm" + (list.Length == 1 ? "" : "s") + " (newest time UT " + TimeKeeperSystem.Fmt(latest) + "): " +
                   string.Join("; ", list.Select(a => Describe(a) + " (" + (a.Ut >= latest ? "in " + TimeKeeperSystem.Fmt(a.Ut - latest) + " s" : "passed") + ")"));
        }

        /// <summary>"/alarm ..." from LMP's chat or the console: "&lt;UT or +seconds&gt; &lt;name&gt;", "off &lt;id|name|all&gt;", nothing: the list.</summary>
        public static string Command(string asker, string args, bool console)
        {
            var words = (args ?? string.Empty).Trim();
            if (words.Length == 0 || words.Equals("list", StringComparison.OrdinalIgnoreCase)) return ListText();
            var cut = words.IndexOf(' ');
            var first = cut < 0 ? words : words.Substring(0, cut);
            var rest = cut < 0 ? string.Empty : words.Substring(cut + 1).Trim();
            if (first.Equals("off", StringComparison.OrdinalIgnoreCase) || first.Equals("remove", StringComparison.OrdinalIgnoreCase)) return Remove(asker, rest, console);
            var relative = first.StartsWith("+");
            if (!double.TryParse(relative ? first.Substring(1) : first, NumberStyles.Float, CultureInfo.InvariantCulture, out var t))
                return "/alarm <UT or +seconds> <name> sets an alarm; /alarm off <id|name|all> removes one; /alarms lists them.";
            return Add(asker, relative ? TimeKeeperSystem.LatestUt() + t : t, rest);
        }

        public static void FromChat(ClientStructure client, string args)
        {
            if (client.IsSpectator && (args ?? string.Empty).Trim().Length > 0)
            {
                WarpGateSystem.Tell(client, "A spectator sets and removes no alarms; /alarms lists them.");
                return;
            }
            WarpGateSystem.Tell(client, Command(client.PlayerName, args, false));
        }

        public static void ListFromChat(ClientStructure client, string args) => WarpGateSystem.Tell(client, ListText());

        private static void Prune()
        {
            var latest = TimeKeeperSystem.LatestUt();
            List<Alarm> gone;
            lock (Lock)
            {
                gone = _alarms.Where(a => a.Ut < latest - DropAfterSeconds).ToList();
                if (gone.Count == 0) return;
                foreach (var a in gone) _alarms.Remove(a);
                Save();
            }
            foreach (var a in gone) WarpTurnSystem.Log("alarm", a.Owner, "dropped: " + Describe(a) + " passed");
        }

        private static void Load()
        {
            lock (Lock)
            {
                if (_alarms != null) return;
                _alarms = new List<Alarm>();
                try
                {
                    if (!File.Exists(FilePath)) return;
                    foreach (var line in File.ReadAllLines(FilePath))
                    {
                        var f = line.Split('\t');
                        if (f.Length < 5 || !int.TryParse(f[0], out var id) || !double.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var ut)) continue;
                        DateTime.TryParse(f[3], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var set);
                        _alarms.Add(new Alarm { Id = id, Ut = ut, Owner = f[2], Set = set, Name = f[4] });
                        _nextId = Math.Max(_nextId, id + 1);
                    }
                }
                catch (Exception e) { LunaLog.Error("Warp alarms: could not read " + FilePath + ": " + e.Message); }
            }
        }

        /// <summary>(under Lock)</summary>
        private static void Save()
        {
            try
            {
                File.WriteAllLines(FilePath, _alarms.OrderBy(a => a.Ut).Select(a => string.Join("\t", a.Id.ToString(CultureInfo.InvariantCulture),
                    a.Ut.ToString("R", CultureInfo.InvariantCulture), a.Owner, a.Set.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture), a.Name)));
            }
            catch (Exception e) { LunaLog.Error("Warp alarms: could not write " + FilePath + ": " + e.Message); }
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-13 - lmp-cs41 (phase 2): shared alarms (a new file).
//   Change set lmp-cs41
//   (28) WarpAlarmSystem: Add (any player; its own alarm of the same name moves), Remove
//   (owner or console; "all"), the list, Universe/Alarms.txt, dropped 10 min of game
//   time after passing, CutAt for the subspace guard and the time keeper, the warp log.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
