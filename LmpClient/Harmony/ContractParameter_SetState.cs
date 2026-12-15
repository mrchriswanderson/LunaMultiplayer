using Contracts;
using System;
using HarmonyLib;
using LmpClient.Systems.ShareContracts;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// FORK: R4-86 (r4) -- while a joining game still loads the vessels the server sent (ContractJoinHold), a goal is not
    /// failed or completed here: stock checks would judge it on an incomplete vessel list. A change received from another
    /// game (ShareContractsSystem.ApplyingReceivedChange) is never held.
    /// </summary>
    [HarmonyPatch(typeof(ContractParameter))]
    [HarmonyPatch("SetFailed")]
    public class ContractParameter_SetFailed
    {
        [HarmonyPrefix]
        private static bool PrefixSetFailed(ContractParameter __instance, out ParameterState __state)
        {
            __state = __instance != null ? __instance.State : ParameterState.Incomplete;   // FORK: R4-89 (r4)
            if (MainSystem.NetworkState < ClientState.Connected || __instance == null) return true;
            if (ShareContractsSystem.ApplyingReceivedChange) return true;
            if (__instance.State == ParameterState.Failed) return true;

            if (ContractJoinHold.Holding)
            {
                ContractJoinHold.LogHeld("goal failure", __instance.Root, __instance.Title);
                return false;
            }
            // FORK: R4-86 (r4) -- at any time: a vessel goal whose vessel is here is pointed at it again, not failed
            return !ContractJoinHold.KeepsLostVesselGoal(__instance);
        }

        /// <summary>FORK: R4-89 (r4) -- a goal that failed here for good is shared (ContractGoalShare).</summary>
        [HarmonyPostfix]
        private static void PostfixSetFailed(ContractParameter __instance, ParameterState __state)
        {
            if (__instance != null && __instance.State != __state) ContractGoalShare.GoalChanged(__instance);
        }
    }

    /// <summary>FORK: R4-86 (r4) -- see ContractParameter_SetFailed.</summary>
    [HarmonyPatch(typeof(ContractParameter))]
    [HarmonyPatch("SetComplete")]
    public class ContractParameter_SetComplete
    {
        [HarmonyPrefix]
        private static bool PrefixSetComplete(ContractParameter __instance, out ParameterState __state)
        {
            __state = __instance != null ? __instance.State : ParameterState.Incomplete;   // FORK: R4-89 (r4)
            if (MainSystem.NetworkState < ClientState.Connected || __instance == null) return true;
            if (ShareContractsSystem.ApplyingReceivedChange) return true;
            if (__instance.State == ParameterState.Complete) return true;
            if (!ContractJoinHold.Holding) return true;

            ContractJoinHold.LogHeld("goal completion", __instance.Root, __instance.Title);
            return false;
        }

        /// <summary>FORK: R4-89 (r4) -- a goal met here for good is shared (ContractGoalShare).</summary>
        [HarmonyPostfix]
        private static void PostfixSetComplete(ContractParameter __instance, ParameterState __state)
        {
            if (__instance != null && __instance.State != __state) ContractGoalShare.GoalChanged(__instance);
        }
    }

    /// <summary>FORK: R4-86 (r4) -- see ContractParameter_SetFailed: a contract is not failed here while the join is held.</summary>
    [HarmonyPatch(typeof(Contract))]
    [HarmonyPatch("Fail")]
    public class Contract_Fail
    {
        [HarmonyPrefix]
        private static bool PrefixFail(Contract __instance, ref bool __result)
        {
            if (MainSystem.NetworkState < ClientState.Connected || __instance == null) return true;
            if (ShareContractsSystem.ApplyingReceivedChange) return true;
            if (__instance.ContractState != Contract.State.Active) return true;

            if (ContractJoinHold.Holding)
            {
                ContractJoinHold.LogHeld("contract failure", __instance, __instance.Title);
                __result = false;
                return false;
            }
            if (!ContractJoinHold.KeepsLostVesselGoal(__instance)) return true;
            __result = false;
            return false;
        }
    }

    /// <summary>FORK: R4-86 (r4) -- see ContractParameter_SetFailed: a contract is not completed here while the join is held.</summary>
    [HarmonyPatch(typeof(Contract))]
    [HarmonyPatch("Complete")]
    public class Contract_Complete
    {
        [HarmonyPrefix]
        private static bool PrefixComplete(Contract __instance, ref bool __result)
        {
            if (MainSystem.NetworkState < ClientState.Connected || __instance == null) return true;
            if (ShareContractsSystem.ApplyingReceivedChange) return true;
            if (__instance.ContractState != Contract.State.Active) return true;
            if (!ContractJoinHold.Holding) return true;

            ContractJoinHold.LogHeld("contract completion", __instance, __instance.Title);
            __result = false;
            return false;
        }
    }

    /// <summary>
    /// FORK: R4-339 (r4) -- an offer the server holds is not withdrawn by this game while the join is held (ContractJoinHold):
    /// the contract lock holder's game withdrew a valid satellite offer in the first frame after its contracts loaded, while
    /// it still loaded the server's vessels, and shared the withdrawal, so any restart of that game could drop offers the
    /// players wanted. A withdrawal received from another game still applies; after the hold the game's checks run as before.
    /// </summary>
    [HarmonyPatch(typeof(Contract), "Withdraw", new Type[0])]
    public class Contract_Withdraw
    {
        [HarmonyPrefix]
        private static bool PrefixWithdraw(Contract __instance)
        {
            if (MainSystem.NetworkState < ClientState.Connected || __instance == null) return true;
            if (ShareContractsSystem.ApplyingReceivedChange) return true;
            if (__instance.ContractState != Contract.State.Offered) return true;
            if (!ShareContractsSystem.IsServerOffer(__instance)) return true;
            if (!ContractJoinHold.Holding) return true;

            ContractJoinHold.LogHeld("withdrawal of the offer", __instance, __instance.Title);
            return false;
        }
    }
}
//=====================================================================================\
// Fork Change Notes
//-------------------------------------------------------------------------------------/
// 2026-12-09 - R4-86 (r4): new file. Goals and contracts are not failed or completed while a joining game still loads
//   the server's vessels (ContractJoinHold); a vessel goal about to fail while its vessel is here is re-linked instead.
// 2026-12-09 - R4-89 (r4): postfixes on SetComplete and SetFailed hand a goal whose state changed here to
//   ContractGoalShare, which shares it when the change is final.
// 2026-12-15 - R4-339 (r4): Contract_Withdraw: an offer the server holds is not withdrawn here (by this game's own
//   checks) while the join is held.
//-------------------------------------------------------------------------------------/
