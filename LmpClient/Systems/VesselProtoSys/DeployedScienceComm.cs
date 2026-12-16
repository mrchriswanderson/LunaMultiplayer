using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using System;
using System.Collections.Generic;

namespace LmpClient.Systems.VesselProtoSys
{
    /// <summary>
    /// FORK: R4-321 (r4) -- a Breaking Ground Experiment Control Station's link home while its craft is unloaded.
    ///
    /// KSP gives an unloaded craft its CommNet antenna from the saved part modules: the station's ModuleGroundExpControl answers
    /// with the canComm value saved in the craft, and that value is True only while the station is switched on AND powered
    /// (it goes False with the generators off, whatever the link). canComm is not a KSPField: it is only seen in what the module
    /// saves. A station saved unpowered (placed before its generator, the usual order) keeps canComm = False in that copy;
    /// every game that loads the copy has an unloaded station with no antenna, which never transmits ("Deployed Science Cluster
    /// has no CommNet connection to home"), until someone flies near it.
    ///
    /// The game holding a loaded station's update lock therefore sends the craft again, with a forced reload, whenever the
    /// canComm it would save differs from the copy last sent or loaded.
    /// </summary>
    public static class DeployedScienceComm
    {
        private const string ControlModule = "ModuleGroundExpControl";

        /// <summary>The canComm last sent (or, at the first look, loaded) per station craft.</summary>
        private static readonly Dictionary<Guid, bool> Known = new Dictionary<Guid, bool>();

        /// <summary>The canComm a loaded craft's control station would save now; null when it has none.</summary>
        public static bool? SavedCanComm(Vessel vessel)
        {
            if (vessel == null || !vessel.loaded) return null;
            foreach (var part in vessel.parts)
            {
                if (part == null) continue;
                foreach (PartModule module in part.Modules)
                {
                    if (module == null || module.moduleName != ControlModule) continue;
                    var node = new ConfigNode("MODULE");
                    module.Save(node);
                    return bool.TryParse(node.GetValue("canComm"), out var canComm) ? canComm : (bool?)null;
                }
            }
            return null;
        }

        /// <summary>The canComm held by a craft's saved copy (the one it was loaded from or last sent); null when it has none.</summary>
        public static bool? CopyCanComm(ProtoVessel protoVessel)
        {
            if (protoVessel?.protoPartSnapshots == null) return null;
            foreach (var part in protoVessel.protoPartSnapshots)
            {
                if (part?.modules == null) continue;
                foreach (var module in part.modules)
                {
                    if (module?.moduleName != ControlModule || module.moduleValues == null) continue;
                    return bool.TryParse(module.moduleValues.GetValue("canComm"), out var canComm) ? canComm : (bool?)null;
                }
            }
            return null;
        }

        /// <summary>Called every few seconds for each loaded craft this game sends: sends a station again when its canComm changed.</summary>
        public static void CheckAndSend(Vessel vessel)
        {
            if (vessel == null || vessel.vesselType != VesselType.DeployedScienceController || vessel.vesselSpawning) return;
            if (!LockSystem.LockQuery.UpdateLockBelongsToPlayer(vessel.id, SettingsSystem.CurrentSettings.PlayerName)) return;

            // (its own net: the caller's pass also checks every other craft's parts and nodes, which an error here must not stop)
            try { Check(vessel); }
            catch (Exception e)
            {
                if (Failed.Add(vessel.id)) LunaLog.LogError($"[LMP]: Breaking Ground: could not check {vessel.vesselName} ({vessel.id}): {e}");
            }
        }

        /// <summary>Craft whose check failed once (logged once each).</summary>
        private static readonly HashSet<Guid> Failed = new HashSet<Guid>();

        private static void Check(Vessel vessel)
        {
            var now = SavedCanComm(vessel);
            if (now == null) return;

            if (!Known.TryGetValue(vessel.id, out var known))
            {
                var copy = CopyCanComm(vessel.protoVessel);
                if (copy == null) { Known[vessel.id] = now.Value; return; }
                known = copy.Value;
            }

            Known[vessel.id] = now.Value;
            if (known == now.Value) return;

            LunaLog.Log($"Breaking Ground: sending {vessel.vesselName} ({vessel.id}) again: its control station's canComm is now {now.Value} " +
                        $"(the copy held {known}; {(now.Value ? "switched on and powered" : "off or unpowered")})");
            VesselProtoSystem.Singleton.MessageSender.SendVesselMessage(vessel, true, "Breaking Ground: station canComm changed");
        }

        public static void Clear()
        {
            Known.Clear();
            Failed.Clear();
        }
    }
}
