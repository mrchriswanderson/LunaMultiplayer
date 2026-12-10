using Contracts;
using FinePrint.Contracts.Parameters;
using LmpClient.Systems.TimeSync;
using LmpClient.Systems.VesselProtoSys;
using LmpCommon.Enums;
using System;
using System.Collections.Generic;

namespace LmpClient.Systems.ShareContracts
{
    /// <summary>
    /// FORK: R4-86 (r4) -- a joining game loads the career's contracts before LunaMultiplayer has loaded every vessel the
    /// server sent (the vessels load a few per frame after the Space Center opens). A stock check that looks for its
    /// contract's vessel (SpecificVesselParameter: "Be in command of ...") then found nothing and failed the contract a
    /// moment later, when the vessel had already arrived, and the penalty was shared with every game. So from the join
    /// until every vessel the server sent has loaded (and nothing new for a few seconds), contract checks are held:
    /// active contracts are not updated and no contract or goal is failed or completed here. A vessel goal that lost its
    /// vessel while it loaded is pointed at it again when the hold ends. Changes received from other games still apply.
    /// </summary>
    public static class ContractJoinHold
    {
        /// <summary>Seconds with no vessel waiting to load before the hold ends.</summary>
        private const double QuietSeconds = 3;

        /// <summary>The hold ends after this many seconds in any case (a vessel that never loads must not stop contracts).</summary>
        private const double MaxHoldSeconds = 120;

        private static bool _armed;
        private static DateTime _startedAt;
        private static DateTime _quietSince;
        private static float _lastCheck;
        private static readonly HashSet<string> Logged = new HashSet<string>();

        /// <summary>Called when the contract share starts (the join reached Running in a career game).</summary>
        public static void Start()
        {
            _armed = true;
            _startedAt = DateTime.UtcNow;
            _quietSince = DateTime.MinValue;
            _lastCheck = 0;
            Logged.Clear();
            LunaLog.Log("[ShareContracts]: Contract checks held until every vessel the server sent has loaded (no contract is failed or completed here before that).");
        }

        /// <summary>Called when the contract share stops (disconnect).</summary>
        public static void Reset()
        {
            _armed = false;
            Logged.Clear();
        }

        /// <summary>
        /// True while the join's contract checks are held. Received changes (LMP applying another game's contract) are
        /// never held: callers check <see cref="ShareContractsSystem.ApplyingReceivedChange"/> first.
        /// </summary>
        public static bool Holding
        {
            get
            {
                if (!_armed) return false;
                if (MainSystem.NetworkState < ClientState.Connected)
                {
                    _armed = false;
                    return false;
                }

                // A few checks a second are enough; Contract.Update calls this for every active contract every frame.
                var now = UnityEngine.Time.realtimeSinceStartup;
                if (now - _lastCheck < 0.25f) return true;
                _lastCheck = now;

                CheckRelease();
                return _armed;
            }
        }

        /// <summary>
        /// Says once per contract and goal that a stock fail or complete was held (the caller then skips it).
        /// </summary>
        public static void LogHeld(string what, Contract contract, string title)
        {
            var key = what + "|" + (contract?.ContractGuid.ToString() ?? "?") + "|" + title;
            if (!Logged.Add(key)) return;
            LunaLog.Log($"[ShareContracts]: Held a {what} of '{title}' (contract {contract?.ContractGuid}): this game is still loading the vessels the server sent ({VesselsWaiting()} waiting).");
        }

        private static void CheckRelease()
        {
            var now = DateTime.UtcNow;
            var waiting = VesselsWaiting();

            if ((now - _startedAt).TotalSeconds >= MaxHoldSeconds)
            {
                Release($"after {MaxHoldSeconds:0} s with {waiting} vessel(s) still waiting to load");
                return;
            }

            var contractsLoaded = ShareContractsSystem.Singleton != null && ShareContractsSystem.Singleton.ContractsLoadedEventFired;
            if (MainSystem.NetworkState < ClientState.Running || HighLogic.LoadedScene < GameScenes.SPACECENTER ||
                !contractsLoaded || waiting > 0)
            {
                _quietSince = DateTime.MinValue;
                return;
            }

            if (_quietSince == DateTime.MinValue)
            {
                _quietSince = now;
                return;
            }

            if ((now - _quietSince).TotalSeconds >= QuietSeconds)
                Release($"after {(now - _startedAt).TotalSeconds:0.0} s: every vessel the server sent has loaded");
        }

