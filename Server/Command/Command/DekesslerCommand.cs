using LmpCommon.Enums;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Server;
using Server.Command.Command.Base;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Definition;
using Server.Settings.Structures;
using Server.System;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using VesselClass = Server.System.Vessel.Classes.Vessel;

namespace Server.Command.Command
{
    public class DekesslerCommand : SimpleCommand
    {
        private static long _lastDekesslerTime;

        public static void CheckTimer()
        {
            //0 or less is disabled.
            if (GeneralSettings.SettingsStore.AutoDekessler > 0 &&
                ServerContext.ServerClock.ElapsedMilliseconds - _lastDekesslerTime >
                TimeSpan.FromMinutes(GeneralSettings.SettingsStore.AutoDekessler).TotalMilliseconds)
            {
                _lastDekesslerTime = ServerContext.ServerClock.ElapsedMilliseconds;
                RunDekessler();
            }
        }

        // FORK: lmp-cs09 (1) -- nothing sweeps; also "list", "keep <id>", "unkeep <id>", or an id
        //   (see the Fork Change Notes at the end of this file)
        public override bool Execute(string commandArgs)
        {
            var argument = commandArgs?.Trim() ?? string.Empty;
            if (argument.Length == 0)
            {
                RunDekessler(true);
                return true;
            }

            var words = argument.Split(new[] { ' ' }, 2, StringSplitOptions.RemoveEmptyEntries);
            switch (words[0].ToLowerInvariant())
            {
                case "list":
                    ListDebris();
                    return true;
                case "keep":
                case "unkeep":
                    if (words.Length == 2)
                        return SetKept(words[1].Trim(), words[0].ToLowerInvariant() == "keep");
                    LunaLog.Error($"Syntax error. Usage: /dekessler {words[0].ToLowerInvariant()} <vessel id>");
                    return false;
                default:
                    return RemoveOne(argument);
            }
        }

        // FORK: lmp-cs09 (2) -- DekesslerMode, MaxDebris and the keep list; each removal logged
        //   (see the Fork Change Notes at the end of this file)
        private static void RunDekessler(bool manual = false)
        {
            var removalCount = 0;
            var settings = GeneralSettings.SettingsStore;
            var kept = KeptIds(true);
            var keptCount = 0;
            var keptInSpace = 0;
            var inSpace = new List<KeyValuePair<Guid, VesselClass>>();

            var vesselList = VesselStoreSystem.CurrentVessels.ToArray();
            foreach (var vesselKeyVal in vesselList)
            {
                if (IsDebris(vesselKeyVal.Value))
                {
                    var onSurface = IsOnSurface(vesselKeyVal.Value);
                    if (kept.Contains(vesselKeyVal.Key))
                    {
                        keptCount++;
                        if (!onSurface) keptInSpace++;
                        continue;
                    }

                    if (settings.DekesslerMode == DekesslerMode.All || onSurface && !IsLoaded(vesselKeyVal.Key))
                    {
                        LunaLog.Normal($"Removing debris vessel: {vesselKeyVal.Key} ({Describe(vesselKeyVal.Value)})");

                        RemoveDebris(vesselKeyVal.Key);

                        removalCount++;
                    }
                    else if (!onSurface)
                    {
                        inSpace.Add(vesselKeyVal);
                    }
                }
            }

            var inSpaceCount = inSpace.Count + keptInSpace;
            var overCap = settings.MaxDebris > 0 ? inSpaceCount - settings.MaxDebris : 0;
            if (overCap > 0)
            {
                var stations = Stations();
                foreach (var vesselKeyVal in CapOrder(inSpace.Where(v => ExemptReason(v.Value) == null && !IsLoaded(v.Key)), stations, settings.DebrisNearKm).Take(overCap))
                {
                    var gap = stations.Count > 0 ? "; " + StationText(vesselKeyVal.Value, NearestStation(vesselKeyVal.Value, stations), settings.DebrisNearKm) : string.Empty;
                    LunaLog.Normal($"Removing debris vessel: {vesselKeyVal.Key} ({Describe(vesselKeyVal.Value)}{gap}) -- over MaxDebris {settings.MaxDebris}");
                    RemoveDebris(vesselKeyVal.Key);
                    removalCount++;
                    inSpaceCount--;
                }
            }

            if (removalCount > 0)
                LunaLog.Normal($"Removed {removalCount} debris");
            else if (manual)
                LunaLog.Normal("No debris to remove");

            if (!manual && removalCount == 0) return;
            if (inSpaceCount > 0 && settings.DekesslerMode == DekesslerMode.SurfaceOnly)
            {
                var cap = settings.MaxDebris > 0 ? $" (MaxDebris {settings.MaxDebris})" : string.Empty;
                LunaLog.Normal($"Kept {inSpaceCount} debris away from the surface{cap}. /dekessler list shows it");
                if (settings.MaxDebris > 0 && inSpaceCount > settings.MaxDebris)
                    LunaLog.Normal($"{inSpaceCount - settings.MaxDebris} over MaxDebris remain: kept, exempt or loaded in a game");
            }
            if (keptCount > 0)
                LunaLog.Normal($"{keptCount} debris on the keep list (/dekessler unkeep <id> releases one)");
        }

