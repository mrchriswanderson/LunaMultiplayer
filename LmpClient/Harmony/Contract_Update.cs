using Contracts;
using HarmonyLib;
using LmpClient.Systems.Lock;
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
//-------------------------------------------------------------------------------------/
