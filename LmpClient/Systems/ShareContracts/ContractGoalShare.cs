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
        /// FORK: R4-112 (r4) -- the two goal lists may differ in length: a survey point that "bounces" is met (paid) and
        /// stock adds a new goal for the contract's next point, so the game that met it has one goal more. A received list
        /// that extends this one (the same goals in order, more at the end) is taken whole (<see cref="AdoptLongerGoalList"/>);
        /// a received list shorter than this one sets only the goals both have, and this game keeps its extra ones.
        /// Returns how many goals were set (or added).
        /// </summary>
        public static int MergeFinalGoals(Contract local, Contract incoming)
        {
            if (ParameterStateField == null || local == null || incoming == null) return 0;
            try
            {
                var common = CommonTopGoals(local, incoming);
                if (common < 0)
                {
                    LunaLog.Log($"[ShareContracts]: Contract {incoming.ContractGuid}: its goals here differ from the ones received ({local.ParameterCount} here, {incoming.ParameterCount} received); no goal set");
                    return 0;
                }
                if (incoming.ParameterCount > local.ParameterCount)
                    return AdoptLongerGoalList(local, incoming, common);
                if (local.ParameterCount > incoming.ParameterCount)
                    LunaLog.Log($"[ShareContracts]: Contract {incoming.ContractGuid}: {local.ParameterCount} goals here, {incoming.ParameterCount} received: this game's longer list kept, the {common} goals both have merged");

                var mine = Flatten(local, common);
                var theirs = Flatten(incoming, common);
                var changed = new List<ContractParameter>();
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

        /// <summary>
        /// FORK: R4-112 (r4) -- how many top-level goals the two copies have in common: the first min(count) top-level goals
        /// must have the same tree (goal types, in order, all levels). -1 when they differ.
        /// </summary>
        private static int CommonTopGoals(Contract local, Contract incoming)
        {
            var n = Math.Min(local.ParameterCount, incoming.ParameterCount);
            for (var k = 0; k < n; k++)
            {
                var a = new List<ContractParameter>();
                var b = new List<ContractParameter>();
                FlattenInto(local.GetParameter(k), a);
                FlattenInto(incoming.GetParameter(k), b);
                if (a.Count != b.Count) return -1;
                for (var i = 0; i < a.Count; i++)
                    if (a[i] == null || b[i] == null || a[i].GetType() != b[i].GetType()) return -1;
            }
            return n;
        }

        /// <summary>FORK: R4-112 (r4) -- the first <paramref name="topGoals"/> top-level goals and all goals below them, in order.</summary>
        private static List<ContractParameter> Flatten(Contract contract, int topGoals)
        {
            var list = new List<ContractParameter>();
            for (var k = 0; k < topGoals && k < contract.ParameterCount; k++)
                FlattenInto(contract.GetParameter(k), list);
            return list;
        }

        private static void FlattenInto(ContractParameter goal, List<ContractParameter> list)
        {
            list.Add(goal);
            if (goal == null) return;
            for (var i = 0; i < goal.ParameterCount; i++)
                FlattenInto(goal.GetParameter(i), list);
        }

        /// <summary>
        /// FORK: R4-112 (r4) -- another game's copy has more goals than this one and the goals both have are the same: a
        /// survey point bounced there (stock met it, paid, and added a goal for the next point). Stock adds that goal only
        /// in the game that met the point, so this game cannot add it itself: the received contract replaces this game's
        /// copy, as upstream replaced contracts, with this game's own states on the goals both have where they count
        /// (a goal final here stays final, a goal stock checks again and again keeps this game's state); a goal final there
        /// and open here stays as received. The new copy is registered, its final goals disabled as stock does, and in a
        /// flight its open survey points set up (R4-88). No reward, no event. Returns how many goals were set or added.
        /// </summary>
        private static int AdoptLongerGoalList(Contract local, Contract incoming, int common)
        {
            var index = ContractSystem.Instance != null ? ContractSystem.Instance.Contracts.IndexOf(local) : -1;
            if (index < 0)
            {
                LunaLog.Log($"[ShareContracts]: Contract {incoming.ContractGuid}: {incoming.ParameterCount} goals received, {local.ParameterCount} here, but this game's copy is not in its list; nothing taken");
                return 0;
            }

            var mine = Flatten(local, common);
            var theirs = Flatten(incoming, common);
            var metThere = 0;
            var keptHere = 0;
            for (var i = 0; i < mine.Count; i++)
            {
                if (IsFinal(theirs[i]) && mine[i].State == ParameterState.Incomplete && FinalKind(mine[i]))
                {
                    metThere++;
                    continue;
                }
                if (mine[i].State == theirs[i].State) continue;
                ParameterStateField.SetValue(theirs[i], mine[i].State);
                keptHere++;
            }
            var added = incoming.ParameterCount - local.ParameterCount;

            try { local.Unregister(); }
            catch (Exception e) { LunaLog.Log($"[ShareContracts]: Contract {local.ContractGuid}: unregister before taking the longer goal list: {e.Message}"); }
            ContractSystem.Instance.Contracts[index] = incoming;
            incoming.Register();
            foreach (var goal in Flatten(incoming, incoming.ParameterCount))
            {
                if (goal != null && goal.Enabled && IsFinal(goal)) goal.Disable(false);   // as stock does after a final change
            }
            ShareContractsMessageHandler.SetUpSurveyPointsInFlight(incoming);

            LunaLog.Log($"[ShareContracts]: Contract {incoming.ContractGuid} ({incoming.Title}): {incoming.ParameterCount} goals received, {local.ParameterCount} here: " +
                        $"the received goal list taken ({added} new goal(s), e.g. a survey's next point; {metThere} goal(s) met there; {keptHere} kept as they are here)");

            if (metThere > 0 && LockSystem.LockQuery.ContractLockBelongsToPlayer(SettingsSystem.CurrentSettings.PlayerName))
            {
                PendingChecks.Add(incoming.ContractGuid);
                ScheduleFlush();
            }
            return metThere + added;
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
// 2026-12-10 - R4-112 (r4): goal lists of different length. A survey point that bounces is met and stock adds a goal for
//   the next point in the game that met it; the other games refused the longer list ("1 goals here, 2 received") and
//   kept the point open, so meeting it again paid again. A received list that extends this game's is taken whole
//   (AdoptLongerGoalList, with this game's final and re-checked goal states kept); a shorter one merges the goals both
//   have. Goals are compared per top-level goal tree (ParameterCount/GetParameter), not as one flat list.
//-------------------------------------------------------------------------------------/
