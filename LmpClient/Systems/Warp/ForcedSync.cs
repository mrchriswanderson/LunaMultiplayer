using LmpClient.Network;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;
using System;
using System.Collections.Generic;

namespace LmpClient.Systems.Warp
{
    // FORK: lmp-cs16 (10) -- a move forward ordered by the server, kept until a safe moment (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// The server's order to move forward to the newest subspace (WarpForceSyncMsgData), held until this game is at a
    /// safe moment, then applied by WarpSystem (ApplyForcedSync). Never applied in an unsafe moment, however long it lasts.
    /// Other mods read the public fields by reflection, and may add a veto (Vetoes: return a reason, or null).
    /// </summary>
    public static class ForcedSync
    {
        private static readonly object Gate = new object();

        /// <summary>The subspace ordered, or int.MinValue for none.</summary>
        public static int PendingSubspace { get; private set; } = int.MinValue;
        public static double PendingTimeDifference { get; private set; }
        public static string PendingReason { get; private set; } = string.Empty;
        public static DateTime PendingSince { get; private set; }
        /// <summary>Why the order waits, as last checked; empty when it does not.</summary>
        public static string DeferredBecause { get; set; } = string.Empty;

        /// <summary>The last move applied: seconds forward, the reason, and when (UTC); and how many so far.</summary>
        public static double LastAppliedSeconds { get; set; }
        public static string LastAppliedReason { get; set; } = string.Empty;
        public static DateTime LastAppliedAt { get; set; }
        public static int AppliedCount { get; set; }

        /// <summary>
        /// Vetoes from other mods (the AI Bridge: a flight plan's coast step, an autopilot program, a wait for a node).
        /// Each is given the jump's size in seconds and returns why now is not safe, or null (a manoeuvre node or a
        /// wait inside the jump is the bridge's to see). Called on Unity's main thread.
        /// </summary>
        public static readonly List<Func<double, string>> Vetoes = new List<Func<double, string>>();

        public static bool HasPending => PendingSubspace != int.MinValue;

        /// <summary>From the message handler (not Unity's thread).</summary>
        public static void Order(int subspace, double timeDifference, string reason)
        {
            lock (Gate)
            {
                if (PendingSubspace != subspace) PendingSince = DateTime.UtcNow;
                PendingSubspace = subspace;
                PendingTimeDifference = timeDifference;
                PendingReason = reason ?? string.Empty;
            }
        }

        public static void Clear()
        {
            lock (Gate)
            {
                PendingSubspace = int.MinValue;
                PendingReason = string.Empty;
                DeferredBecause = string.Empty;
            }
        }

