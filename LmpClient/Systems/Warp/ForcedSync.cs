using LmpClient.Network;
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
            if (HighLogic.LoadedScene != GameScenes.FLIGHT) return null;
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

            return null;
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
//-------------------------------------------------------------------------------------/
