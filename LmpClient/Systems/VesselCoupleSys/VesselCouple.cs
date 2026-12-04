using HarmonyLib;
using LmpClient.Extensions;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Vessel;
using System;
using System.Reflection;

namespace LmpClient.Systems.VesselCoupleSys
{
    /// <summary>
    /// Class that maps a message class to a system class. This way we avoid the message caching issues
    /// </summary>
    public class VesselCouple
    {
        private static readonly MethodInfo GrappleMethod = typeof(ModuleGrappleNode).GetMethod("Grapple", AccessTools.all);
        private static readonly FieldInfo KerbalSeatField = typeof(KerbalEVA).GetField("kerbalSeat", AccessTools.all);

        #region Fields and Properties

        public double GameTime;
        public Guid VesselId;
        public Guid CoupledVesselId;
        public uint PartFlightId;
        public uint CoupledPartFlightId;
        public CoupleTrigger Trigger;

        private static bool _activeVesselIsWeakVessel;
        private static bool _activeVesselIsDominantVessel;

        private static Vessel _dominantVessel;
        private static Vessel _weakVessel;

        #endregion

        public bool ProcessCouple()
        {
            // FORK: lmp-cs01 (1) -- runs ProcessCoupleAndFollowUp, as the static ProcessCouple does
            //   (see the Fork Change Notes at the end of this file)
            return ProcessCoupleAndFollowUp(VesselId, CoupledVesselId, PartFlightId, CoupledPartFlightId, Trigger);
        }

        public static bool ProcessCouple(VesselCoupleMsgData msgData)
        {
            // FORK: lmp-cs01 (1) -- the entry point of the crash in issue #380
            //   (see the Fork Change Notes at the end of this file)
            return ProcessCoupleAndFollowUp(msgData.VesselId, msgData.CoupledVesselId, msgData.PartFlightId, msgData.CoupledPartFlightId, (CoupleTrigger)msgData.Trigger);
        }

        // FORK: lmp-cs01 (1) -- new: the statics cleared first; a couple not done here no longer throws
        //   (see the Fork Change Notes at the end of this file)
        /// <summary>
        /// Couples the weak vessel to the dominant one; when that can't be done here, removes the weak vessel
        /// </summary>
        private static bool ProcessCoupleAndFollowUp(Guid vesselId, Guid coupledVesselId, uint partFlightId, uint coupledPartFlightId, CoupleTrigger trigger)
        {
            _activeVesselIsWeakVessel = FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == coupledVesselId;
            _activeVesselIsDominantVessel = FlightGlobals.ActiveVessel && FlightGlobals.ActiveVessel.id == vesselId;

            //Forget the vessels of an earlier coupling, so one that isn't done here never acts on them
            _dominantVessel = null;
            _weakVessel = null;

            var coupleResult = ProcessCoupleInternal(vesselId, coupledVesselId, partFlightId, coupledPartFlightId, trigger);

            //Also when the coupling wasn't done here: if we flew the weak vessel and the dominant one was found, we go to it
            AfterCouplingEvent();

            if (!coupleResult)
            {
                LunaLog.Log($"[LMP]: Coupling of {coupledVesselId} to {vesselId} not done here; the joined vessel comes with the next proto update");
                VesselRemoveSystem.Singleton.KillVessel(coupledVesselId, false, "Killing coupled vessel during a undetected coupling");
            }

            return coupleResult;
        }

        private static bool ProcessCoupleInternal(Guid vesselId, Guid coupledVesselId, uint partFlightId, uint coupledPartFlightId, CoupleTrigger trigger)
        {
            if (!VesselCommon.DoVesselChecks(vesselId))
                return false;

            //If the coupling is against our OWN vessel we must FORCE the loading
            var forceLoad = FlightGlobals.ActiveVessel && (FlightGlobals.ActiveVessel.id == vesselId || FlightGlobals.ActiveVessel.id == coupledVesselId);

            _dominantVessel = FlightGlobals.FindVessel(vesselId);
            if (_dominantVessel == null) return false;
            if (!_dominantVessel.loaded && forceLoad) _dominantVessel.Load();

            _weakVessel = FlightGlobals.FindVessel(coupledVesselId);
            if (_weakVessel == null) return false;
            if (!_weakVessel.loaded && forceLoad) _weakVessel.Load();

            var protoPart = _dominantVessel.protoVessel.GetProtoPart(partFlightId);
            var coupledProtoPart = _weakVessel.protoVessel.GetProtoPart(coupledPartFlightId);
            if (protoPart != null && coupledProtoPart != null)
            {
                if (protoPart.partRef && coupledProtoPart.partRef)
                {
                    //Remember! The weak vessel must couple with the DOMINANT vessel and not the other way around!

                    // FORK: lmp-cs01 (2) -- an error or a missing module counts as not coupled, never a disconnect
                    //   (see the Fork Change Notes at the end of this file)
                    var coupled = false;
                    VesselCoupleSystem.Singleton.IgnoreEvents = true;
                    try
                    {
                        switch (trigger)
                        {
                            case CoupleTrigger.DockingNode:
                                var weakDockingNode = coupledProtoPart.partRef.FindModuleImplementing<ModuleDockingNode>();
                                if (weakDockingNode)
                                {
                                    var dominantDockingNode = protoPart.partRef.FindModuleImplementing<ModuleDockingNode>();
                                    if (dominantDockingNode)
                                    {
                                        weakDockingNode.DockToVessel(dominantDockingNode);
                                        coupled = true;
                                    }
                                }
                                break;
                            case CoupleTrigger.GrappleNode:
                                var grappleModule = coupledProtoPart.partRef.FindModuleImplementing<ModuleGrappleNode>();
                                if (grappleModule)
                                {
                                    GrappleMethod.Invoke(grappleModule, new object[] { coupledProtoPart, protoPart });
                                    coupled = true;
                                }
                                break;
                            case CoupleTrigger.Kerbal:
                                var kerbalEva = coupledProtoPart.partRef.FindModuleImplementing<KerbalEVA>();
                                if (kerbalEva)
                                {
                                    var seat = KerbalSeatField.GetValue(kerbalEva) as KerbalSeat;
                                    if (seat)
                                    {
                                        kerbalEva.fsm.RunEvent(kerbalEva.On_seatBoard);
                                        coupled = true;
                                    }
                                }
                                break;
                            case CoupleTrigger.Other:
                                coupledProtoPart.partRef.Couple(protoPart.partRef);
                                coupled = true;
                                break;
                        }
                    }
                    catch (Exception e)
                    {
                        LunaLog.LogError($"[LMP]: Error coupling {coupledVesselId} to {vesselId} ({trigger}): {e}");
                        coupled = false;
                    }
                    finally
                    {
                        VesselCoupleSystem.Singleton.IgnoreEvents = false;
                    }

                    // FORK: lmp-cs01 (3) -- coupled only when both parts are now in one vessel
                    //   (see the Fork Change Notes at the end of this file)
                    if (coupled && trigger != CoupleTrigger.Kerbal)
                        coupled = coupledProtoPart.partRef && protoPart.partRef && coupledProtoPart.partRef.vessel == protoPart.partRef.vessel;

                    return coupled;
                }
            }

            return false;
        }

