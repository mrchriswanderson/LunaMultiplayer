using LmpClient.Base;
using LmpClient.Diagnostics;
using LmpClient.Events;
using LmpClient.Extensions;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;

namespace LmpClient.Systems.VesselImmortalSys
{
    /// <summary>
    /// This class makes the other vessels immortal, this way if we crash against them they are not destroyed but we do.
    /// In the other player screens they will be destroyed and they will send their new vessel definition.
    /// </summary>
    public class VesselImmortalSystem : System<VesselImmortalSystem>
    {
        #region Fields & properties

        public static VesselImmortalEvents VesselImmortalEvents { get; } = new VesselImmortalEvents();

        #endregion

        #region Base overrides

        public override string SystemName { get; } = nameof(VesselImmortalSystem);

        protected override void OnEnabled()
        {
            base.OnEnabled();
            RailEvent.onVesselGoneOnRails.Add(VesselImmortalEvents.VesselGoOnRails);
            RailEvent.onVesselGoneOffRails.Add(VesselImmortalEvents.VesselGoOffRails);
            GameEvents.onVesselPartCountChanged.Add(VesselImmortalEvents.PartCountChanged);
            GameEvents.onVesselChange.Add(VesselImmortalEvents.OnVesselChange);
            SpectateEvent.onStartSpectating.Add(VesselImmortalEvents.StartSpectating);
            SpectateEvent.onFinishedSpectating.Add(VesselImmortalEvents.FinishSpectating);
            LockEvent.onLockAcquire.Add(VesselImmortalEvents.OnLockAcquire);
            LockEvent.onLockRelease.Add(VesselImmortalEvents.OnLockRelease);

            VesselInitializeEvent.onVesselInitialized.Add(VesselImmortalEvents.VesselInitialized);
            GameEvents.onVesselCreate.Add(VesselImmortalEvents.OnVesselCreated);

            foreach (var vessel in FlightGlobals.VesselsLoaded)
            {
                SetImmortalStateBasedOnLock(vessel, "system enabled");
            }

            // FORK: R4-41 (r4) -- the physics trace runs while this system does (in flight, connected)
            PhysicsJumpTrace.Start();
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            RailEvent.onVesselGoneOnRails.Remove(VesselImmortalEvents.VesselGoOnRails);
            RailEvent.onVesselGoneOffRails.Remove(VesselImmortalEvents.VesselGoOffRails);
            GameEvents.onVesselPartCountChanged.Remove(VesselImmortalEvents.PartCountChanged);
            GameEvents.onVesselChange.Remove(VesselImmortalEvents.OnVesselChange);
            SpectateEvent.onStartSpectating.Remove(VesselImmortalEvents.StartSpectating);
            SpectateEvent.onFinishedSpectating.Remove(VesselImmortalEvents.FinishSpectating);
            LockEvent.onLockAcquire.Remove(VesselImmortalEvents.OnLockAcquire);
            LockEvent.onLockRelease.Remove(VesselImmortalEvents.OnLockRelease);

            VesselInitializeEvent.onVesselInitialized.Remove(VesselImmortalEvents.VesselInitialized);
            GameEvents.onVesselCreate.Remove(VesselImmortalEvents.OnVesselCreated);

            foreach (var vessel in FlightGlobals.VesselsLoaded)
            {
                vessel.SetImmortal(false);
            }

            PhysicsJumpTrace.Stop();
        }

        #endregion

        #region public methods

        /// <summary>
        /// Sets the immortal state based on the lock you have on that vessel
        /// </summary>
        public void SetImmortalStateBasedOnLock(Vessel vessel, string why = null)
        {
            if (vessel == null) return;

            var isOurs = LockSystem.LockQuery.ControlLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName) ||
                         LockSystem.LockQuery.UpdateLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName) ||
                         !LockSystem.LockQuery.UpdateLockExists(vessel.id);

            // FORK: R4-41 (r4) -- every change logged with its reason, loaded or not (upstream logs only a loaded
            // vessel's change, without the reason); a change near the active vessel also marks the physics trace
            var wasImmortal = vessel.IsImmortal();
            if (wasImmortal != !isOurs)
            {
                LunaLog.Log($"[LMP]: Immortal {(wasImmortal ? "on -> off" : "off -> on")}: {vessel.vesselName} {vessel.id} " +
                            $"(loaded={vessel.loaded}, packed={vessel.packed}, {why ?? "no reason given"})");
                if (vessel.loaded) PhysicsJumpTrace.Mark($"IMMORTAL {(wasImmortal ? "off" : "on")}: '{vessel.vesselName}' ({why})");
            }

            vessel.SetImmortal(!isOurs);
        }

        #endregion
    }
}