        /// <summary>
        /// Why moving forward now would hurt the flight, or null when it is safe. Safe: not in flight (the Space Center,
        /// the editors, the tracking station), landed or splashed and still (the pad in the safety bubble included), a
        /// stable orbit above the atmosphere with nothing firing and nothing closing in.
        /// </summary>
        public static string UnsafeReason(double jumpSeconds)
        {
            foreach (var veto in Vetoes.ToArray())
            {
                try
                {
                    var why = veto(jumpSeconds);
                    if (!string.IsNullOrEmpty(why)) return why;
                }
                catch (Exception) { }
            }

            if (TimeWarp.CurrentRate > 1.01f) return "time warp is on";
            // FORK: lmp-cs16 (10) -- never in the middle of a scene change (Launch pressed in the editor, a flight ending)
            if (HighLogic.LoadedScene == GameScenes.LOADING || HighLogic.LoadedScene == GameScenes.LOADINGBUFFER) return "a scene is loading";
            // FORK: R4-235 (r4) -- outside the flight (Space Center, Tracking Station, editors) the craft left in flight still move
            // with the clock: a jump carries them along their paths on rails
            if (HighLogic.LoadedScene != GameScenes.FLIGHT) return OtherCraftReason(jumpSeconds, Guid.Empty);
            if (!FlightGlobals.ready) return "the flight is still loading";
            var v = FlightGlobals.ActiveVessel;
            if (v == null) return "the flight is still loading";
            // FORK: lmp-cs20 (16) -- a spectator's game flies nothing and sends nothing: moving it forward hurts no flight
            if (SpectatorRole.Active) return null;
            if (VesselCommon.IsSpectating) return "watching another player's craft";
            if (v.isEVA && !v.LandedOrSplashed) return "a kerbal on EVA off the ground";

            // FORK: R4-120 (r4) -- never across a change of sphere of influence. The game takes a craft over at most one
            //   patch change per frame, and a jump far past one put a craft on a Mun transfer into a bound, retrograde
            //   Mun orbit it never flew (no capture burn); a jump also moves craft along their current orbit only. So:
            //   not when the craft's orbit leaves its sphere (an encounter, an escape) before the jump ends, not on any
            //   open orbit (the situation can still read the old one), and not in the first seconds after a change.
            var soiWhy = SoiReason(v, jumpSeconds);
            if (soiWhy != null) return soiWhy;

            switch (v.situation)
            {
                case Vessel.Situations.PRELAUNCH:
                case Vessel.Situations.LANDED:
                case Vessel.Situations.SPLASHED:
                    if (v.srfSpeed > 0.5) return "moving on the ground";
                    break;
                case Vessel.Situations.FLYING:
                    return "flying in the atmosphere";
                case Vessel.Situations.SUB_ORBITAL:
                    return "on a suborbital path";
                case Vessel.Situations.ESCAPING:
                    return "on an escape path";
                case Vessel.Situations.ORBITING:
                    if (v.mainBody.atmosphere && v.orbit.PeA < v.mainBody.atmosphereDepth) return "periapsis inside the atmosphere";
                    if (v.orbit.PeA < 0) return "periapsis below the surface";
                    break;
            }

            foreach (var part in v.parts)
            {
                foreach (var module in part.Modules)
                {
                    if (module is ModuleEngines engine && engine.EngineIgnited && engine.finalThrust > 0.01f) return "an engine is firing";
                    if (module is ModuleRCS rcs && rcs.rcsEnabled && rcs.thrustForces != null)
                        foreach (var force in rcs.thrustForces)
                            if (force > 0.01f) return "RCS is firing";
                }
            }

            foreach (var other in FlightGlobals.VesselsLoaded)
            {
                if (other == null || other == v || other.vesselType == VesselType.Flag) continue;
                var distance = (other.GetWorldPos3D() - v.GetWorldPos3D()).magnitude;
                var closing = (other.obt_velocity - v.obt_velocity).magnitude;
                if (v.LandedOrSplashed && other.LandedOrSplashed) closing = (other.srf_velocity - v.srf_velocity).magnitude;
                if (distance < 200 && closing > 0.05) return $"{other.vesselName} is {distance:F0} m away and moving";
                if (distance < 2300 && closing > 0.2) return $"{other.vesselName} is {distance:F0} m away at {closing:F1} m/s";
            }

            // FORK: R4-235 (r4) -- and every other craft that counts (a capsule left behind after a switch)
            return OtherCraftReason(jumpSeconds, v.id);
        }

        /// <summary>
        /// FORK: R4-235 (r4) -- why a jump of <paramref name="jumpSeconds"/> would carry a craft other than
        /// <paramref name="skipId"/> along its path on rails into the air or down to the ground, or null. Counted: crewed craft
        /// (a kerbal on EVA too) that no other player flies, and uncrewed craft this game holds a control or update lock on;
        /// in flight only (not landed, splashed or on the pad). Not counted: debris, flags, asteroids and comets, parts set
        /// down on the ground. A crewed craft is named before an uncrewed one. The ground of a body without air is taken as
        /// its highest terrain (a periapsis below it counts).
        /// </summary>
        public static string OtherCraftReason(double jumpSeconds, Guid skipId)
        {
            var vessels = FlightGlobals.Vessels;
            if (vessels == null || vessels.Count == 0) return null;
            var me = SettingsSystem.CurrentSettings.PlayerName;
            var now = Planetarium.GetUniversalTime();
            var until = now + Math.Max(0, jumpSeconds) + 60;
            string uncrewed = null;
            foreach (var v in vessels.ToArray())
            {
                try
                {
                    if (v == null || v.id == skipId || v.state == Vessel.State.DEAD || !Counts(v.vesselType)) continue;
                    if (v.LandedOrSplashed || v.situation == Vessel.Situations.PRELAUNCH) continue;
                    if (LockSystem.LockQuery.ControlLockExists(v.id) && !LockSystem.LockQuery.ControlLockBelongsToPlayer(v.id, me)) continue;
                    var crewed = v.isEVA || CrewCount(v) > 0;
                    if (!crewed && !LockSystem.LockQuery.ControlLockBelongsToPlayer(v.id, me) && !LockSystem.LockQuery.UpdateLockBelongsToPlayer(v.id, me)) continue;
                    var path = PathTrap(v.orbit, now, until);
                    if (path == null) continue;
                    var why = $"{v.vesselName}{(crewed ? " (crewed)" : string.Empty)} would be carried on rails {path}, inside the jump: switch to it and fly it, or raise its periapsis";
                    if (crewed) return why;
                    if (uncrewed == null) uncrewed = why;
                }
                catch (Exception) { }
            }
            return uncrewed;
        }

