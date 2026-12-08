using System;
using LmpClient.Base;
using LmpClient.Localization;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;
using LmpClient.VesselUtilities;

namespace LmpClient.Systems.KerbalSys
{
    public class KerbalEvents : SubSystem<KerbalSystem>
    {
        /// <summary>
        /// Use this event to send the kerbals just when we are about to start a flight.
        /// We use this event instead of onFlightReady as the latter is triggered once UI and everything is ready and this one is triggered
        /// SwitchSceneRequested is triggered before onFlightReady but this event is even earlier in the chain
        /// </summary>
        public void ValidationBeforeAssembly(bool validationResult)
        {
            var crew = FlightDriver.newShipManifest;
            if (crew == null) return;

            foreach (var protoCrew in crew.GetAllCrew(false))
            {
                if (protoCrew == null) continue;

                if (validationResult)
                {
                    //Always set the kerbals in a vessel as assigned
                    System.SetKerbalStatusWithoutTriggeringEvent(protoCrew, ProtoCrewMember.RosterStatus.Assigned);
                    System.MessageSender.SendKerbal(protoCrew);
                    LockSystem.Singleton.AcquireKerbalLock(protoCrew.name, true);
                }
                else
                {
                    System.SetKerbalStatusWithoutTriggeringEvent(protoCrew, ProtoCrewMember.RosterStatus.Available);
                    System.MessageSender.SendKerbal(protoCrew);
                }
            }
        }
        
        /// <summary>
        /// Event triggered when any kerbal status changes (kerbal dies, etc)
        /// </summary>
        public void StatusChange(ProtoCrewMember kerbal, ProtoCrewMember.RosterStatus previousStatus, ProtoCrewMember.RosterStatus newStatus)
        {
            if (previousStatus != newStatus)
            {
                //This is the case when we are removing a vessel from another player. This status change event will be called
                if (LockSystem.LockQuery.KerbalLockExists(kerbal.name) && !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal.name, SettingsSystem.CurrentSettings.PlayerName))
                {
                    System.SetKerbalStatusWithoutTriggeringEvent(kerbal, previousStatus);
                    return;
                }

                // FORK: lmp-cs21 (e) -- R4-16: during an EVA swap (going out, boarding) stock sets the kerbal Available
                // and then Assigned; neither is sent: the swap's end sends the kerbal once (KerbalSwapWindow)
                if (KerbalSwapWindow.IsHeld(kerbal.name, out var swapKind))
                {
                    LunaLog.Log($"[LMP]: Kerbal {kerbal.name} {previousStatus} -> {newStatus} during its {swapKind}: kept here, not sent (lmp-cs21 e)");
                    return;
                }

                // FORK: lmp-cs21 (a) -- KSP's roster check marks a crewed kerbal "missing" when no loaded craft
                // holds it, which at a join is every crewed kerbal (the server's craft are not loaded yet). Keep
                // the kerbal's status and send nothing while a craft this game knows lists it aboard; KSP restores
                // it when the craft loads (see the Fork Change Notes at the end of this file)
                if (newStatus == ProtoCrewMember.RosterStatus.Missing && System.IsAboardKnownVessel(kerbal.name, out var aboard))
                {
                    // FORK: lmp-cs21 (a2) -- KSP fires this event before it stores the new status, so setting it
                    // back here is overwritten; set it back on the next frame instead
                    var kept = previousStatus;
                    CoroutineUtil.StartFrameDelayedRoutine("lmp-cs21 keep kerbal", () =>
                    {
                        if (kerbal.rosterStatus == ProtoCrewMember.RosterStatus.Missing)
                            System.SetKerbalStatusWithoutTriggeringEvent(kerbal, kept);
                    }, 1);
                    LunaLog.Log($"[LMP]: Kept kerbal {kerbal.name} {previousStatus}, not missing: aboard {aboard} (lmp-cs21)");
                    return;
                }

                System.SetKerbalStatusWithoutTriggeringEvent(kerbal, newStatus);
                System.MessageSender.SendKerbal(kerbal);
                System.RefreshCrewDialog();

                // FORK: lmp-cs27 (E2) -- KSP sets a Missing kerbal's respawn time (UTaR) after this event, so the record
                // just sent has none (the server's ToD 0): send her again on the next frame, with it
                if (newStatus == ProtoCrewMember.RosterStatus.Missing)
                    CoroutineUtil.StartFrameDelayedRoutine("lmp-cs27 respawn time", () =>
                    {
                        if (kerbal.rosterStatus == ProtoCrewMember.RosterStatus.Missing)
                        {
                            System.MessageSender.SendKerbal(kerbal);
                            LunaLog.Log($"[LMP]: Kerbal {kerbal.name} Missing sent again with her respawn time (UT {kerbal.UTaR:F0})");
                        }
                    }, 1);
            }
        }

