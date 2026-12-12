using HarmonyLib;
using System;

namespace LmpClient.Systems.VesselPartSyncFieldSys
{
    // FORK: lmp-cs43 (1) -- a part state received from the craft's owner is applied to the part on screen, not only to
    // the saved copy. Before this a parachute opened by staging, an action group or a program stayed packed in every
    // other game (only a right-click Deploy was shown), and a game that took the craft over could open it again.
    /// <summary>
    /// Brings a loaded copy's part modules to the state the craft's owner sent. Called for craft this game neither
    /// controls nor updates (the caller checks), so the copy never sends the change back.
    /// </summary>
    public static class LivePartState
    {
        /// <summary>Applies a received enum field to the live module, where we know how to do it safely.</summary>
        public static void ApplyEnum(ProtoPartModuleSnapshot module, string fieldName, string value)
        {
            try
            {
                if (module?.moduleRef == null || string.IsNullOrEmpty(value)) return;
                if (module.moduleRef is ModuleParachute chute && fieldName == nameof(ModuleParachute.deploymentState))
                    ApplyChute(chute, value);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: lmp-cs43 could not apply {fieldName}={value} to {module?.moduleName}: {e.Message}");
            }
        }

        /// <summary>
        /// The owner's chute state, on the copy: armed, half open or open -> armed here too (Deploy), and the copy's own
        /// chute opens by the same pressure and height, since the copy flies the owner's path; cut -> cut; packed again
        /// (an engineer's repack) -> repacked. A copy already at or past the state is left alone.
        /// </summary>
        private static void ApplyChute(ModuleParachute chute, string value)
        {
            ModuleParachute.deploymentStates target;
            try { target = (ModuleParachute.deploymentStates)Enum.Parse(typeof(ModuleParachute.deploymentStates), value, true); }
            catch (Exception) { return; }

            var live = chute.deploymentState;
            if (live == target) return;

            switch (target)
            {
                case ModuleParachute.deploymentStates.ACTIVE:
                case ModuleParachute.deploymentStates.SEMIDEPLOYED:
                case ModuleParachute.deploymentStates.DEPLOYED:
                    if (live != ModuleParachute.deploymentStates.STOWED) return;
                    chute.Deploy();
                    Log(chute, live, target, "Deploy");
                    break;
                case ModuleParachute.deploymentStates.CUT:
                    chute.CutParachute();
                    Log(chute, live, target, "CutParachute");
                    break;
                case ModuleParachute.deploymentStates.STOWED:
                    var repack = AccessTools.Method(typeof(ModuleParachute), "Repack");
                    if (repack == null) { Log(chute, live, target, "none (no Repack)"); return; }
                    repack.Invoke(chute, null);
                    Log(chute, live, target, "Repack");
                    break;
            }
        }

        private static void Log(PartModule module, ModuleParachute.deploymentStates from, ModuleParachute.deploymentStates to, string call)
        {
            LunaLog.Log($"[LMP]: lmp-cs43 chute {module.part?.flightID} on {module.vessel?.vesselName}: copy {from}, owner {to}: {call}");
        }
    }
}