        private static void AfterCouplingEvent()
        {
            if (_activeVesselIsWeakVessel)
            {
                if (_dominantVessel)
                {
                    FlightGlobals.ForceSetActiveVessel(_dominantVessel);
                    FlightInputHandler.SetNeutralControls();
                }
            }

            if (_activeVesselIsDominantVessel)
            {
                // FORK: lmp-cs01 (4) -- null when the couple wasn't done here: the crash of issue #380
                //   (see the Fork Change Notes at the end of this file)
                if (_dominantVessel)
                {
                    _dominantVessel.MakeActive();
                    FlightInputHandler.SetNeutralControls();
                }
            }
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
// 2026-12-04 - lmp-cs01: LunaMultiplayer/LunaMultiplayer#380, "Docking with other
//              player leads to one player getting kicked". The same change set is
//              in VesselCoupleEvents.cs (5) and VesselProtoEvents.cs (6, 7).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs01-coupling-disconnect.md
//   Seen:    player B docked a module to a station that player A was flying. A's game
//            logged a NullReferenceException in AfterCouplingEvent, called from the
//            static ProcessCouple(VesselCoupleMsgData), and LMP disconnected A (any
//            error in a message handler disconnects). The server kept the joined
//            vessel; A's game kept the old one, offline.
//   Why:     ProcessCoupleInternal returns false at DoVesselChecks when the dominant
//            vessel is ours, before _dominantVessel is set, so it is still null (or the
//            vessel of an earlier coupling) when AfterCouplingEvent makes it active.
//            The coupling can't be done in A's game anyway: the weak vessel's removal
//            arrives first.
//   Changes: (1) Both ProcessCouple entry points run ProcessCoupleAndFollowUp. It
//            clears the statics before each couple, runs AfterCouplingEvent as before
//            (also after a failed couple, so a player flying the weak vessel still goes
//            to the dominant one), and when the couple isn't done here logs "Coupling
//            of X to Y not done here" and removes the weak vessel: the joined vessel
//            comes with the docking player's proto update (sent by (5)).
//            (2) The replay is in try/catch/finally: an error is logged and counts as
//            not coupled, and IgnoreEvents is always cleared. A missing module also
//            counts as not coupled (before, it returned true).
//            (3) Coupled only when the two parts are now in one vessel. Part.Couple is
//            refused while spectating, for example; before, that returned true and left
//            the weak vessel beside the joined one. A seat boarding runs through the
//            kerbal's FSM, so it isn't checked.
//            (4) A null check on _dominantVessel before MakeActive (as in PR #660).
//   Not taken from PR #660 (open, not merged): its forced lock change, which takes the
//            joined vessel from the player flying the dominant one (and its locks are
//            not local in time for PartCoupled), and forceReload, with which a lagging
//            replayed copy rebuilds the docking player's vessel. The rule stays
//            master's: whoever controls the dominant vessel keeps the joined vessel;
//            the other player watches it.
//   Tested:  client built (dotnet build, Release): 0 errors, the same 3 warnings as
//            master; LmpClient.dll 4d328d00 (with lmp-cs02 and lmp-cs03). Two
//            independent AI code reviews of lmp-cs01. Installed in two test games on
//            one server 2026-12-04. In-game tests still to do: a dock to a vessel
//            another player flies, to one nobody flies, and between two vessels of
//            one game.
//   Upstream: not offered yet (no pull request); a comment for #380 is drafted, to
//            be offered once the in-game tests pass.
//   By:      Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
