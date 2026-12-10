using Contracts;
using LmpCommon.Enums;
using System;
using System.Collections.Generic;
using System.Reflection;

namespace LmpClient.Systems.ShareContracts
{
    /// <summary>
    /// FORK: R4-128 (r4) -- KSP numbers each launch (Game.launchID, stamped on every part of the new craft). A contract that
    /// wants a new craft (a "VesselSystemsParameter" goal, as in a satellite contract) stores the number when it is accepted
    /// and later counts only parts with that number or a higher one. LunaMultiplayer never shares or keeps the counter: each
    /// join starts it at 1 again, and each game counts on its own. So a craft launched after a rejoin, or in a game other than
    /// the one that accepted the contract, carried a lower number than the contract stored and its goal never completed
    /// (the contract could not pay). This keeps the counter above every launch number this game knows of, its crafts' parts
    /// and its contracts' stored numbers: after the join, when a contract change arrives or is accepted here, and every
    /// two seconds (received crafts).
    /// </summary>
    public static class LaunchIdKeeper
    {
        private static readonly Dictionary<Type, FieldInfo> LaunchIdFields = new Dictionary<Type, FieldInfo>();

        /// <summary>The counter now, the highest launch number on a part of any craft, the highest one a contract stored.</summary>
        public static void Read(out uint now, out uint maxPart, out uint maxContract)
        {
            now = HighLogic.CurrentGame != null ? HighLogic.CurrentGame.launchID : 0;
            maxPart = MaxPartLaunchId();
            maxContract = MaxContractLaunchId();
        }

        /// <summary>Raise the counter to one more than every launch number known here, if it is lower; says so in the log.</summary>
        public static void Raise(string why)
        {
            try
            {
                if (HighLogic.CurrentGame == null || MainSystem.NetworkState < ClientState.Running) return;
                Read(out var now, out var maxPart, out var maxContract);
                var wanted = Math.Max(maxPart, maxContract) + 1;
                if (now >= wanted) return;
                HighLogic.CurrentGame.launchID = wanted;
                LunaLog.Log($"[ShareContracts]: Launch counter raised from {now} to {wanted} ({why}): the highest launch number on a craft's part is {maxPart}, " +
                            $"the highest a contract stored is {maxContract}, so a craft launched next counts for a contract that wants a new craft.");
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[ShareContracts]: Could not check the launch counter ({why}): {e.Message}");
            }
        }

        /// <summary>The routine: every two seconds in a career game.</summary>
        public static void Check() => Raise("check");

        private static uint MaxPartLaunchId()
        {
            uint max = 0;
            if (FlightGlobals.Vessels != null)
            {
                foreach (var vessel in FlightGlobals.Vessels)
                {
                    if (vessel == null) continue;
                    if (vessel.loaded && vessel.parts != null)
                    {
                        foreach (var part in vessel.parts)
                            if (part != null && part.launchID > max) max = part.launchID;
                    }
                    else if (vessel.protoVessel?.protoPartSnapshots != null)
                    {
                        foreach (var snapshot in vessel.protoVessel.protoPartSnapshots)
                            if (snapshot != null && snapshot.launchID > max) max = snapshot.launchID;
                    }
                }
            }
            var protoVessels = HighLogic.CurrentGame?.flightState?.protoVessels;
            if (protoVessels != null)
            {
                foreach (var protoVessel in protoVessels)
                {
                    if (protoVessel?.protoPartSnapshots == null) continue;
                    foreach (var snapshot in protoVessel.protoPartSnapshots)
                        if (snapshot != null && snapshot.launchID > max) max = snapshot.launchID;
                }
            }
            return max;
        }

        /// <summary>The highest launch number stored by a goal of an offered or active contract (any goal with a launchID field).</summary>
        private static uint MaxContractLaunchId()
        {
            uint max = 0;
            var contractSystem = ContractSystem.Instance;
            if (contractSystem?.Contracts == null) return 0;
            foreach (var contract in contractSystem.Contracts)
            {
                if (contract == null || (contract.ContractState != Contract.State.Active && contract.ContractState != Contract.State.Offered)) continue;
                foreach (var parameter in contract.AllParameters)
                {
                    if (parameter == null) continue;
                    var field = LaunchIdField(parameter.GetType());
                    if (field == null) continue;
                    var value = field.GetValue(parameter);
                    if (value == null) continue;
                    try
                    {
                        var number = Convert.ToUInt64(value);
                        if (number > max && number < uint.MaxValue) max = (uint)number;
                    }
                    catch (Exception)
                    {
                        // (a field of that name holding something other than a number: not a launch number)
                    }
                }
            }
            return max;
        }

        private static FieldInfo LaunchIdField(Type type)
        {
            if (LaunchIdFields.TryGetValue(type, out var known)) return known;
            FieldInfo found = null;
            for (var t = type; t != null && found == null; t = t.BaseType)
                found = t.GetField("launchID", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            LaunchIdFields[type] = found;
            return found;
        }
    }
}
//=====================================================================================\
// Fork Change Notes
//-------------------------------------------------------------------------------------/
// 2026-12-10 - R4-128 (r4): new file. The launch counter kept above every launch number this game knows of.
//   Bug: a satellite contract's "new craft" goal stayed Incomplete for a craft launched after a rejoin (counter back
//   at 1, contract stored 2) or launched in another game than the one that accepted it (stored 5, counter 2), and the
//   contract never paid. Called by ShareContractsSystem (routine), ContractJoinHold.Release, ShareContractsEvents
//   (accepted here) and ShareContractsMessageHandler (contract changes received).
//-------------------------------------------------------------------------------------/