        // FORK: lmp-cs09 (3) -- list the debris: where each one is, and what a sweep does with it
        //   (see the Fork Change Notes at the end of this file)
        private static void ListDebris()
        {
            var settings = GeneralSettings.SettingsStore;
            var kept = KeptIds(false);
            var debris = VesselStoreSystem.CurrentVessels.ToArray()
                .Where(v => IsDebris(v.Value))
                .OrderBy(v => v.Value.GetOrbitingBodyName())
                .ThenBy(v => v.Value.Fields.GetSingle("name")?.Value)
                .ToArray();

            var stations = Stations();
            var inSpace = debris.Where(v => !IsOnSurface(v.Value)).ToArray();
            var inLine = CapOrder(inSpace.Where(v => !kept.Contains(v.Key) && ExemptReason(v.Value) == null && !IsLoaded(v.Key)), stations, settings.DebrisNearKm)
                .Select((v, i) => new { v.Key, Place = i + 1 })
                .ToDictionary(x => x.Key, x => x.Place);

            var auto = settings.AutoDekessler > 0
                ? $"AutoDekessler every {settings.AutoDekessler.ToString(CultureInfo.InvariantCulture)} min"
                : "AutoDekessler off";
            var cap = settings.MaxDebris > 0 ? $"MaxDebris {settings.MaxDebris}" : "MaxDebris off";
            var near = settings.DebrisNearKm > 0 ? $"DebrisNearKm {settings.DebrisNearKm}" : "DebrisNearKm off";
            LunaLog.Normal($"Debris: {debris.Length} vessel(s), {inSpace.Length} away from the surface, {debris.Count(d => kept.Contains(d.Key))} on the keep list. " +
                           $"DekesslerMode {settings.DekesslerMode}, {cap}, {near}, {auto}; {stations.Count} station(s)");

            foreach (var vesselKeyVal in debris)
            {
                var gap = stations.Count > 0 && !IsOnSurface(vesselKeyVal.Value)
                    ? "; " + StationText(vesselKeyVal.Value, NearestStation(vesselKeyVal.Value, stations), settings.DebrisNearKm)
                    : string.Empty;
                LunaLog.Normal($"{vesselKeyVal.Key} {Describe(vesselKeyVal.Value)}{gap}; {Fate(vesselKeyVal, settings, kept, inLine)}");
            }

            if (debris.Length > 0)
                LunaLog.Normal("/dekessler <id> removes one, /dekessler keep <id> keeps one (the id's first characters are enough when no other vessel's id starts with them)");
        }

