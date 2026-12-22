using Contracts;
using HarmonyLib;
using LmpClient.Systems.Lock;
using LmpClient.Systems.ShareContracts;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// FORK: lmp-cs15 (13) -- N28: on a game that does not hold the Contract lock, an offered contract's state is changed
    /// only by the holder's messages. Stock Contract.Update expires an offer (OfferExpired) when its time is up or when
    /// MeetRequirements() fails; on a non-holder that ran on state received out of order (a PartTest arriving before the
    /// FirstLaunch it requires) and removed offers the holder and the server still had, with no line in the log.
    /// </summary>
    [HarmonyPatch(typeof(Contract))]
    [HarmonyPatch("Update")]
    public class Contract_Update
    {
        private static bool _logged;

        [HarmonyPrefix]
        private static bool PrefixUpdate(Contract __instance)
        {
            // FORK: R4-86 (r4) -- an active contract is not checked while a joining game still loads the server's vessels
            if (__instance != null && __instance.ContractState == Contract.State.Active && ContractJoinHold.Holding) return false;
            // FORK: R4-339 (r4) -- nor an offer the server holds (its expiry and requirement checks wait for the vessels too)
            if (__instance != null && __instance.ContractState == Contract.State.Offered && ShareContractsSystem.IsServerOffer(__instance) && ContractJoinHold.Holding) return false;

            if (MainSystem.NetworkState < ClientState.Running) return true;
            if (__instance == null || __instance.ContractState != Contract.State.Offered) return true;
            if (!LockSystem.LockQuery.ContractLockExists()) return true;
            if (LockSystem.LockQuery.ContractLockBelongsToPlayer(SettingsSystem.CurrentSettings.PlayerName)) return true;

            if (!_logged)
            {
                _logged = true;
                LunaLog.Log("[ShareContracts]: This game does not hold the contract lock: offered contracts here change only by the holder's messages (stock expiry and requirement checks skipped for offers).");
            }
            return false;
        }
    }
}
//=====================================================================================\
// Fork Change Notes: see LmpClient/Systems/ShareContracts/ShareContractsMessageHandler.cs, lmp-cs15 (13).
// 2026-12-09 - R4-86 (r4): active contracts are not updated while the join's contract checks are held (ContractJoinHold).
// 2026-12-15 - R4-339 (r4): nor offers the server holds (a lock holder's restart withdrew one in its first frame).
//-------------------------------------------------------------------------------------/