        private static bool Counts(VesselType type)
        {
            switch (type)
            {
                case VesselType.Debris:
                case VesselType.Flag:
                case VesselType.SpaceObject:
                case VesselType.Unknown:
                case VesselType.DroppedPart:
                case VesselType.DeployedScienceController:
                case VesselType.DeployedSciencePart:
                case VesselType.DeployedGroundPart:
                    return false;
                default:
                    return true;
            }
        }

        private static int CrewCount(Vessel v)
        {
            if (v.loaded) return v.GetCrewCount();
            return v.protoVessel != null ? v.protoVessel.GetVesselCrew().Count : 0;
        }

        /// <summary>
        /// FORK: R4-235 (r4) -- where this orbit patch goes into the air, or below the highest ground of a body without air,
        /// between now and <paramref name="until"/> (cut at a change of sphere), in words; null when it stays above.
        /// </summary>
        private static string PathTrap(Orbit o, double now, double until)
        {
            var b = o?.referenceBody;
            if (b == null) return null;
            var t = o.patchEndTransition;
            if ((t == Orbit.PatchTransitionType.ENCOUNTER || t == Orbit.PatchTransitionType.ESCAPE) && o.EndUT > now && o.EndUT < until) until = o.EndUT;
            double top;
            string into;
            if (b.atmosphere)
            {
                top = b.Radius + b.atmosphereDepth;
                into = "into " + b.bodyName + "'s air";
            }
            else if (b.hasSolidSurface)
            {
                var highest = 0d;
                try { if (b.pqsController != null) highest = Math.Max(0, b.pqsController.radiusMax - b.Radius); } catch (Exception) { }
                top = b.Radius + highest;
                into = $"below {b.bodyName}'s highest ground ({highest:F0} m)";
            }
            else return null;

            var at = FirstBelowUT(o, top, now, until);
            if (double.IsNaN(at)) return null;
            return at - now < 1 ? into + " now (it is there)" : $"{into} in {at - now:F0} s";
        }

        /// <summary>
        /// FORK: R4-235 (r4) -- the first time in [now, until] at which the orbit's radius is below <paramref name="top"/>,
        /// or NaN: now, if it is below already; else on the inbound leg to the next periapsis (from the apoapsis when
        /// outbound now), where the radius only falls, found by halving (as the AI Bridge's air-entry search).
        /// </summary>
        private static double FirstBelowUT(Orbit o, double top, double now, double until)
        {
            if (o.PeR >= top) return double.NaN;
            if (o.getRelativePositionAtUT(now).magnitude < top) return now;
            var pe = o.eccentricity < 1.0 ? o.GetNextPeriapsisTime(now) : now + o.timeToPe;
            if (double.IsNaN(pe) || pe <= now) return double.NaN;
            var lo = now;
            if (o.eccentricity < 1.0)
            {
                var ap = o.GetNextApoapsisTime(now);
                if (ap < pe) lo = ap;
            }
            if (lo >= until) return double.NaN;
            var hi = pe;
            for (var i = 0; i < 60; i++)
            {
                var mid = 0.5 * (lo + hi);
                if (o.getRelativePositionAtUT(mid).magnitude > top) lo = mid;
                else hi = mid;
            }
            return hi <= until ? hi : double.NaN;
        }

        // FORK: R4-120 (r4) -- the body the active craft was last seen around, and when (real time) that changed
        private static CelestialBody _lastBody;
        private static float _bodyChangedAt = -1000f;
        // FORK: R4-207 (r4) -- the craft the body was noted for: a switch to a craft around another body is not an entry
        private static Guid _lastVesselId = Guid.Empty;
        private const float SoiSettleSeconds = 15f;