        /// <summary>
        /// What a sweep does with this debris vessel, for the list
        /// </summary>
        private static string Fate(KeyValuePair<Guid, VesselClass> vesselKeyVal, GeneralSettingsDefinition settings,
            HashSet<Guid> kept, Dictionary<Guid, int> inLine)
        {
            if (kept.Contains(vesselKeyVal.Key)) return "on the keep list: never removed by a sweep";
            if (settings.DekesslerMode == DekesslerMode.All) return "a sweep removes it";
            if (IsOnSurface(vesselKeyVal.Value))
                return IsLoaded(vesselKeyVal.Key) ? "a sweep removes it once no game has it loaded" : "a sweep removes it";
            if (settings.MaxDebris <= 0) return "a sweep keeps it";

            var reason = ExemptReason(vesselKeyVal.Value);
            if (reason != null) return $"never removed by MaxDebris ({reason})";
            if (inLine.TryGetValue(vesselKeyVal.Key, out var place)) return $"removed only above MaxDebris, number {place} in line";
            return "loaded in a game: MaxDebris leaves it while loaded";
        }

        // FORK: lmp-cs09 (4) -- remove one debris vessel by its id, whatever DekesslerMode says
        //   (see the Fork Change Notes at the end of this file)
        private static bool RemoveOne(string id)
        {
            if (!TryFindId(id, VesselStoreSystem.CurrentVessels.Keys, out var vesselId) ||
                !VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel))
                return false;

            if (!IsDebris(vessel))
            {
                var type = vessel.Fields.GetSingle("type")?.Value ?? "Unknown";
                LunaLog.Error($"{vesselId} ({Describe(vessel)}) is of type {type}, not debris: /dekessler removes only debris");
                return false;
            }

            if (KeptIds(false).Contains(vesselId))
            {
                LunaLog.Error($"{vesselId} ({Describe(vessel)}) is on the keep list: /dekessler unkeep {vesselId} first");
                return false;
            }

            LunaLog.Normal($"Removing debris vessel: {vesselId} ({Describe(vessel)})");
            RemoveDebris(vesselId);
            return true;
        }

        // FORK: lmp-cs09 (5) -- upstream's removal and its message to every client, now shared
        //   (see the Fork Change Notes at the end of this file)
        private static void RemoveDebris(Guid vesselId)
        {
            VesselStoreSystem.RemoveVessel(vesselId);

            //Send a vessel remove message
            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<VesselRemoveMsgData>();
            msgData.VesselId = vesselId;

            MessageQueuer.SendToAllClients<VesselSrvMsg>(msgData);
        }

