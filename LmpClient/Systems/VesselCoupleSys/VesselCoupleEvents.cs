using LmpClient.Base;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.Systems.Warp;
using LmpClient.VesselUtilities;
using System;
using LmpCommon.Enums;

namespace LmpClient.Systems.VesselCoupleSys
{
    public class VesselCoupleEvents : SubSystem<VesselCoupleSystem>
    {
        public void CoupleStart(Part partFrom, Part partTo)
        {
            if (VesselCommon.IsSpectating || System.IgnoreEvents) return;

            //If neither the vessel 1 or vessel2 locks belong to us, ignore the coupling
            if (!LockSystem.LockQuery.UpdateLockBelongsToPlayer(partFrom.vessel.id, SettingsSystem.CurrentSettings.PlayerName) &&
                !LockSystem.LockQuery.UpdateLockBelongsToPlayer(partTo.vessel.id, SettingsSystem.CurrentSettings.PlayerName)) return;

            LunaLog.Log($"Detected part couple! Part: {partFrom.partName} Vessel: {partFrom.vessel.id} - CoupledPart: {partTo.partName} CoupledVessel: {partTo.vessel.id}");
        }

        public void CoupleComplete(Part partFrom, Part partTo, Guid removedVesselId)
        {
            if (VesselCommon.IsSpectating || System.IgnoreEvents) return;

            //If neither the vessel 1 or vessel2 locks belong to us, ignore the coupling
            if (!LockSystem.LockQuery.UpdateLockBelongsToPlayer(partFrom.vessel.id, SettingsSystem.CurrentSettings.PlayerName) &&
                !LockSystem.LockQuery.UpdateLockBelongsToPlayer(removedVesselId, SettingsSystem.CurrentSettings.PlayerName)) return;

            LunaLog.Log($"Couple complete! Removed vessel: {removedVesselId}");

            //Yes, the couple event is called by the WEAK vessel!!
            var trigger = partTo.FindModuleImplementing<ModuleDockingNode>() != null ? CoupleTrigger.DockingNode :
                partTo.FindModuleImplementing<ModuleGrappleNode>() != null ? CoupleTrigger.GrappleNode :
                partTo.FindModuleImplementing<KerbalEVA>() != null ? CoupleTrigger.Kerbal : CoupleTrigger.Other;

            System.MessageSender.SendVesselCouple(partFrom.vessel, partTo.flightID, removedVesselId, partFrom.flightID, trigger);

            // FORK: lmp-cs01 (5) -- send the joined vessel; VesselProtoEvents.PartCoupled can't, it runs after this
            //   (see the Fork Change Notes at the end of this file)
            VesselProtoSystem.Singleton.DelayedSendVesselMessage(partFrom.vessel.id, 0.5f, false, "Parts coupled (joined vessel)");

            var ownFinalVessel = LockSystem.LockQuery.UpdateLockBelongsToPlayer(partFrom.vessel.id, SettingsSystem.CurrentSettings.PlayerName);
            if (ownFinalVessel)
            {
                foreach (var kerbal in partFrom.vessel.GetVesselCrew())
                {
                    LockSystem.Singleton.AcquireKerbalLock(kerbal.name, true);
                }

                JumpIfVesselOwnerIsInFuture(removedVesselId);
            }
            else
            {
                JumpIfVesselOwnerIsInFuture(partFrom.vessel.id);
            }

            VesselRemoveSystem.Singleton.MessageSender.SendVesselRemove(removedVesselId, false, $"Coupled/Docked ({trigger})");
            VesselRemoveSystem.Singleton.DelayedKillVessel(removedVesselId, false, "Killing coupled vessel during a detected coupling", 500);
            LockSystem.Singleton.ReleaseAllVesselLocks(null, removedVesselId);
        }


        /// <summary>
        /// Jumps to the subspace of the controller vessel in case they're more advanced in time
        /// </summary>
        private static void JumpIfVesselOwnerIsInFuture(Guid vesselId)
        {
            var dominantVesselOwner = LockSystem.LockQuery.GetControlLockOwner(vesselId);
            if (dominantVesselOwner != null)
            {
                var dominantVesselOwnerSubspace = WarpSystem.Singleton.GetPlayerSubspace(dominantVesselOwner);
                WarpSystem.Singleton.WarpIfSubspaceIsMoreAdvanced(dominantVesselOwnerSubspace);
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
// 2026-12-04 - lmp-cs01: LunaMultiplayer/LunaMultiplayer#380. The full entry (what
//              was seen, why, tests) is at the end of VesselCouple.cs. This file's
//              part:
//   Write-up: CustomCodeDoc/change-sets/lmp-cs01-coupling-disconnect.md
//   (5) CoupleComplete asks for the joined vessel's proto (DelayedSendVesselMessage,
//       0.5 s), with a using for LmpClient.Systems.VesselProtoSys.
//   Why: the player flying the dominant vessel can't do the coupling in their game
//       (VesselCouple.cs (1)), so they take the joined vessel from this proto. Before,
//       nothing sent it: VesselProtoEvents.PartCoupled also handles onPartCoupled,
//       but KSP fires an event's handlers last added first, and VesselCoupleSystem is
//       enabled after VesselProtoSystem, so PartCoupled runs after this handler has
//       released the removed vessel's locks (ReleaseAllVesselLocks, local at once).
//       It then owns neither update lock and sends nothing; the other game got the
//       joined vessel only once the docking player came to own it.
//       Delayed 0.5 s: this runs inside Part.Couple, and ModuleDockingNode's FSM moves
//       the ports to "Docked (docker)" and "Docked (dockee)" only after DockToVessel
//       returns, so a proto taken now holds them as "Acquire" (seen in the server's
//       universe). The delayed send goes once per vessel, so with PartCoupled's
//       there is one.
//   Tested: with lmp-cs01 at the end of VesselCouple.cs.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