        private static void Release(string why)
        {
            _armed = false;
            var relinked = RelinkVesselGoals();
            LaunchIdKeeper.Raise("join");   // FORK: R4-128 (r4)
            LunaLog.Log($"[ShareContracts]: Contract checks resumed {why}" +
                        (relinked > 0 ? $"; {relinked} vessel goal(s) pointed at their vessel again." : "."));
        }

        /// <summary>
        /// Vessels received from the server that are due (their game time reached) and not loaded yet. Protos of a later
        /// subspace are not counted: they load when this game's clock gets there.
        /// </summary>
        private static int VesselsWaiting()
        {
            var protoSystem = VesselProtoSystem.Singleton;
            if (protoSystem == null) return 0;

            var waiting = 0;
            var ut = TimeSyncSystem.UniversalTime;
            foreach (var keyVal in protoSystem.VesselProtos)
            {
                if (keyVal.Value.TryPeek(out var proto) && proto != null && proto.GameTime <= ut)
                    waiting++;
            }
            return waiting;
        }

        /// <summary>
        /// At any time in a server game: a vessel goal about to fail although its vessel is here (it lost the link while
        /// the vessel loaded) is pointed at the vessel again and kept. True: the caller skips the failure.
        /// </summary>
        public static bool KeepsLostVesselGoal(ContractParameter parameter)
        {
            if (!(parameter is SpecificVesselParameter goal)) return false;
            if (goal.targetVessel != null || goal.targetVesselID == Guid.Empty) return false;
            var vessel = FlightGlobals.FindVessel(goal.targetVesselID);
            if (vessel == null) return false;

            goal.targetVessel = vessel;
            LunaLog.Log($"[ShareContracts]: Goal '{goal.Title}' (contract {goal.Root?.ContractGuid}) was about to fail for a missing vessel, but {vessel.vesselName} ({goal.targetVesselID}) is here: pointed at it again, not failed.");
            return true;
        }

        /// <summary>The same for a whole contract about to fail: true when one of its vessel goals was kept that way.</summary>
        public static bool KeepsLostVesselGoal(Contract contract)
        {
            if (contract == null) return false;
            var kept = false;
            foreach (var parameter in contract.AllParameters)
                kept |= KeepsLostVesselGoal(parameter);
            return kept;
        }

        /// <summary>
        /// A "Be in command of" goal (SpecificVesselParameter) whose vessel was missing when the contracts loaded keeps no
        /// vessel; point it at the vessel that is here now, so its next check finds it.
        /// </summary>
        private static int RelinkVesselGoals()
        {
            var relinked = 0;
            try
            {
                var cs = ContractSystem.Instance;
                if (cs == null) return 0;
                foreach (var contract in cs.Contracts)
                {
                    if (contract == null || contract.ContractState != Contract.State.Active) continue;
                    foreach (var parameter in contract.AllParameters)
                    {
                        if (!(parameter is SpecificVesselParameter goal)) continue;
                        if (goal.targetVessel != null || goal.targetVesselID == Guid.Empty) continue;
                        var vessel = FlightGlobals.FindVessel(goal.targetVesselID);
                        if (vessel == null) continue;
                        goal.targetVessel = vessel;
                        relinked++;
                        LunaLog.Log($"[ShareContracts]: Goal '{goal.Title}' (contract {contract.ContractGuid}) pointed at its vessel {vessel.vesselName} ({goal.targetVesselID}) again after the join.");
                    }
                }
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[ShareContracts]: Could not check the vessel goals after the join: {e.Message}");
            }
            return relinked;
        }
    }
}
//=====================================================================================\
// Fork Change Notes
//-------------------------------------------------------------------------------------/
// 2026-12-09 - R4-86 (r4): new file. The join holds contract checks until every vessel the server sent has loaded.
//   Bug: a career game rejoining a server failed an active "reposition the satellite" contract (its goal "Be in
//   command of <vessel>") a moment after the join, before its own vessel list was complete; the penalty went to
//   every game. Harmony: Contract_Update.cs (active contracts not updated while held), ContractParameter_SetState.cs
//   (no goal or contract failed or completed while held). Started and reset by ShareContractsSystem.
//-------------------------------------------------------------------------------------/
