using LmpClient.Base;
using LmpClient.Systems.KerbalSys;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.Utilities;
using System;

namespace LmpClient.Systems.VesselCrewSys
{
    public class VesselCrewEvents : SubSystem<VesselCrewSystem>
    {
        /// <summary>
        /// Event triggered when a kerbal boards a vessel
        /// </summary>
        public void OnCrewBoard(Guid kerbalId, string kerbalName, Vessel vessel)
        {
            LunaLog.Log($"[LMP]: Crew boarding detected: {kerbalName} into {vessel?.vesselName}");

            // FORK: lmp-cs21 (e) -- R4-16: the EVA craft's one removal, with the reason "Boarded" (OnVesselWillDestroy
            // leaves a boarding EVA craft to this), on the kill list so a late update cannot bring it back; its craft
            // locks go, the kerbal's lock stays (the kerbal is in this game's craft); then the craft with its new
            // crew; the kerbal itself is sent once a few frames later, as Assigned (KerbalSwapWindow)
            VesselRemoveSystem.Singleton.MessageSender.SendVesselRemove(kerbalId, true, "Boarded");
            LockSystem.Singleton.ReleaseAllVesselLocks(null, kerbalId);
            VesselRemoveSystem.Singleton.KillVessel(kerbalId, true, "Killing kerbal-vessel as it boarded a vessel");

            VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(vessel, true, "Crew boarded");
            KerbalSwapWindow.End(kerbalName, $"ended aboard {vessel?.vesselName}", KerbalSwapWindow.FramesAfterCraft);
        }

        /// <summary>
        /// Trigger an event once the kerbal in EVA is ready to be sent
        /// </summary>
        public void OnCrewEva(GameEvents.FromToAction<Part, Part> data)
        {
            EvaReady.FireOnCrewEvaReady(data.to.FindModuleImplementing<KerbalEVA>());
        }

        /// <summary>
        /// Kerbal in eva is initialized with orbit data and ready to be sent to the server
        /// </summary>
        public void CrewEvaReady(Vessel evaVessel)
        {
            VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(evaVessel, true, "Kerbal EVA");

            // FORK: lmp-cs21 (e) -- R4-16: the EVA craft is sent; the kerbal follows once, as Assigned
            var kerbal = evaVessel != null && evaVessel.GetVesselCrew().Count > 0 ? evaVessel.GetVesselCrew()[0] : null;
            KerbalSwapWindow.End(kerbal != null ? kerbal.name : evaVessel?.vesselName, "ended, the EVA craft sent", KerbalSwapWindow.FramesAfterCraft);
        }

        /// <summary>
        /// Crew in the vessel has been modified so send the vessel to the server
        /// </summary>
        public void OnCrewModified(Vessel vessel)
        {
            if (!vessel.isEVA && LockSystem.LockQuery.UnloadedUpdateLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName))
                VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(vessel, true, "Crew modified");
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
// 2026-12-08 - lmp-cs21 (e): EVA swaps send the kerbal once (R4-16, r4).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs21-kerbal-status.md sec. 5
//   OnCrewBoard: one removal of the EVA craft, reason "Boarded", on the kill list; the
//   kerbal's lock kept (upstream passed the Unity object's name, which never matched);
//   the kerbal sent once after the craft. CrewEvaReady: the kerbal sent once after the
//   EVA craft.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