        // FORK: lmp-cs09 (6) -- what a sweep looks at: the type, the situation, the orbit, the parts
        //   (see the Fork Change Notes at the end of this file)
        private static readonly HashSet<string> SurfaceSituations =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "LANDED", "SPLASHED", "PRELAUNCH" };

        //Stock KSP's bodies: radius and the top of the atmosphere (0 = none) in metres, gravitational parameter in m3/s2.
        //The server has no body data
        private static readonly Dictionary<string, (double Radius, double AtmosphereTop, double Mu)> StockBodies =
            new Dictionary<string, (double Radius, double AtmosphereTop, double Mu)>
            {
                ["Sun"] = (261600000, 600000, 1.1723328e18),
                ["Moho"] = (250000, 0, 1.6860938e11),
                ["Eve"] = (700000, 90000, 8.1717302e12),
                ["Gilly"] = (13000, 0, 8.2894498e6),
                ["Kerbin"] = (600000, 70000, 3.5316e12),
                ["Mun"] = (200000, 0, 6.5138398e10),
                ["Minmus"] = (60000, 0, 1.7658e9),
                ["Duna"] = (320000, 50000, 3.0136321e11),
                ["Ike"] = (130000, 0, 1.8568369e10),
                ["Dres"] = (138000, 0, 2.1484489e10),
                ["Jool"] = (6000000, 200000, 2.82528e14),
                ["Laythe"] = (500000, 50000, 1.962e12),
                ["Vall"] = (300000, 0, 2.074815e11),
                ["Tylo"] = (600000, 0, 2.82528e12),
                ["Bop"] = (65000, 0, 2.4868349e9),
                ["Pol"] = (44000, 0, 7.2170208e8),
                ["Eeloo"] = (210000, 0, 7.4410815e10),
            };

        //A piece is near a station when its orbit's height range is within DebrisNearKm of the station's and its plane within this
        private const double NearTiltDeg = 10;

        /// <summary>
        /// True when the vessel's type is debris
        /// </summary>
        internal static bool IsDebris(VesselClass vessel) =>
            string.Equals(vessel.Fields.GetSingle("type")?.Value, "debris", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// True when the vessel is landed, splashed or on the launch site
        /// </summary>
        internal static bool IsOnSurface(VesselClass vessel) =>
            SurfaceSituations.Contains(vessel.Fields.GetSingle("sit")?.Value ?? string.Empty) ||
            string.Equals(vessel.Fields.GetSingle("landed")?.Value, "true", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(vessel.Fields.GetSingle("splashed")?.Value, "true", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// True when a sweep in this mode removes the vessel (the keep list and MaxDebris aside)
        /// </summary>
        internal static bool IsSwept(VesselClass vessel, DekesslerMode mode) =>
            IsDebris(vessel) && (mode == DekesslerMode.All || IsOnSurface(vessel));

        /// <summary>
        /// True when a game has the vessel loaded (its update lock) or flies it (its control lock)
        /// </summary>
        private static bool IsLoaded(Guid vesselId) =>
            LockSystem.LockQuery.UpdateLockExists(vesselId) || LockSystem.LockQuery.ControlLockExists(vesselId);

        /// <summary>
        /// Why MaxDebris never removes this vessel (a docking port, stored charge, Vessel Naming), or null
        /// </summary>
        internal static string ExemptReason(VesselClass vessel)
        {
            foreach (var part in vessel.Parts.GetAllValues())
            {
                if (part.Modules.Exists("ModuleDockingNode")) return "a docking port";
                if (part.VesselNaming != null) return "Vessel Naming";
                var charge = part.Resources.GetSingle("ElectricCharge")?.Value?.GetValue("amount")?.Value;
                if (double.TryParse(charge, NumberStyles.Any, CultureInfo.InvariantCulture, out var amount) && amount > 0)
                    return "stored charge";
            }

            return null;
        }

        /// <summary>
        /// The order MaxDebris removes debris in: coming down first; then, with DebrisNearKm, the pieces far from every
        /// station, the costliest to fetch first, and the near ones last; then the fewest parts; then the oldest
        /// </summary>
        internal static IEnumerable<KeyValuePair<Guid, VesselClass>> CapOrder(IEnumerable<KeyValuePair<Guid, VesselClass>> vessels,
            ICollection<VesselClass> stations = null, int nearKm = 0)
        {
            var useStations = nearKm > 0 && stations != null;
            return vessels
                .Select(v => new { Vessel = v, Down = IsComingDown(v.Value), Gap = useStations ? NearestStation(v.Value, stations) : null })
                .Select(r => new { r.Vessel, Tier = r.Down ? 0 : useStations && IsNear(r.Gap, nearKm) ? 2 : 1, Cost = r.Gap?.Cost ?? double.MaxValue })
                .OrderBy(r => r.Tier)
                .ThenByDescending(r => useStations && r.Tier == 1 ? r.Cost : 0)
                .ThenBy(r => r.Vessel.Value.Parts.Count())
                .ThenBy(r => double.TryParse(r.Vessel.Value.Fields.GetSingle("lct")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var lct) ? lct : double.MaxValue)
                .ThenBy(r => r.Vessel.Key)
                .Select(r => r.Vessel);
        }

        /// <summary>
        /// How far a vessel's orbit is from a station's: the gap between their height ranges, the angle between their planes,
        /// and an estimate of what fetching it costs (Cost as a fraction of the orbital speed; MetresPerSecond for a stock body)
        /// </summary>
        internal sealed class StationGap
        {
            public string Station;
            public double GapMetres;
            public double TiltDeg;
            public double Cost;
            public double? MetresPerSecond;
        }

        /// <summary>
        /// The station (type Station, not on the surface, around the same body) whose orbit is cheapest to reach, or null
        /// </summary>
        internal static StationGap NearestStation(VesselClass vessel, IEnumerable<VesselClass> stations)
        {
            if (!TryShape(vessel, out var periapsis, out var apoapsis, out var inclination, out var node))
                return null;

            StationGap best = null;
            var bodyName = vessel.GetOrbitingBodyName();
            foreach (var station in stations.Where(v => v != vessel && v.GetOrbitingBodyName() == bodyName))
            {
                if (!TryShape(station, out var stationPe, out var stationAp, out var stationInc, out var stationNode) || double.IsInfinity(stationAp))
                    continue;

                var gap = Math.Max(0, Math.Max(periapsis - stationAp, stationPe - apoapsis));
                var cosTilt = Math.Cos(Rad(inclination)) * Math.Cos(Rad(stationInc)) +
                              Math.Sin(Rad(inclination)) * Math.Sin(Rad(stationInc)) * Math.Cos(Rad(node - stationNode));
                var tilt = Math.Acos(Math.Max(-1, Math.Min(1, cosTilt))) * 180 / Math.PI;
                var semiMajorAxis = (stationPe + stationAp) / 2;
                //A small Hohmann transfer costs about v * gap / 2a; a plane change 2v * sin(tilt / 2)
                var cost = gap / (2 * semiMajorAxis) + 2 * Math.Sin(Rad(tilt) / 2);
                if (best != null && cost >= best.Cost) continue;

                best = new StationGap
                {
                    Station = station.Fields.GetSingle("name")?.Value ?? "Unknown",
                    GapMetres = gap,
                    TiltDeg = tilt,
                    Cost = cost,
                    MetresPerSecond = StockBodies.TryGetValue(bodyName, out var body) ? cost * Math.Sqrt(body.Mu / semiMajorAxis) : (double?)null
                };
            }

            return best;
        }

        /// <summary>
        /// True when the gap is within DebrisNearKm and NearTiltDeg
        /// </summary>
        internal static bool IsNear(StationGap gap, int nearKm) =>
            gap != null && gap.GapMetres <= nearKm * 1000.0 && gap.TiltDeg <= NearTiltDeg;

        /// <summary>
        /// The stations debris can be near: vessels of type Station that are not on the surface
        /// </summary>
        private static List<VesselClass> Stations() =>
            VesselStoreSystem.CurrentVessels.Values
                .Where(v => string.Equals(v.Fields.GetSingle("type")?.Value, "station", StringComparison.OrdinalIgnoreCase) && !IsOnSurface(v))
                .ToList();

        /// <summary>
        /// An orbit's periapsis and apoapsis radii from the body's centre (apoapsis infinite when escaping), inclination and
        /// longitude of the ascending node in degrees
        /// </summary>
        private static bool TryShape(VesselClass vessel, out double periapsis, out double apoapsis, out double inclination, out double node)
        {
            periapsis = apoapsis = inclination = node = 0;
            if (!double.TryParse(vessel.Orbit.GetSingle("SMA")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var sma) ||
                !double.TryParse(vessel.Orbit.GetSingle("ECC")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var ecc) ||
                !double.TryParse(vessel.Orbit.GetSingle("INC")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out inclination))
                return false;

            double.TryParse(vessel.Orbit.GetSingle("LAN")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out node);
            periapsis = sma * (1 - ecc);
            apoapsis = ecc < 1 ? sma * (1 + ecc) : double.PositiveInfinity;
            return true;
        }

        /// <summary>
        /// Degrees as radians
        /// </summary>
        private static double Rad(double degrees) => degrees * Math.PI / 180;

        /// <summary>
        /// The gap to the nearest station, for the list: "near Station Core: 4.0 km, 0.1 deg, about 7 m/s to match orbits"
        /// </summary>
        private static string StationText(VesselClass vessel, StationGap gap, int nearKm)
        {
            if (gap == null) return $"no station around {vessel.GetOrbitingBodyName()}";

            var where = nearKm <= 0 ? "from" : IsNear(gap, nearKm) ? "near" : "far from";
            var height = gap.GapMetres > 0 ? Km(gap.GapMetres) : "same heights";
            //The estimate leaves out the phasing a tug needs to catch the piece
            var speed = gap.MetresPerSecond >= 1 ? $", about {gap.MetresPerSecond.Value.ToString("0", CultureInfo.InvariantCulture)} m/s to match orbits" : string.Empty;
            return $"{where} {gap.Station}: {height}, {gap.TiltDeg.ToString("0.0", CultureInfo.InvariantCulture)} deg{speed}";
        }

        /// <summary>
        /// True for a path that comes down: flying, sub-orbital, or an orbit whose periapsis is in the atmosphere or below the surface
        /// </summary>
        internal static bool IsComingDown(VesselClass vessel)
        {
            var situation = (vessel.Fields.GetSingle("sit")?.Value ?? string.Empty).ToUpperInvariant();
            if (situation == "FLYING" || situation == "SUB_ORBITAL") return true;
            return situation == "ORBITING" && TryOrbit(vessel, out var periapsis, out _, out var atmosphereTop) &&
                   (periapsis <= 0 || periapsis < atmosphereTop);
        }

        /// <summary>
        /// The periapsis and apoapsis above the surface (apoapsis NaN when escaping), for a stock body
        /// </summary>
        private static bool TryOrbit(VesselClass vessel, out double periapsis, out double apoapsis, out double atmosphereTop)
        {
            periapsis = apoapsis = atmosphereTop = double.NaN;
            if (!StockBodies.TryGetValue(vessel.GetOrbitingBodyName(), out var body) ||
                !double.TryParse(vessel.Orbit.GetSingle("SMA")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var sma) ||
                !double.TryParse(vessel.Orbit.GetSingle("ECC")?.Value, NumberStyles.Any, CultureInfo.InvariantCulture, out var ecc))
                return false;

            periapsis = sma * (1 - ecc) - body.Radius;
            apoapsis = ecc < 1 ? sma * (1 + ecc) - body.Radius : double.NaN;
            atmosphereTop = body.AtmosphereTop;
            return true;
        }

        /// <summary>
        /// The vessel's name, situation and body; for a stock body its periapsis and apoapsis above the surface
        /// </summary>
        internal static string Describe(VesselClass vessel)
        {
            var name = vessel.Fields.GetSingle("name")?.Value ?? "Unknown";
            var situation = (vessel.Fields.GetSingle("sit")?.Value ?? "Unknown").ToUpperInvariant();
            var text = $"\"{name}\", {situation} at {vessel.GetOrbitingBodyName()}, {vessel.Parts.Count()} part(s)";

            if (IsOnSurface(vessel))
                return text + ", on the surface";

            var known = TryOrbit(vessel, out var periapsis, out var apoapsis, out var atmosphereTop);
            if (known)
            {
                //A path that comes down has its periapsis deep under the surface: only the apoapsis says much
                if (situation != "FLYING" && situation != "SUB_ORBITAL")
                    text += $", Pe {Km(periapsis)}";
                if (!double.IsNaN(apoapsis))
                    text += $", Ap {Km(apoapsis)}";
            }

            switch (situation)
            {
                case "FLYING":
                case "SUB_ORBITAL":
                    return text + ", coming down";
                case "ESCAPING":
                    return text + ", escaping";
                case "ORBITING" when known:
                    if (periapsis <= 0)
                        return text + ", Pe below the surface";
                    return periapsis < atmosphereTop
                        ? text + ", Pe inside the atmosphere"
                        : text + ", stays up until removed";
                default:
                    return text;
            }
        }

        /// <summary>
        /// Metres as kilometres, one decimal
        /// </summary>
        private static string Km(double metres) => (metres / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " km";

        /// <summary>
        /// The one vessel id in the pool that is, or starts with, the text given (at least 4 characters); poolName for the errors
        /// </summary>
        private static bool TryFindId(string id, IEnumerable<Guid> pool, out Guid vesselId, string poolName = "vessel")
        {
            vesselId = Guid.Empty;
            if (id.Length < 4)
            {
                LunaLog.Error("Syntax error. Usage: /dekessler [list | keep <id> | unkeep <id> | <vessel id>] (at least the id's first 4 characters)");
                return false;
            }

            var matches = Guid.TryParse(id, out var exact)
                ? pool.Where(k => k == exact).ToArray()
                : pool.Where(k => k.ToString().StartsWith(id, StringComparison.OrdinalIgnoreCase)).ToArray();

            if (matches.Length == 0)
            {
                LunaLog.Error($"No {poolName}'s id starts with '{id}'. /dekessler list shows the debris");
                return false;
            }

            if (matches.Length > 1)
            {
                LunaLog.Error($"{matches.Length} {poolName}s' ids start with '{id}': give more of the id");
                return false;
            }

            vesselId = matches[0];
            return true;
        }

        // FORK: lmp-cs09 (7) -- the keep list: debris no sweep removes, kept in Universe/DekesslerKeep.txt
        //   (see the Fork Change Notes at the end of this file)
        private static readonly object KeepLock = new object();
        private static HashSet<Guid> _keep;
        private static string KeepPath => Path.Combine(ServerContext.UniverseDirectory, "DekesslerKeep.txt");

        /// <summary>
        /// A copy of the keep list; with prune, ids whose vessel is gone are dropped from it first
        /// </summary>
        internal static HashSet<Guid> KeptIds(bool prune)
        {
            lock (KeepLock)
            {
                var keep = LoadKeep();
                if (prune && !VesselStoreSystem.CurrentVessels.IsEmpty &&
                    keep.RemoveWhere(id => !VesselStoreSystem.CurrentVessels.ContainsKey(id)) > 0)
                    SaveKeep();
                return new HashSet<Guid>(keep);
            }
        }

        /// <summary>
        /// Forgets the keep list read from the file, so that the next use reads it again
        /// </summary>
        internal static void ReloadKeepList()
        {
            lock (KeepLock) _keep = null;
        }

        /// <summary>
        /// /dekessler keep and unkeep
        /// </summary>
        private static bool SetKept(string id, bool keep)
        {
            lock (KeepLock)
            {
                var list = LoadKeep();
                var pool = keep ? VesselStoreSystem.CurrentVessels.Keys : (IEnumerable<Guid>)list;
                if (!TryFindId(id, pool, out var vesselId, keep ? "vessel" : "kept vessel"))
                    return false;

                VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel);
                var what = vessel != null ? $"{vesselId} ({Describe(vessel)})" : $"{vesselId} (no longer in the universe)";
                if (keep && (vessel == null || !IsDebris(vessel)))
                {
                    LunaLog.Error($"{what} is not debris: only debris is swept, so only debris can be kept");
                    return false;
                }

                if (keep ? !list.Add(vesselId) : !list.Remove(vesselId))
                {
                    LunaLog.Normal($"{what} is {(keep ? "already" : "not")} on the keep list");
                    return true;
                }

                SaveKeep();
                LunaLog.Normal(keep
                    ? $"Keeping debris vessel: {what}. No sweep removes it until /dekessler unkeep"
                    : $"No longer keeping debris vessel: {what}");
                return true;
            }
        }

        /// <summary>
        /// The keep list, read from its file the first time (under KeepLock)
        /// </summary>
        private static HashSet<Guid> LoadKeep()
        {
            if (_keep != null) return _keep;

            _keep = new HashSet<Guid>();
            if (File.Exists(KeepPath))
            {
                foreach (var line in File.ReadAllLines(KeepPath))
                {
                    var first = line.Split(new[] { ' ', '\t' }, 2, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
                    if (first != null && Guid.TryParse(first, out var vesselId))
                        _keep.Add(vesselId);
                }
            }

            return _keep;
        }

        /// <summary>
        /// Writes the keep list to its file in one step, each id with the vessel's name (under KeepLock)
        /// </summary>
        private static void SaveKeep()
        {
            var lines = new List<string> { "# Debris that /dekessler, AutoDekessler and MaxDebris never remove. Change it with /dekessler keep|unkeep <id>" };
            foreach (var vesselId in _keep.OrderBy(k => k))
            {
                var name = VesselStoreSystem.CurrentVessels.TryGetValue(vesselId, out var vessel) ? vessel.Fields.GetSingle("name")?.Value : null;
                lines.Add(name != null ? $"{vesselId} {name}" : vesselId.ToString());
            }

            Directory.CreateDirectory(ServerContext.UniverseDirectory);
            var temporary = KeepPath + ".tmp";
            File.WriteAllLines(temporary, lines);
            File.Move(temporary, KeepPath, true);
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
// 2026-12-04 - lmp-cs09: /dekessler can keep the debris that is still in space, cap
//              it, list it, keep chosen pieces, and remove one piece by its id.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs09-dekessler-surface.md
//   Seen:    AutoDekessler (every 0.5 min by default) removes every debris vessel,
//            wherever it is: a fairing's two halves left in orbit were gone within
//            a minute. An operator who wants debris kept until it comes down has no
//            such choice, and no way to see the debris first (/vessel info needs a
//            name or an id). Each game's Max Persistent Debris (250) only trims that
//            game's save; the server's universe has no limit.
//   Why:     RunDekessler tests the type alone. The stored vessel has its situation
//            ("sit"), orbit and parts (modules, resources, Vessel Naming).
//   Changes: (1) Execute: no argument sweeps, as before (the admin message and the
//            timer too); "list"; "keep <id>" and "unkeep <id>"; anything else is a
//            vessel id, or its first characters (at least 4).
//            (2) RunDekessler reads the new settings DekesslerMode (All, the
//            default, as before; SurfaceOnly removes only debris LANDED, SPLASHED or
//            PRELAUNCH that no game has loaded) and MaxDebris (0 = no limit): above
//            it, debris away from the surface is removed in CapOrder (with
//            DebrisNearKm, far from every station first), never one on
//            the keep list, loaded in a game (update or control lock) or exempt
//            (ExemptReason: a docking port, stored charge, Vessel Naming). Kept
//            pieces count toward the limit. Each removal is logged with the vessel's
//            name and place; a manual run, or a sweep that removed some, says what
//            was kept. The keep list applies in both modes.
//            (3) ListDebris and Fate: one line per debris vessel (id, name,
//            situation, body, parts, periapsis and apoapsis, what comes next, its
//            gap to the nearest station) and what a sweep does with it, with its
//            place in line under MaxDebris.
//            (4) RemoveOne: one debris vessel by its id, whatever the mode; refused
//            for another type or a kept piece.
//            (5) RemoveDebris: upstream's removal and its message to every client,
//            moved out of the loop unchanged, for (2) and (4).
//            (6) IsDebris, IsOnSurface, IsSwept, IsLoaded, ExemptReason, CapOrder
//            (coming down first: flying, sub-orbital, or periapsis in the air or
//            below the ground; then, with the setting DebrisNearKm, debris far from
//            every station, the costliest to fetch first, and the near ones last;
//            then the fewest parts; then the oldest launch, lct), NearestStation
//            (a vessel of type Station around the same body: the gap between the
//            height ranges, the angle between the planes, and a fetch estimate,
//            v * gap / 2a + 2v * sin(angle / 2), as a fraction of v for the order
//            and in m/s for a stock body), IsNear (within DebrisNearKm and 10 deg),
//            Stations, TryShape, StationText, IsComingDown, TryOrbit, Describe, Km,
//            Rad, TryFindId. Periapsis and apoapsis
//            need the body's radius, which the server does not have: the stock
//            bodies' radii, atmosphere tops and gravity are listed here; for
//            another body they are left out. "Stays up until removed": stock KSP
//            has no orbital decay, and a vessel on rails has no drag.
//            (7) The keep list, Universe/DekesslerKeep.txt: one id per line, with
//            the vessel's name; written in one step; ids whose vessel is gone are
//            dropped at the next sweep (never while the store is empty).
//   Not taken: keeping debris by age; other craft than stations as anchors (they
//            come and go); bodies from mods; a name changed from "... Debris" as
//            an exemption (a game under LMP can rename only the craft it flies).
//            The client: nothing in it changes.
//   Tested:  2026-12-04: the server built, no warning from the changed files;
//            ServerTest 39 passed, with the new DekesslerCommandTest (10 tests: the
//            situations, Describe, ExemptReason, CapOrder with and without the near
//            rule, NearestStation, the keep list and a capped sweep through
//            Execute). Two harnesses outside the fork ran
//            Execute as the console does: list, sweeps in both modes and under
//            MaxDebris, keep, unkeep, the refusals; and the settings written to and
//            read from GeneralSettings.xml. Not yet: a real server's console and
//            timer, the locks with games on, our test server (image to rebuild).
//   Upstream: not offered yet.
//   By:      Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
