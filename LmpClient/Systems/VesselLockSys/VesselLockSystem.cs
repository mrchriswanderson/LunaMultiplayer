using LmpClient.Base;
using LmpClient.Events;
using LmpClient.Localization;
using LmpClient.Network;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.VesselUtilities;
using LmpCommon.Locks;
using System;

namespace LmpClient.Systems.VesselLockSys
{
    /// <summary>
    /// This class handles the locks in the vessel
    /// </summary>
    public class VesselLockSystem : System<VesselLockSystem>
    {
        #region Fields & properties

        public const string SpectateLock = "LMP_Spectating";
        public const ControlTypes BlockAllControls = ControlTypes.ALLBUTCAMERAS ^ ControlTypes.MAP ^ ControlTypes.PAUSE ^
                                                     ControlTypes.APPLAUNCHER_BUTTONS ^ ControlTypes.VESSEL_SWITCHING ^ ControlTypes.GUI;

        private ScreenMessage _spectateMessage;

        private string GetVesselOwner => VesselCommon.IsSpectating ?
            LockSystem.LockQuery.GetControlLockOwner(FlightGlobals.ActiveVessel.id) :
            "";

        private VesselLockEvents VesselLockEvents { get; } = new VesselLockEvents();

        private string SpectatingMessage => VesselCommon.IsSpectating ? SpectatorRoleMessage ?? LocalizationContainer.ScreenText.Spectating + $" {GetVesselOwner}." : "";

        // FORK: lmp-cs20 (14) -- a spectator's own line: who flies the craft, or that nobody does
        private string SpectatorRoleMessage => !SpectatorRole.Active ? null
            : string.IsNullOrEmpty(GetVesselOwner) ? "Spectator: watching (nobody flies this craft)" : $"Spectator: watching {GetVesselOwner}";

        #endregion

        #region Base overrides

        public override string SystemName { get; } = nameof(VesselLockSystem);

        protected override void OnEnabled()
        {
            base.OnEnabled();
            GameEvents.onVesselChange.Add(VesselLockEvents.OnVesselChange);
            GameEvents.onLevelWasLoadedGUIReady.Add(VesselLockEvents.LevelLoaded);
            GameEvents.onVesselLoaded.Add(VesselLockEvents.VesselLoaded);
            LockEvent.onLockAcquire.Add(VesselLockEvents.LockAcquire);
            LockEvent.onLockRelease.Add(VesselLockEvents.LockReleased);
            VesselUnloadEvent.onVesselUnloading.Add(VesselLockEvents.VesselUnloading);
            FlightDriverEvent.onFlightStarted.Add(VesselLockEvents.FlightStarted);

            SetupRoutine(new RoutineDefinition(1000, RoutineExecution.Update, UpdateOnScreenSpectateMessage));
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            GameEvents.onVesselChange.Remove(VesselLockEvents.OnVesselChange);
            GameEvents.onLevelWasLoadedGUIReady.Remove(VesselLockEvents.LevelLoaded);
            GameEvents.onVesselLoaded.Remove(VesselLockEvents.VesselLoaded);
            LockEvent.onLockAcquire.Remove(VesselLockEvents.LockAcquire);
            LockEvent.onLockRelease.Remove(VesselLockEvents.LockReleased);
            VesselUnloadEvent.onVesselUnloading.Remove(VesselLockEvents.VesselUnloading);
            FlightDriverEvent.onFlightStarted.Remove(VesselLockEvents.FlightStarted);
        }

        #endregion

        #region Update methods

        /// <summary>
        /// Show a message on the screen if we are spectating
        /// </summary>
        private void UpdateOnScreenSpectateMessage()
        {
            if (VesselCommon.IsSpectating)
            {
                if (_spectateMessage != null)
                    _spectateMessage.duration = 0f;
                _spectateMessage = LunaScreenMsg.PostScreenMessage(SpectatingMessage, 1000 * 2, ScreenMessageStyle.UPPER_CENTER);
            }
            else
            {
                if (_spectateMessage != null)
                {
                    _spectateMessage.duration = 0f;
                    _spectateMessage = null;
                }
            }
        }

        #endregion

        #region Public methods

        public void StartSpectating(Guid spectatingVesselId)
        {
            VesselCommon.IsSpectating = true;

            //Lock all vessel controls
            InputLockManager.SetControlLock(BlockAllControls, SpectateLock);

            LockSystem.Singleton.AcquireSpectatorLock();
            LockSystem.Singleton.ReleaseAllPlayerSpecifiedLocks(LockType.Control, LockType.Update, LockType.Kerbal, LockType.UnloadedUpdate);

            //Disable "EVA" button
            HighLogic.CurrentGame.Parameters.Flight.CanEVA = false;
            SpectateEvent.onStartSpectating.Fire();
        }

        public void StopSpectating()
        {
            // FORK: lmp-cs20 (14) -- a spectator never stops spectating in flight (a released control lock, a switch);
            // out of flight (a scene change) the controls are unlocked as for anyone
            if (SpectatorRole.Active && HighLogic.LoadedScene == GameScenes.FLIGHT) return;

            VesselCommon.IsSpectating = false;

            //Unlock all vessel controls
            InputLockManager.RemoveControlLock(SpectateLock);

            if (LockSystem.LockQuery.SpectatorLockExists(SettingsSystem.CurrentSettings.PlayerName))
                LockSystem.Singleton.ReleaseSpectatorLock();

            //We are not spectating anymore so try to get as many unloaded update locks as possible
            foreach (var vessel in FlightGlobals.Vessels)
            {
                if (!LockSystem.LockQuery.UnloadedUpdateLockExists(vessel.id))
                    LockSystem.Singleton.AcquireUnloadedUpdateLock(vessel.id);
            }

            if (HighLogic.CurrentGame?.Parameters?.Flight != null)
                HighLogic.CurrentGame.Parameters.Flight.CanEVA = true;

            if (PauseMenu.exists && PauseMenu.isOpen)
                PauseMenu.canSaveAndExit = FlightGlobals.ClearToSave();

            SpectateEvent.onFinishedSpectating.Fire();
        }

        #endregion
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-07 - lmp-cs20 (14): a spectator never stops spectating in flight.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs20-spectator.md
//   StopSpectating returns in flight for a spectator (a released control lock, a
//   switch); its on-screen line says who flies the craft, or that nobody does.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