        /// <summary>
        /// FORK: R4-120 (r4) -- why a jump of <paramref name="jumpSeconds"/> would cross a change of sphere of influence
        /// of the active craft, or null. Margin: a minute past the jump's end.
        /// </summary>
        private static string SoiReason(Vessel v, double jumpSeconds)
        {
            if (_lastVesselId != v.id)
            {
                // FORK: R4-207 (r4) -- another craft became the active one (a switch, a launch, a scene load): note its
                // body without calling it an entry; before, the body was noted only when this check ran, so going from
                // a craft at Kerbin to one at the Mun read as "just entered the sphere of Mun"
                _lastVesselId = v.id;
                _lastBody = v.mainBody;
            }
            else if (_lastBody != v.mainBody)
            {
                if (_lastBody != null) _bodyChangedAt = UnityEngine.Time.realtimeSinceStartup;
                _lastBody = v.mainBody;
            }
            if (UnityEngine.Time.realtimeSinceStartup - _bodyChangedAt < SoiSettleSeconds)
                return $"the craft just entered the sphere of {v.mainBody.bodyName}";

            if (v.LandedOrSplashed) return null;
            var o = v.orbit;
            if (o == null) return null;
            if (o.eccentricity >= 1.0) return "on an escape path";

            var t = o.patchEndTransition;
            if (t != Orbit.PatchTransitionType.ENCOUNTER && t != Orbit.PatchTransitionType.ESCAPE) return null;
            var inSeconds = o.EndUT - Planetarium.GetUniversalTime();
            if (inSeconds > jumpSeconds + 60) return null;
            var where = t == Orbit.PatchTransitionType.ENCOUNTER
                ? "into the sphere of " + (o.nextPatch?.referenceBody != null ? o.nextPatch.referenceBody.bodyName : "another body")
                : "out of the sphere of " + o.referenceBody.bodyName;
            return $"the orbit goes {where} in {inSeconds:F0} s, inside the jump";
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs16: the master keeps time (phase A, forced sync).
//   Change set lmp-cs16
//   A new file: the server's order, held until safe, and the safe test (after a
//   review: any suborbital path at any height, a periapsis in the
//   atmosphere, an engine or RCS firing, another craft within 200 m and moving or
//   within 2.3 km closing faster than 0.2 m/s, a kerbal on EVA off the ground, time
//   warp, watching another player's craft, and other mods' vetoes). An unsafe moment
//   is never jumped, however long it lasts. A veto is given the jump's seconds (a
//   manoeuvre node or a wait inside the jump is only the bridge's to see).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs16: not while a scene loads (Launch pressed in the editor, a
//   flight ending) or before the flight is ready (cs41's table of what happens where).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs20 (16): the forced sync moves a spectator at any moment.
//   Change set lmp-cs20
//   UnsafeReason returns null for a spectator once the flight is loaded (other mods'
//   vetoes and a scene change still wait it): it flies nothing and sends nothing.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-10 - R4-120 (r4): never across a change of sphere of influence. A move of +25,133 s applied as a craft on a
//   Mun transfer entered the Mun's sphere (the warp to it had just ended, its situation still read a Kerbin orbit)
//   and left it in a bound retrograde Mun orbit with no capture burn. SoiReason: unsafe when the orbit's patch ends
//   (an encounter or an escape) before the jump ends plus a minute, on any open orbit (eccentricity 1 or more), and
//   for 15 s after the craft's main body changed.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - R4-207: a craft switch is not a sphere entry.
//   SoiReason noted the active craft's body only when it ran, so switching from a craft
//   at Kerbin to one at the Mun read as "the craft just entered the sphere of Mun" and held
//   a forced sync 15 s for nothing. The body is now noted per craft: a new active craft only
//   sets it; a change of body under the same craft still counts as an entry.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - R4-235: no jump that carries a craft left in flight into the air or the ground.
//   A crewed capsule was suborbital at Kerbin 164,859 s behind the newest time. The forced
//   sync was held only while that capsule was the active craft in the flight scene: at the
//   Space Center, the Tracking Station or an editor UnsafeReason said safe, and in flight it
//   read the active craft only, so a switch to a safe craft or leaving the flight would have
//   let the jump carry the capsule along its path on rails past its periapsis. (At the Space
//   Center this game holds no locks, so a craft killed there is also reported to the server
//   as destroyed.) OtherCraftReason now checks every craft that counts, in every scene:
//   crewed craft (EVA kerbals too) that no other player flies, and uncrewed craft this game
//   holds a control or update lock on, in flight; not debris, flags, asteroids or parts set
//   down. Unsafe when the craft's path goes into the air (a body with air) or below the
//   highest terrain (a body without) before the jump ends plus a minute, cut at a change of
//   sphere; the reason names the craft. The manual Sync button (WarpSystem.SyncToSubspace)
//   refuses such a move forward too. A join still goes to the newest time (the server drops
//   a leaver's empty subspace): that part stays open.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
