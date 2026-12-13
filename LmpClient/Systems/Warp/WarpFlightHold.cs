using LmpClient.Network;
using LmpClient.VesselUtilities;
using System;

namespace LmpClient.Systems.Warp
{
    // FORK: lmp-cs41 (26) -- phase 3: the flight hold this game raises for the craft it flies (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// The "time bubble" round a flight: while the craft this game flies is in the air, coming down into the air within ten
    /// minutes, coming down to the ground of a world without air, or under power, nobody else may warp (the server shuts the
    /// gate for every other player and stands the warp turn's clock still). This game's own warps are not held by it (review
    /// H1): its own stops (the air, the ground, an alarm) are its own. Checked once a second; a hold begins once its rule has
    /// held for 2 s and ends once it has been clear for 5 s, so a landed craft flickering to sub-orbital raises nothing.
    /// Never for a spectator, and only in the flight scene.
    /// </summary>
    public static class WarpFlightHold
    {
        private const int OnAfter = 2, OffAfter = 5;
        /// <summary>Above the air, a craft whose path reaches it within this many seconds of game time holds.</summary>
        private const double AirAheadS = 600;

        private static int _onCount, _offCount;
        private static string _held = string.Empty;
        // (a craft whose altitude stands still in the air while the clock runs is a wreck the game has not let go of)
        private static Guid _frozenId;
        private static double _frozenAlt = double.NaN, _frozenSinceUt = double.NaN;
        private const double FrozenAfterS = 10;

        /// <summary>The hold this game reports now (empty: none), debounced; called once a second.</summary>
        public static string Step()
        {
            var now = Rule();
            if (now != null)
            {
                _offCount = 0;
                if (_held.Length > 0 || ++_onCount >= OnAfter) _held = now;
            }
            else
            {
                _onCount = 0;
                if (_held.Length > 0 && ++_offCount >= OffAfter) _held = string.Empty;
            }
            return _held;
        }

        public static void Reset()
        {
            _onCount = _offCount = 0;
            _held = string.Empty;
        }

        /// <summary>The rule the flown craft meets now, as the reason, or null.</summary>
        public static string Rule()
        {
            try
            {
                if (HighLogic.LoadedScene != GameScenes.FLIGHT || !FlightGlobals.ready || SpectatorRole.Active || VesselCommon.IsSpectating) return null;
                var v = FlightGlobals.ActiveVessel;
                if (v == null || v.mainBody == null || v.packed && v.LandedOrSplashed) return null;
                // (a craft destroyed in flight stays the game's active vessel until the scene changes, its situation frozen: no parts,
                // no root, or dead, it holds nothing; test-14 H2: a lob burnt up in the entry held every warp for minutes)
                if (v.rootPart == null || v.parts == null || v.parts.Count == 0 || v.state == Vessel.State.DEAD) return null;
                // (the frozen guard only where no engine pushes: a lander hovering still keeps its hold; test-14 review)
                var power = UnderPower(v);
                if (Frozen(v) && !power) return null;
                var body = v.mainBody;
                var name = body.bodyName;
                var onGround = v.LandedOrSplashed || v.situation == Vessel.Situations.PRELAUNCH;
                // (in the air first: an ascent reads "in the air" from lift-off to the top of the air, burning or coasting; test-14 H1)
                if (!onGround && body.atmosphere && v.altitude < body.atmosphereDepth) return "in the air of " + name;
                // FORK: lmp-cs41 (31) -- a hold another mod reports (AI Bridge: a landing under way over a world without air), before the
                // power rule so a landing reads one steady reason through its burns (test-14 H3b: it alternated with "under power")
                var extra = Extra();
                if (extra != null) return extra;
                if (power) return onGround ? "engines lit on the ground of " + name : "under power (a burn) in " + name + "'s sphere";
                if (onGround) return null;
                if (body.atmosphere)
                {
                    if (v.orbit != null && v.orbit.PeA < body.atmosphereDepth && AirWithin(v, body)) return "coming down into the air of " + name;
                    return null;
                }
                // (a world without air: the whole descent, the ground met on the path)
                // (not a craft standing on the ground that reads sub-orbital for a moment after a load or a switch: test-14, 6 s)
                if (v.situation == Vessel.Situations.SUB_ORBITAL && !(v.heightFromTerrain >= 0 && v.heightFromTerrain < 3 && v.srfSpeed < 1))
                    return "coming down to the ground of " + name;
                return null;
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>Off the ground and not on rails, its altitude unchanged (within 1 cm) for FrozenAfterS of game time: a wreck.</summary>
        private static bool Frozen(Vessel v)
        {
            var ut = Planetarium.GetUniversalTime();
            if (v.LandedOrSplashed || v.packed || v.id != _frozenId || double.IsNaN(_frozenAlt) || Math.Abs(v.altitude - _frozenAlt) > 0.01)
            {
                _frozenId = v.id;
                _frozenAlt = v.altitude;
                _frozenSinceUt = ut;
                return false;
            }
            return ut - _frozenSinceUt >= FrozenAfterS;
        }

        private static bool _extraFailed;

        private static string Extra()
        {
            var ask = WarpGate.FlightHoldExtra;
            if (ask == null) return null;
            try
            {
                var s = (ask() ?? string.Empty).Trim();
                _extraFailed = false;
                return s.Length == 0 ? null : s.Length > 120 ? s.Substring(0, 120) : s;
            }
            catch (Exception e)
            {
                if (!_extraFailed) LunaLog.LogWarning("[LMP]: WarpGate.FlightHoldExtra threw (no hold from it): " + e.Message);
                _extraFailed = true;
                return null;
            }
        }

        /// <summary>An engine of the craft pushing now (lit, throttle above 0, thrust).</summary>
        private static bool UnderPower(Vessel v)
        {
            foreach (var p in v.parts)
            {
                if (p == null) continue;
                foreach (var m in p.Modules)
                    if (m is ModuleEngines e && e.EngineIgnited && e.finalThrust > 0.01f && e.currentThrottle > 0f) return true;
            }
            return false;
        }

        /// <summary>The craft's path, on its present orbit, reaches the top of the air within AirAheadS of game time.</summary>
        private static bool AirWithin(Vessel v, CelestialBody body)
        {
            var r = body.Radius + body.atmosphereDepth;
            var ut = Planetarium.GetUniversalTime();
            for (double t = 10; t <= AirAheadS; t += 10)
                if (v.orbit.getRelativePositionAtUT(ut + t).magnitude <= r) return true;
            return false;
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-13 - lmp-cs41 (phase 3): the flight hold reporter (a new file).
//   Change set lmp-cs41
//   (26) WarpFlightHold.Step, once a second from WarpSystem.ReportWarpTurnBusy: the
//   rule the flown craft meets (in the air; above it, the air within 10 minutes on the
//   present orbit; a world without air, sub-orbital; any engine pushing, on the ground
//   or not), on after 2 s, off after 5 s; never for a spectator.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 3 test fixes): "in the air" before "under power"; no hold from
//   a destroyed or frozen craft (the frozen guard only without thrust); "in X's sphere" for a
//   burn; FlightHoldExtra after the power rule (31).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