        /// <summary>
        /// This event is triggered when we hire a kerbal (previous type was applicant, new is crew)
        /// Also triggered when we sack a kerbal (previous type was crew, new is applicant)
        /// </summary>
        public void TypeChange(ProtoCrewMember kerbal, ProtoCrewMember.KerbalType previousType, ProtoCrewMember.KerbalType newType)
        {
            if (previousType != newType)
            {
                if (LockSystem.LockQuery.KerbalLockExists(kerbal.name) && !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal.name, SettingsSystem.CurrentSettings.PlayerName))
                {
                    LunaScreenMsg.PostScreenMessage(LocalizationContainer.ScreenText.KerbalNotYours, 5f, ScreenMessageStyle.UPPER_CENTER);
                    System.SetKerbalTypeWithoutTriggeringEvent(kerbal, ProtoCrewMember.KerbalType.Crew);
                    return;
                }

                System.SetKerbalTypeWithoutTriggeringEvent(kerbal, newType);
                System.MessageSender.SendKerbal(kerbal);
                System.RefreshCrewDialog();
            }
        }

        /// <summary>
        /// This event is triggered when a kerbal level changes. We send the new kerbal definition to the server
        /// </summary>
        public void KerbalLevelUp(ProtoCrewMember kerbal)
        {
            //This is the case when we are spectating and the kerbal levels up. Ignore the event and let the controller send the update
            if (LockSystem.LockQuery.KerbalLockExists(kerbal.name) && !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal.name, SettingsSystem.CurrentSettings.PlayerName))
            {
                return;
            }

            System.MessageSender.SendKerbal(kerbal);
            System.RefreshCrewDialog();
        }

        /// <summary>
        /// When returning to editor force all kerbals as available.
        /// Bear in mind that we will NOT have the kerbal lock!
        /// </summary>
        public void ReturningToEditor(EditorFacility data)
        {
            if (FlightGlobals.ActiveVessel == null || VesselCommon.IsSpectating) return;

            //Force setting the kerbals as available as when reverting their status will be "assigned"
            var kerbals = FlightGlobals.ActiveVessel.GetVesselCrew();
            foreach (var kerbal in kerbals)
            {
                System.SetKerbalStatusWithoutTriggeringEvent(kerbal, ProtoCrewMember.RosterStatus.Available);
                System.MessageSender.SendKerbal(kerbal);
            }
        }

        /// <summary>
        /// Force setting the kerbals as missing in a terminated vessel. We are sure that we have the locks as this event is triggered by LMP
        /// </summary>
        public void OnVesselTerminated(ProtoVessel terminatedVessel)
        {
            if (terminatedVessel == null) return;

            //Force setting the kerbals as missing as we don't have their kerbal lock
            var kerbals = terminatedVessel.GetVesselCrew();
            foreach (var kerbal in kerbals)
            {
                KerbalSystem.Singleton.SetKerbalStatusWithoutTriggeringEvent(kerbal, ProtoCrewMember.RosterStatus.Missing);
                System.MessageSender.SendKerbal(kerbal);
                LockSystem.Singleton.ReleaseKerbalLock(kerbal.name, 1);
            }
        }

        /// <summary>
        /// Force setting the kerbals as available in a recovered vessel. We are sure that we have the locks as this event is triggered by LMP
        /// </summary>
        public void OnVesselRecovered(ProtoVessel recoveredVessel)
        {
            if (recoveredVessel == null) return;

            //Force setting the kerbals as missing as we don't have their kerbal lock
            var kerbals = recoveredVessel.GetVesselCrew();
            foreach (var kerbal in kerbals)
            {
                KerbalSystem.Singleton.SetKerbalStatusWithoutTriggeringEvent(kerbal, ProtoCrewMember.RosterStatus.Available);
                System.MessageSender.SendKerbal(kerbal);
                LockSystem.Singleton.ReleaseKerbalLock(kerbal.name, 1);
            }
        }

        /// <summary>
        /// Event triggered by LMP when the vessel will be destroyed. We are sure that we have the locks as this event is triggered by LMP
        /// </summary>
        public void OnVesselWillDestroy(Vessel dyingVessel)
        {
            if (dyingVessel == null) return;

            foreach (var kerbal in dyingVessel.GetVesselCrew())
            {
                System.MessageSender.SendKerbal(kerbal);
                LockSystem.Singleton.ReleaseKerbalLock(kerbal.name, 0.5f);
            }
        }

        /// <summary>
        /// Whenever we load a vessel trigger a refresh of the astronaut complex if we are in it
        /// </summary>
        public void OnVesselLoaded(Vessel data)
        {
            if (System.AstronautComplex != null)
            {
                System.RefreshCrewDialog();
            }

            // FORK: lmp-cs21 (b) -- a craft's load can change its crew's status without KSP's status event (a
            // silent restore), so nothing is sent; send each kerbal aboard whose status differs from what the
            // server last had from or for this game
            if (data != null && !VesselCommon.IsSpectating)
            {
                foreach (var kerbal in data.GetVesselCrew())
                {
                    if (kerbal == null) continue;
                    if (LockSystem.LockQuery.KerbalLockExists(kerbal.name) && !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbal.name, SettingsSystem.CurrentSettings.PlayerName))
                        continue;
                    // FORK: lmp-cs21 (b2) -- a kerbal aboard a loaded craft is not missing: set it back to
                    // Assigned without the event, so the Missing from KSP's roster check is never sent
                    if (kerbal.rosterStatus == ProtoCrewMember.RosterStatus.Missing)
                    {
                        System.SetKerbalStatusWithoutTriggeringEvent(kerbal, ProtoCrewMember.RosterStatus.Assigned);
                        LunaLog.Log($"[LMP]: Kerbal {kerbal.name} was Missing aboard {data.vesselName}: set back to Assigned (lmp-cs21)");
                    }
                    if (System.LastKnownServerStatus.TryGetValue(kerbal.name, out var serverStatus) && serverStatus == kerbal.rosterStatus)
                        continue;

                    LunaLog.Log($"[LMP]: Kerbal {kerbal.name} is {kerbal.rosterStatus} aboard {data.vesselName} but the server last had " +
                                $"{(System.LastKnownServerStatus.TryGetValue(kerbal.name, out var s) ? s.ToString() : "nothing")}: sending it (lmp-cs21)");
                    System.MessageSender.SendKerbal(kerbal);
                }
            }

            // Defer the ValidateAssignments call so bulk vessel loads (e.g. scene transition with
            // many server vessels) coalesce into a single Updated() rather than one per vessel.
            System.RequestGameUpdate();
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
// 2026-12-06 - lmp-cs21: kerbal status kept right across joins (lmp-F10, K1).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs21-kerbal-status.md
//   (a) StatusChange: a change to Missing for a kerbal a known craft lists aboard is undone
//   and not sent (KerbalSystem.IsAboardKnownVessel). (b) OnVesselLoaded: each kerbal aboard
//   whose status differs from what the server last had is sent (a silent restore at a craft's
//   load sends nothing otherwise).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs21: kerbal status kept right across joins (lmp-F10, K1).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs21-kerbal-status.md
//   (a2) KSP fires the status event before it stores the new status, so (a) now sets
//   the kept status on the next frame (the first in-game test, 2026-12-06, showed the
//   Missing stored and then sent by (b)). (b2) a kerbal Missing aboard a loaded craft is
//   set back to Assigned without the event, so that Missing is never sent.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: respawns follow time (time-keeping part E).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs27-warp-gate.md
//   (E2) A change to Missing is sent again on the next frame, once KSP has set the
//   respawn time, so the server (and every game) has it and any game can bring her back.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-08 - lmp-cs21 (e): EVA swaps send the kerbal once (R4-16, r4).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs21-kerbal-status.md sec. 5
//   StatusChange sends nothing for a kerbal in an EVA swap (KerbalSwapWindow): stock's
//   interim Available at EVA start and at boarding reached the server, sometimes after
//   the Assigned (each send is its own task), and left a crewed kerbal Available.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
