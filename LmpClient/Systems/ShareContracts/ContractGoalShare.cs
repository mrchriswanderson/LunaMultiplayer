using Contracts;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace LmpClient.Systems.ShareContracts
{
    /// <summary>
    /// FORK: R4-89 (r4) -- a goal of an active contract met in one game reached no other game and not the server
    /// (upstream sends no goal changes, issue #186: one game's goals would overwrite another's). The contract-lock
    /// holder's game sends its ContractSystem whole, with the goal still open there, so the server kept it open; the
    /// next join or reload opened it again in the game that met it, and meeting it again paid its reward again.
    ///
    /// Only a goal that stock itself treats as final is shared: Complete or Failed on a goal that stock disables after
    /// such a change (its disableOnStateChange is true, and no goal above it has it false). Goals that stock checks
    /// again and again (all of a satellite contract's: orbit, systems, parts, "maintain stability"; a part test's
    /// situation goals) are never shared: they must hold together in one game, stock checks that there, and the
    /// contract's completion is shared as before. A game that receives a final goal sets its own copy's state and
    /// disables it the way stock does (no reward, no event) and never opens a goal again. The contract-lock holder
    /// completes a contract whose goals are all met only through goals received from other games.
    /// </summary>
    public static class ContractGoalShare
    {
        private static readonly FieldInfo ParameterStateField =
            typeof(ContractParameter).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        /// <summary>Contracts with a goal met here that are sent at the next frame (one message per contract).</summary>
        private static readonly HashSet<Guid> PendingSends = new HashSet<Guid>();

        /// <summary>Contracts whose goals were set from another game's message: checked for completion at the next frame.</summary>
        private static readonly HashSet<Guid> PendingChecks = new HashSet<Guid>();

        private static bool _flushScheduled;

        /// <summary>Clears what is queued (the contract share stops: disconnect).</summary>
        public static void Reset()
        {
            PendingSends.Clear();
            PendingChecks.Clear();
        }

        /// <summary>
        /// True when stock disables this goal after it is completed or failed, and no goal above it is one that stock
        /// checks again and again: the goal's state is then final.
        /// </summary>
        public static bool FinalKind(ContractParameter parameter)
        {
            for (var p = parameter; p != null; p = p.Parent as ContractParameter)
            {
                if (!p.DisableOnStateChange) return false;
            }
            return true;
        }

        /// <summary>A goal whose state is final: Complete or Failed on a goal of the final kind.</summary>
        public static bool IsFinal(ContractParameter parameter)
        {
            return parameter != null &&
                   (parameter.State == ParameterState.Complete || parameter.State == ParameterState.Failed) &&
                   FinalKind(parameter);
        }

        /// <summary>
        /// Called after stock changed a goal's state in this game (Harmony postfix on SetComplete and SetFailed).
        /// A final goal of an active contract is sent with its contract at the next frame.
        /// </summary>
        public static void GoalChanged(ContractParameter parameter)
        {
            if (MainSystem.NetworkState < ClientState.Connected || parameter == null) return;
            if (ShareContractsSystem.ApplyingReceivedChange) return;
            if (ShareContractsSystem.Singleton == null || !ShareContractsSystem.Singleton.Enabled) return;

            var contract = parameter.Root;
            if (contract == null || contract is LmpUnavailableContract) return;
            if (contract.ContractState != Contract.State.Active) return;
            if (!IsFinal(parameter)) return;

            LunaLog.Log($"[ShareContracts]: Goal '{parameter.Title}' of {contract.ContractGuid} ({contract.Title}) is {parameter.State} here: sent to the server and the other games.");
            PendingSends.Add(contract.ContractGuid);
            ScheduleFlush();
        }

        /// <summary>
        /// Sets on this game's copy of an active contract the final goals another game sent: only goals still open here,
        /// matched in order (the two copies come from one contract; a different shape is left alone). No reward, no event.
        /// Returns how many goals were set.
        /// </summary>
        public static int MergeFinalGoals(Contract local, Contract incoming)
        {
            if (ParameterStateField == null || local == null || incoming == null) return 0;
            try
            {
                var mine = local.AllParameters.ToList();
                var theirs = incoming.AllParameters.ToList();
                if (mine.Count != theirs.Count)
                {
                    LunaLog.Log($"[ShareContracts]: Contract {incoming.ContractGuid}: {mine.Count} goals here, {theirs.Count} received; no goal set");
                    return 0;
                }

                var changed = new List<ContractParameter>();
                for (var i = 0; i < mine.Count; i++)
                {
                    if (mine[i] == null || theirs[i] == null || mine[i].GetType() != theirs[i].GetType())
                    {
                        LunaLog.Log($"[ShareContracts]: Contract {incoming.ContractGuid}: goal {i} differs from the one received; no goal set");
                        return 0;
                    }
                }

                for (var i = 0; i < mine.Count; i++)
                {
                    if (!IsFinal(theirs[i])) continue;
                    if (mine[i].State != ParameterState.Incomplete) continue;   // never opened again, never overwritten
                    if (!FinalKind(mine[i])) continue;

                    ParameterStateField.SetValue(mine[i], theirs[i].State);
                    if (mine[i].Enabled) mine[i].Disable(false);   // as stock does after a final change: no further checks
                    changed.Add(mine[i]);
                    LunaLog.Log($"[ShareContracts]: Goal '{mine[i].Title}' of {local.ContractGuid} ({local.Title}) set {theirs[i].State} as received from another game");
                }

                if (changed.Count > 0 && LockSystem.LockQuery.ContractLockBelongsToPlayer(SettingsSystem.CurrentSettings.PlayerName))
                {
                    PendingChecks.Add(local.ContractGuid);
                    ScheduleFlush();
                }
                return changed.Count;
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[ShareContracts]: Contract {incoming.ContractGuid}: setting received goals failed: {e.Message}");
                return 0;
            }
        }

        private static void ScheduleFlush()
        {
            if (_flushScheduled || HighLogic.fetch == null) return;
            _flushScheduled = true;
            HighLogic.fetch.StartCoroutine(Flush());
        }

        /// <summary>
        /// One frame later (after the message being applied, and its funds restore, has finished): sends the contracts
        /// with a goal met here, and lets stock judge, in the contract-lock holder's game, a contract whose goals were set
        /// from other games. While the contract share ignores events (a scene or scenario load) it waits, 30 s at most.
        /// </summary>
        private static IEnumerator Flush()
        {
            yield return null;
            var waitedUntil = DateTime.UtcNow.AddSeconds(30);
            while (ShareContractsSystem.Singleton != null && ShareContractsSystem.Singleton.IgnoreEvents && DateTime.UtcNow < waitedUntil)
                yield return null;
            _flushScheduled = false;

            if (MainSystem.NetworkState < ClientState.Connected || ContractSystem.Instance == null)
            {
                Reset();
                yield break;
            }

            foreach (var guid in PendingSends.ToArray())
            {
                var contract = ContractSystem.Instance.Contracts.Find(c => c != null && c.ContractGuid == guid);
                // A contract finished meanwhile was sent by its own event, with its goals (R4-45)
                if (contract == null || contract.ContractState != Contract.State.Active) continue;
                ShareContractsSystem.Singleton.MessageSender.SendContractMessage(contract);
            }
            PendingSends.Clear();

            foreach (var guid in PendingChecks.ToArray())
            {
                var contract = ContractSystem.Instance.Contracts.Find(c => c != null && c.ContractGuid == guid);
                if (contract == null || contract.ContractState != Contract.State.Active) continue;
                var met = contract.AllParameters.FirstOrDefault(p => p != null && p.State == ParameterState.Complete && p.Parent == (IContractParameterHost)contract);
                if (met == null) continue;
                // Stock's own check: completes the contract when every goal it needs is met (rewards and messages as usual)
                contract.ParameterStateUpdate(met);
                if (contract.ContractState != Contract.State.Active)
                    LunaLog.Log($"[ShareContracts]: Contract {guid} ({contract.Title}) {contract.ContractState} here: its last goals were met in other games");
            }
            PendingChecks.Clear();
        }
    }
}
//=====================================================================================\
// Fork Change Notes
//-------------------------------------------------------------------------------------/
// 2026-12-09 - R4-89 (r4): new file. A final goal (Complete or Failed on a goal stock disables after the change) of an
//   active contract is sent with its contract; a receiving game sets only such goals that are still open there, and
//   the contract-lock holder completes a contract whose goals were all met through received goals.
//-------------------------------------------------------------------------------------/
