using LmpClient.Base;
using LmpClient.Systems.Lock;
using System;
using System.Collections;
using UnityEngine;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.VesselUtilities;

namespace LmpClient.Systems.VesselEvaEditorSys
{
    public class VesselEvaEditorEvents : SubSystem<VesselEvaEditorSystem>
    {
        public void EVAConstructionModePartAttached(Vessel vessel, Part part)
        {
            if (VesselCommon.IsSpectating) return;
            VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(vessel, reason: "EVA construction: part attached");
        }

        public void EVAConstructionModePartDetached(Vessel vessel, Part part)
        {
            if (VesselCommon.IsSpectating) return;
            VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(vessel, reason: "EVA construction: part detached");
        }

        public void VesselCreated(Vessel vessel)
        {
            if (vessel == null || VesselCommon.IsSpectating) return;

            // Two distinct creation paths route through GameEvents.onNewVesselCreated and need to
            // be sent to the server here:
            //   1. EVA Construction Mode part drops - already gated by System.DetachingPart, set by
            //      EVAConstructionEvent.onDroppingPart/onDroppedPart.
            //   2. Breaking Ground deployable science placements - the kerbal places a science
            //      part from inventory and KSP spins it up as a new vessel of type
            //      DeployedSciencePart / DeployedScienceController. This path does NOT fire any
            //      EVAConstructionEvent, so without this branch the vessel was created locally,
            //      had locks acquired by VesselLockSystem's bulk pass, but its proto was never
            //      transmitted - leaving an "orphan" lock on the server and a vessel that only
            //      existed in the placing player's local save.
            var isEvaConstructionDrop = System.DetachingPart;
            var isDeployableScience = vessel.vesselType == VesselType.DeployedSciencePart
                                   || vessel.vesselType == VesselType.DeployedScienceController;

            if (!isEvaConstructionDrop && !isDeployableScience) return;

            LockSystem.Singleton.AcquireUpdateLock(vessel.id, true, true);
            LockSystem.Singleton.AcquireUnloadedUpdateLock(vessel.id, true, true);

            var reason = isEvaConstructionDrop
                ? "EVA construction: new vessel from detached part"
                : "Breaking Ground: deployed science part placed";

            VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(vessel, reason: reason);

            // FORK: R4-321 (r4) -- the proto above is taken while KSP is still setting the part up. For an Experiment
            // Control Station it holds ModuleGroundExpControl canComm = False (canComm is True only once the
            // station is switched on and powered), and nothing sends the craft again (no crew, part or node
            // changes). Every other game, and this one after a rejoin, then loads a station with no link home:
            // while unloaded it never transmits ("Deployed Science Cluster has no CommNet connection to home").
            // Send it once more when it has settled; DeployedScienceComm sends it again if power comes later.
            if (isDeployableScience)
                MainSystem.Singleton.StartCoroutine(SendDeployedScienceWhenSettled(vessel.id));
        }

        private const float DeployedScienceSettleMaxSeconds = 60f;

        private static IEnumerator SendDeployedScienceWhenSettled(Guid vesselId)
        {
            var deadline = Time.realtimeSinceStartup + DeployedScienceSettleMaxSeconds;
            yield return new WaitForSeconds(2f);

            Vessel vessel;
            while (true)
            {
                vessel = FlightGlobals.FindVessel(vesselId);
                if (vessel == null || vessel.state == Vessel.State.DEAD) yield break;
                if (!vessel.loaded || DeployedScienceSettled(vessel) || Time.realtimeSinceStartup >= deadline) break;
                yield return new WaitForSeconds(1f);
            }

            if (VesselCommon.IsSpectating) yield break;

            var settled = !vessel.loaded || DeployedScienceSettled(vessel);
            LunaLog.Log($"Breaking Ground: sending {vessel.vesselName} ({vesselId}) again " +
                        (settled ? "now it has settled" : $"after {DeployedScienceSettleMaxSeconds:0} s (not settled: still spawning or no link home)"));
            VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(vessel, true, "Breaking Ground: deployed science settled");
        }

        /// <summary>
        /// FORK: R4-321 (r4) -- true once KSP has finished setting a deployed science craft up: not spawning any more and, on an
        /// Experiment Control Station, the canComm it would save is True. (canComm is no KSPField: the first version read
        /// Fields["canComm"], found nothing and passed at once, so the station went out 2 s after placement still saving False.
        /// A station placed before its generator stays False here until it has power: it is then sent after 60 s, and again
        /// by DeployedScienceComm once it is powered.)
        /// </summary>
        private static bool DeployedScienceSettled(Vessel vessel)
        {
            if (vessel.vesselSpawning) return false;
            return DeployedScienceComm.SavedCanComm(vessel) != false;
        }

        public void OnDroppingPart()
        {
            System.DetachingPart = true;
        }

        public void OnDroppedPart()
        {
            System.DetachingPart = false;
        }

        public void OnAttachingPart(Part part)
        {
            if (part.vessel)
                VesselRemoveSystem.Singleton.MessageSender.SendVesselRemove(part.vessel, true, "EVA construction: attaching part");
        }
    }
}
