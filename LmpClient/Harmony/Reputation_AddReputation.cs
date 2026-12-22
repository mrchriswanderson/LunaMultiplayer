using HarmonyLib;
using LmpClient.Systems.ShareContracts;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// FORK: R4-34, R4-35 (r4) -- while LMP applies a contract change received from another game (Accept, Complete ...),
    /// KSP's own advance, reward or penalty for it is not paid here: the game that made the change pays it and shares the
    /// new totals. Before, it was paid and then put back (zero-net "reason: None" pairs; at the lock holder the advance
    /// showed twice, once from the shared funds and once from the local Accept). ShareContractsSystem.SkipsReward.
    /// </summary>
    [HarmonyPatch(typeof(Reputation))]
    [HarmonyPatch("AddReputation")]
    public class Reputation_AddReputation
    {
        [HarmonyPrefix]
        private static bool PrefixAddReputation(float r, TransactionReasons reason, ref float __result)
        {
            if (!ShareContractsSystem.SkipsReward(reason, "Reputation", r)) return true;
            __result = 0f;
            return false;
        }
    }
}
