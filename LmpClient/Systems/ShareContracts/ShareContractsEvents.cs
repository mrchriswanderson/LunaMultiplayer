using Contracts;
using Contracts.Templates;
using LmpClient.Base;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;
using LmpCommon.Enums;
using LmpCommon.Locks;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LmpClient.Systems.ShareContracts
{
    public class ShareContractsEvents : SubSystem<ShareContractsSystem>
    {
        /// <summary>
        /// If we get the contract lock then generate contracts
        /// </summary>
        public void LockAcquire(LockDefinition lockDefinition)
        {
            if (lockDefinition.Type == LockType.Contract && lockDefinition.PlayerName == SettingsSystem.CurrentSettings.PlayerName)
            {
                ContractSystem.generateContractIterations = ShareContractsSystem.Singleton.DefaultContractGenerateIterations;
            }
        }

        /// <summary>
        /// Try to get contract lock
        /// </summary>
        public void LockReleased(LockDefinition lockDefinition)
        {
            if (lockDefinition.Type == LockType.Contract)
            {
                System.TryGetContractLock();
            }
        }

        /// <summary>
        /// Try to get contract lock when loading a level
        /// </summary>
        public void LevelLoaded(GameScenes data)
        {
            System.TryGetContractLock();
            // StopIgnoringEvents is deferred to ContractsLoaded() so the guard covers the full
            // ContractSystem.OnLoad() window. onContractsLoaded fires after OnLoad completes,
            // while onLevelWasLoadedGUIReady can fire up to ~100ms before contracts finish loading.
        }

        #region EventHandlers

        public void ContractAccepted(Contract contract)
        {
            if (System.IgnoreEvents) return;

            System.MessageSender.SendContractMessage(contract);
            LunaLog.Log($"Contract accepted: {contract.ContractGuid}");
            LaunchIdKeeper.Raise("contract accepted here");   // FORK: R4-128 (r4)
        }

        public void ContractCancelled(Contract contract)
        {
            if (System.IgnoreEvents) return;

            System.MessageSender.SendContractMessage(contract);
            LunaLog.Log($"Contract cancelled: {contract.ContractGuid}");
        }

        public void ContractCompleted(Contract contract)
        {
            if (System.IgnoreEvents) return;

            System.MessageSender.SendContractMessage(contract);
            LunaLog.Log($"Contract completed: {contract.ContractGuid}");
        }

        public void ContractsListChanged()
        {
            var cs = ContractSystem.Instance;
            if (cs != null)
            {
                var offered  = cs.Contracts.Count(c => c.ContractState == Contract.State.Offered);
                var active   = cs.Contracts.Count(c => c.ContractState == Contract.State.Active);
                var finished = cs.ContractsFinished.Count;
                LunaLog.Log($"[ShareContracts]: Contract list changed — {offered} Offered, {active} Active, {finished} Finished in ContractsFinished.");
            }
            else
            {
                LunaLog.Log("[ShareContracts]: Contract list changed (ContractSystem not available).");
            }
        }

        public void ContractsLoaded()
        {
            LunaLog.Log("Contracts loaded.");
            // Tell the Harmony postfix that onContractsLoaded fired normally so it does not
            // fire it a second time.
            System.ContractsLoadedEventFired = true;

            // Snapshot the server-offered Contract objects NOW, before StopIgnoringEvents() and
            // before any other onContractsLoaded listener (e.g. ContractConfigurator) runs and
            // potentially removes them.  The snapshot is passed to PostLoadContractCheck so it can
            // detect and restore missing contracts in the first frame after load.
            var serverOfferedSnapshot = SnapshotServerOfferedContracts();

            // Safe point to stop ignoring events: ContractSystem.OnLoad() has fully completed.
            // ContractOffered from new contract generation cannot fire until LockAcquire sets
            // generateContractIterations back to the default, which always happens after
            // LevelLoaded/TryGetContractLock. So there is no race between this and LockAcquire.
            System.StopIgnoringEvents();
            LogContractStateBreakdown();
            ReconcileFinishedContracts();
            CreateUnavailableContractStubs();
            LogContractPreLoaderState();
            LogMissionControlTally();
            HighLogic.fetch.StartCoroutine(PostLoadContractCheck(serverOfferedSnapshot));
        }

        /// <summary>
        /// Takes a snapshot of every Contract object whose GUID is in the server's Offered set,
        /// capturing them while they are definitely present (before any post-load listener can
        /// remove them).  The snapshot is used by <see cref="PostLoadContractCheck"/> to detect
        /// and restore contracts silently removed between <c>onContractsLoaded</c> and the first
        /// Unity Update frame.
        /// </summary>
        private List<Contract> SnapshotServerOfferedContracts()
        {
            var cs = ContractSystem.Instance;
            if (cs == null) return new List<Contract>();

            var serverGuids = System.ServerOfferedContractGuids;
            if (serverGuids == null || serverGuids.Count == 0) return new List<Contract>();

            var snapshot = new List<Contract>();
            foreach (var c in cs.Contracts)
            {
                if (c != null && serverGuids.Contains(c.ContractGuid.ToString()))
                    snapshot.Add(c);
            }

            LunaLog.Log($"[ShareContracts]: Snapshotted {snapshot.Count} server-offered contract object(s) for post-load restoration guard.");
            return snapshot;
        }

        /// <summary>
        /// Logs the Offered contract count once per frame for 5 frames after ContractsLoaded(),
        /// then at 1 s and 3 s, to pinpoint exactly when (and therefore which system) removes
        /// contracts that are present at the end of our onContractsLoaded handler.
        ///
        /// At frame +1 it also runs a restoration pass: any contract from
        /// <paramref name="serverOfferedSnapshot"/> that is no longer present in
        /// <c>ContractSystem.Instance.Contracts</c> is re-added with <c>IgnoreEvents</c>
        /// temporarily enabled so the <c>ContractOffered</c> lock-guard cannot withdraw it again.
        /// </summary>
        private System.Collections.IEnumerator PostLoadContractCheck(List<Contract> serverOfferedSnapshot)
        {
            var cs = ContractSystem.Instance;
            if (cs == null) yield break;

            for (int i = 1; i <= 5; i++)
            {
                yield return null;
                var offered = cs.Contracts.Count(c => c.ContractState == Contract.State.Offered);
                LunaLog.Log($"[ShareContracts]: Post-load check frame +{i} — {offered} Offered contracts.");

                if (i == 1 && serverOfferedSnapshot != null && serverOfferedSnapshot.Count > 0)
                {
                    RestoreMissingServerOfferedContracts(cs, serverOfferedSnapshot);
                    // Re-count after restoration so subsequent frames reflect the corrected state.
                    offered = cs.Contracts.Count(c => c.ContractState == Contract.State.Offered);
                    LunaLog.Log($"[ShareContracts]: Post-load check frame +{i} after restoration — {offered} Offered contracts.");
                }

                if (offered == 0) yield break;
            }

            yield return new UnityEngine.WaitForSecondsRealtime(1f);
            {
                var offered = cs.Contracts.Count(c => c.ContractState == Contract.State.Offered);
                LunaLog.Log($"[ShareContracts]: Post-load check +1 s — {offered} Offered contracts.");
            }

            yield return new UnityEngine.WaitForSecondsRealtime(2f);
            {
                var offered = cs.Contracts.Count(c => c.ContractState == Contract.State.Offered);
                LunaLog.Log($"[ShareContracts]: Post-load check +3 s — {offered} Offered contracts.");
            }
        }

        /// <summary>
        /// Restores server-offered contracts that were silently removed from
        /// <c>ContractSystem.Instance.Contracts</c> between <c>onContractsLoaded</c> and the
        /// first Unity Update frame.
        ///
        /// For each snapshotted contract that is no longer in <c>Contracts</c>:
        /// <list type="bullet">
        ///   <item>Searches <c>ContractsFinished</c> first — if found there the contract was
        ///         legitimately completed/failed and no restoration is needed.</item>
        ///   <item>Otherwise re-adds the original Contract object to <c>Contracts</c> with
        ///         <c>IgnoreEvents = true</c> so the <c>ContractOffered</c> lock-guard cannot
        ///         withdraw it immediately.</item>
        /// </list>
        /// </summary>
        private void RestoreMissingServerOfferedContracts(ContractSystem cs, List<Contract> serverOfferedSnapshot)
        {
            // Build a set of GUIDs currently in Contracts (any state) for fast lookup.
            var presentInContracts = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in cs.Contracts)
            {
                if (c != null) presentInContracts.Add(c.ContractGuid.ToString());
            }

            var restored = 0;
            foreach (var contract in serverOfferedSnapshot)
            {
                var guid = contract.ContractGuid.ToString();

                if (presentInContracts.Contains(guid))
                    continue; // still present — nothing to do

                // Check ContractsFinished: if the contract ended up there it completed/failed
                // legitimately (e.g. ExplorationContract auto-completed because the milestone
                // was already achieved in ProgressTracking). Log it and skip.
                var inFinished = false;
                foreach (var fc in cs.ContractsFinished)
                {
                    if (fc != null && fc.ContractGuid.ToString().Equals(guid, StringComparison.OrdinalIgnoreCase))
                    {
                        inFinished = true;
                        LunaLog.Log($"[ShareContracts]: Contract {guid} ({contract.GetType().Name}) is in ContractsFinished " +
                                    $"(state: {fc.ContractState}) — this is correct, not restoring.");
                        break;
                    }
                }

                if (inFinished) continue;

                // The contract was removed from Contracts and is NOT in ContractsFinished —
                // it was silently discarded (e.g. by a slot-limit enforcement mechanism or a
                // WithdrawAndRemoveContract call from a ContractOffered race). Re-add it.
                LunaLog.LogWarning($"[ShareContracts]: Contract {guid} ({contract.GetType().Name}, " +
                                   $"state: {contract.ContractState}) was silently removed from " +
                                   $"ContractSystem.Contracts after load. Restoring.");

                System.StartIgnoringEvents();
                try
                {
                    cs.Contracts.Add(contract);
                    restored++;
                }
                finally
                {
                    System.StopIgnoringEvents();
                }
            }

            if (restored > 0)
            {
                LunaLog.Log($"[ShareContracts]: Restored {restored} silently-removed server Offered contract(s).");
                GameEvents.Contract.onContractsListChanged.Fire();
            }
        }

        /// <summary>
        /// Logs a single summary line showing how many contracts are in each Mission Control tab
        /// (Available = Offered, Active, Archived = ContractsFinished) after the full load and
        /// reconciliation pass has completed, along with how many were dropped due to missing
        /// installed parts or planetary bodies.
        /// </summary>
        private void LogMissionControlTally()
        {
            if (ContractSystem.Instance == null) return;

            var available = 0;
            var active = 0;

            foreach (var c in ContractSystem.Instance.Contracts)
            {
                if (c == null) continue;
                switch (c.ContractState)
                {
                    case Contract.State.Offered: available++; break;
                    case Contract.State.Active:  active++;    break;
                }
            }

            var archived     = ContractSystem.Instance.ContractsFinished.Count;
            var droppedParts = System.LastDroppedMissingPartCount;
            var droppedBodies = System.LastDroppedMissingBodyCount;

            LunaLog.Log($"[LMP]: [ContractSystem] Updated Mission Control, {available} Available, {active} Active, {archived} Archived" +
                        $" ({droppedParts} dropped missing part, {droppedBodies} dropped missing body)");
        }

        /// <summary>
        /// Logs a breakdown of how many contracts are currently in ContractSystem.Instance
        /// split by state, to aid in diagnosing sync issues after load.
        /// </summary>
        private static void LogContractStateBreakdown()
        {
            if (ContractSystem.Instance == null) return;

            var offered = 0;
            var active = 0;
            var finished = 0;
            var other = 0;

            foreach (var c in ContractSystem.Instance.Contracts)
            {
                if (c == null) continue;
                switch (c.ContractState)
                {
                    case Contract.State.Offered:    offered++;  break;
                    case Contract.State.Active:     active++;   break;
                    case Contract.State.Completed:
                    case Contract.State.Failed:
                    case Contract.State.Cancelled:
                    case Contract.State.Withdrawn:
                    case Contract.State.DeadlineExpired:
                        finished++;
                        break;
                    default:
                        other++;
                        break;
                }
            }

            LunaLog.Log($"[ShareContracts]: ContractsLoaded state — " +
                        $"Contracts list: {offered} Offered, {active} Active, {finished} Finished-in-wrong-list, {other} Other | " +
                        $"ContractsFinished list: {ContractSystem.Instance.ContractsFinished.Count}");
        }

        /// <summary>
        /// The server persists Completed/Failed/Cancelled contracts in the CONTRACTS section
        /// until a client update triggers the server-side migrator. KSP's ContractSystem.OnLoad
        /// puts every entry from CONTRACTS into ContractSystem.Contracts regardless of state,
        /// so those finished contracts never reach ContractSystem.ContractsFinished and remain
        /// invisible in the Archive tab.
        ///
        /// This method detects the mismatch and moves every finished contract from Contracts to
        /// ContractsFinished so the Archive tab shows them immediately on connect.
        /// </summary>
        private static void ReconcileFinishedContracts()
        {
            if (ContractSystem.Instance == null) return;

            var toMove = new System.Collections.Generic.List<Contract>();
            foreach (var c in ContractSystem.Instance.Contracts)
            {
                if (c == null || c is LmpUnavailableContract) continue;
                if (c.IsFinished())
                    toMove.Add(c);
            }

            if (toMove.Count == 0) return;

            foreach (var c in toMove)
            {
                ContractSystem.Instance.Contracts.Remove(c);
                ContractSystem.Instance.ContractsFinished.Add(c);
                LunaLog.Log($"[ShareContracts]: Moved finished contract {c.ContractGuid} ({c.GetType().Name}, " +
                            $"state: {c.ContractState}) from Contracts to ContractsFinished.");
            }

            LunaLog.Log($"[ShareContracts]: Reconciled {toMove.Count} finished contract(s) into the Archive list.");
        }

        /// <summary>
        /// After the ContractSystem finishes loading from the server snapshot, compares the set of
        /// contracts that actually loaded against the set that were expected. For each Offered
        /// contract that is absent — dropped by ContractConfigurator due to a missing mod type, or
        /// stripped pre-load due to a missing part — an <see cref="LmpUnavailableContract"/> stub
        /// is added to <see cref="ContractSystem.Instance"/> so the player can see which server
        /// contracts they cannot take on their client.
        /// </summary>
        private void CreateUnavailableContractStubs()
        {
            if (!System.Enabled) return;
            if (ContractSystem.Instance == null) return;

            var pending = System.PendingUnavailableContracts;
            if (pending.Count == 0) return;

            // Map GUID → contract object so we can inspect broken shells, not just presence.
            var loadedContracts = new Dictionary<string, Contract>();
            foreach (var contract in ContractSystem.Instance.Contracts)
            {
                if (contract != null && !(contract is LmpUnavailableContract))
                    loadedContracts[contract.ContractGuid.ToString()] = contract;
            }

            var stubsCreated = 0;
            foreach (var kvp in pending)
            {
                var guid = kvp.Key;
                loadedContracts.TryGetValue(guid, out var loaded);

                bool needsStub;
                // FORK: lmp-cs15 (19) -- N40: an offer that loaded and was then finished (a hidden-part PartTest loads
                //   Withdrawn: N39) is in ContractsFinished, not missing: no stub
                if (loaded == null && ContractSystem.Instance.ContractsFinished.Exists(c => c != null && c.ContractGuid.ToString() == guid))
                {
                    needsStub = false;
                }
                else if (loaded == null)
                {
                    // Contract was stripped pre-load or completely failed to produce an object.
                    needsStub = true;
                }
                else if (loaded.ParameterCount == 0)
                {
                    // Contract loaded as a parameterless shell — ContractConfigurator could not
                    // find the contract type (missing mod). CC's MeetRequirements() returns false
                    // for these, making them silently invisible. Replace with an informative stub.
                    ContractSystem.Instance.Contracts.Remove(loaded);
                    needsStub = true;
                }
                else
                {
                    needsStub = false;
                }

                if (!needsStub) continue;

                try
                {
                    var stub = BuildUnavailableContractStub(guid, kvp.Value.TypeName, kvp.Value.MissingAsset);
                    if (stub != null)
                    {
                        ContractSystem.Instance.Contracts.Add(stub);
                        stubsCreated++;
                        LunaLog.Log($"[ShareContracts]: Created unavailability stub for {guid} (type: {kvp.Value.TypeName}" +
                                    (kvp.Value.MissingAsset != null ? $", missing part: {kvp.Value.MissingAsset}" : string.Empty) + ").");
                    }
                }
                catch (Exception e)
                {
                    LunaLog.LogError($"[ShareContracts]: Failed to create unavailability stub for {guid}: {e.Message}");
                }
            }

            pending.Clear();

            if (stubsCreated > 0)
            {
                LunaLog.Log($"[ShareContracts]: {stubsCreated} unavailability stub(s) added to the Available contracts list.");
                GameEvents.Contract.onContractsListChanged.Fire();
            }
        }

        private static LmpUnavailableContract BuildUnavailableContractStub(string guid, string typeName, string missingAsset)
        {
            var node = new ConfigNode();
            node.AddValue("guid", guid);
            node.AddValue("prestige", "Trivial");
            node.AddValue("seed", "0");
            node.AddValue("state", "Offered");
            node.AddValue("viewed", "Unseen");
            node.AddValue("deadlineType", "None");
            node.AddValue("expiryType", "None");
            node.AddValue("ignoresWeight", "True");
            node.AddValue("values", "0,0,0,0,0,0,0,0,0,0,0,0");
            // FORK: lmp-cs15 (19) -- N40: stock Contract.Load refuses a node without an agent ("Contract config is
            //   invalid", null): the stub was never made
            var agent = Contracts.Agents.AgentList.Instance?.Agencies?.FirstOrDefault();
            if (agent != null) node.AddValue("agent", agent.Name);
            node.AddValue(LmpUnavailableContract.OriginalTypeKey, typeName);
            if (missingAsset != null)
                node.AddValue(LmpUnavailableContract.MissingAssetKey, missingAsset);

            return Contract.Load(new LmpUnavailableContract(), node) as LmpUnavailableContract;
        }

        /// <summary>
        /// Reads ContractPreLoader's post-load state for diagnostics.
        /// </summary>
        private static void LogContractPreLoaderState()
        {
            try
            {
                var preLoader = ScenarioRunner.GetLoadedModules()
                    .FirstOrDefault(m => m.GetType().Name == "ContractPreLoader");

                if (preLoader == null)
                {
                    LunaLog.LogWarning("[ContractPreLoader]: ScenarioModule not found in loaded modules — cannot verify injection.");
                    return;
                }

                var node = new ConfigNode();
                preLoader.Save(node);
                LunaLog.Log($"[ContractPreLoader]: Post-load state (type={preLoader.GetType().Name}): {node}");
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[ContractPreLoader]: Error reading post-load state: {e.Message}");
            }
        }

        public void ContractDeclined(Contract contract)
        {
            if (System.IgnoreEvents) return;

            System.MessageSender.SendContractMessage(contract);
            LunaLog.Log($"Contract declined: {contract.ContractGuid}");
        }

        public void ContractFailed(Contract contract)
        {
            if (System.IgnoreEvents) return;

            System.MessageSender.SendContractMessage(contract);
            LunaLog.Log($"Contract failed: {contract.ContractGuid}");
        }

        public void ContractFinished(Contract contract)
        {
            // KSP fires onFinished on EVERY transition into a terminal state, but it
            // does not expose dedicated onWithdrawn / onDeadlineExpired events. The
            // sibling handlers (Accepted/Cancelled/Completed/Declined/Failed) already
            // call SendContractMessage for the transitions that DO have dedicated
            // events, so we only need to act here for the terminal states with no
            // dedicated event of their own. Without this, an Offered contract whose
            // offer-expiry passes (Withdrawn) silently disappears on the local client
            // and the server keeps storing it as state = Offered, so reconnecting
            // players see a phantom Available contract that vanishes from their UI
            // the moment their UT crosses the stale expiry. Same story for
            // DeadlineExpired on Active contracts (the contract's post-acceptance
            // deadline elapses without onFailed firing).
            if (System.IgnoreEvents) return;

            // FORK: R4-11 (r4) -- stock Contract.Update ends an offer as OfferExpired, not Withdrawn, both when its time is
            //   up and when MeetRequirements() fails (an exploration offer once its world first is done). Only the lock
            //   holder runs that for offers (Harmony/Contract_Update.cs), so it is sent: the server and the others had
            //   kept the offer.
            if (contract.ContractState != Contract.State.Withdrawn &&
                contract.ContractState != Contract.State.DeadlineExpired &&
                contract.ContractState != Contract.State.OfferExpired)
                return;

            System.MessageSender.SendContractMessage(contract);
            LunaLog.Log($"Contract finished ({contract.ContractState}): {contract.ContractGuid}");
        }

        public void ContractOffered(Contract contract)
        {
            // LmpUnavailableContract stubs are injected by LMP itself — never touch them here.
            if (contract is LmpUnavailableContract) return;

            // Allow contracts being loaded from server data to pass through untouched.
            // IgnoreEvents is set both during ContractUpdate (ShareProgress path) and during
            // ContractSystem.OnLoad() (scenario restore path) via ContractSystem_OnLoad patch.
            if (System.IgnoreEvents) return;

            var guidStr = contract.ContractGuid.ToString();

            // Protect every contract that was part of the server's Offered snapshot.
            // ContractPreLoader (KSPCF) subscribes to onContractsLoaded and re-fires onOffered
            // for contracts already in the system so it can register them in its persistent list.
            // If we intercepted those events we would withdraw valid server contracts regardless
            // of lock status. Contracts not in this set are locally generated and handled normally.
            if (System.ServerOfferedContractGuids.Contains(guidStr))
                return;

            if (!LockSystem.LockQuery.ContractLockBelongsToPlayer(SettingsSystem.CurrentSettings.PlayerName))
            {
                //We don't have the contract lock, so discard any contract KSP generated locally.
                //New generation is already suppressed via generateContractIterations = 0; this
                //is a safety net for any edge case where KSP still fires the event.
                LunaLog.LogWarning($"[ShareContracts]: ContractOffered — withdrawing locally-generated contract " +
                                   $"{guidStr} ({contract.GetType().Name}) — not in server Offered snapshot " +
                                   $"({System.ServerOfferedContractGuids.Count} GUIDs tracked), no contract lock.");
                WithdrawAndRemoveContract(contract);
                return;
            }

            if (contract.GetType().Name == "RecoverAsset")
            {
                //We don't support rescue contracts. See: https://github.com/LunaMultiplayer/LunaMultiplayer/issues/226#issuecomment-431831526
                // FORK: R4-338 (r4) -- the kerbal the offer made goes with it (see RemoveRescueKerbal)
                var rescueKerbal = SavedValue(contract, "kerbalName");
                var goneWithOffer = WithdrawAndRemoveContract(contract);
                RemoveRescueKerbal(rescueKerbal, guidStr, goneWithOffer, 0);
                return;
            }

            if (contract.GetType().Name == "TourismContract")
            {
                //We don't support tourism contracts.
                WithdrawAndRemoveContract(contract);
                return;
            }

            // FORK: lmp-cs15 (18) -- N39: stock PartTest.Generate can pick a TechHidden part (its second part loop checks
            //   only the tech state), e.g. the retired "liquidEngine2". Such an offer stays Offered in the game that made it,
            //   but every game that loads its node (the others at once, this one at its next scene load) has it Withdrawn,
            //   so the lists disagree. Withdrawn here at once and never sent: every game agrees, and stock offers another.
            if (contract is PartTest && HiddenTestPart(contract, out var hiddenPart))
            {
                LunaLog.Log($"[ShareContracts]: Withdrawing PartTest {guidStr} ({contract.Title}) at once: its part '{hiddenPart}' is hidden (TechHidden), and every game that loads it withdraws it.");
                WithdrawAndRemoveContract(contract);
                return;
            }

            LunaLog.Log($"Contract offered: {contract.ContractGuid} - {contract.Title}");

            //This should be only called on the client with the contract lock, because it has the generationCount != 0.
            System.MessageSender.SendContractMessage(contract);

            // Push an updated ContractSystem scenario to the server immediately after generation.
            // ContractUpdate messages are fire-and-forget; a player joining before the next
            // 30-second periodic sync would see 0 Offered from the stale server scenario.
            // The call is debounced so the scenario is sent once per generation batch, not once
            // per contract.
            System.ScheduleContractSystemScenarioSend();
        }

        public void ContractParameterChanged(Contract contract, ContractParameter contractParameter)
        {
            //Do not send contract parameter changes as other players might override them
            //See: https://github.com/LunaMultiplayer/LunaMultiplayer/issues/186

            //TODO: Perhaps we can send only when the parameters are complete?
            //if (contractParameter.State == ParameterState.Complete)
            //    System.MessageSender.SendContractMessage(contract);

            LunaLog.Log($"Contract parameter changed on:{contract.ContractGuid}");

            // FORK: R4-344 (r4) -- except a goal that counts up while it stays open (a deployed-science share): its contract
            //   is sent, and the server keeps the larger count (the goal's state is not taken from it)
            ContractGoalShare.GoalCountChanged(contract, contractParameter);
        }

        public void ContractRead(Contract contract)
        {
            LunaLog.Log($"Contract read:{contract.ContractGuid}");
        }

        public void ContractSeen(Contract contract)
        {
            LunaLog.Log($"Contract seen:{contract.ContractGuid}");
        }

        #endregion

        /// <summary>
        /// Withdraws a locally-generated contract and removes it from the ContractSystem without
        /// calling Contract.Kill(). Kill() destroys Unity GameObjects that ContractsApp's UIList
        /// may already hold references to, causing a NullReferenceException in UIList.Clear() the
        /// next time the contracts panel is opened. Withdraw() fires onContractsListChanged so the
        /// UI rebuilds cleanly while the entry is still alive, after which the contract is safely
        /// removed from memory.
        /// </summary>
        /// <summary>FORK: lmp-cs15 (18) -- the PartTest's target part, when the game hides it (AvailablePart.TechHidden).</summary>
        private static bool HiddenTestPart(Contract contract, out string partName)
        {
            partName = null;
            try
            {
                var part = HarmonyLib.Traverse.Create(contract).Field("tgtPart").GetValue<AvailablePart>();
                if (part == null || !part.TechHidden) return false;
                partName = part.name;
                return true;
            }
            catch (Exception) { return false; }
        }

        /// <summary>FORK: R4-338 (r4) -- a value of the contract as the game saves it (ConfigNode), or null.</summary>
        private static string SavedValue(Contract contract, string key)
        {
            try
            {
                var node = new ConfigNode();
                contract.Save(node);
                return node.GetValue(key);
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>FORK: R4-338 (r4) -- when a rescue offer's kerbal is looked for again (seconds after the withdrawal, then after each look).</summary>
        private static readonly float[] RescueRecheckSeconds = { 2f, 10f, 60f };

        /// <summary>
        /// FORK: R4-338 (r4) -- stock makes a rescue offer's kerbal when the offer is generated (Unowned, Assigned, on no craft)
        /// and LMP shares it at once; the offer is withdrawn here (rescues are not supported) but the kerbal stayed, in this
        /// roster and on the server: 35 such kerbals on one server in three days, each "Saving kerbal ... (Assigned) from" the
        /// contract lock holder in the second its rescue offer was withdrawn. Removed here and on the server (and so in every
        /// game), only when the roster holds that kerbal as Unowned and no craft lists it aboard (a part-recovery offer names
        /// a kerbal it never made).
        /// v2: the first version looked for the kerbal only after the withdrawal and said nothing when it was not there; five
        /// more were left on the server in one afternoon with no line in the log. A kerbal the withdrawal itself took out of
        /// the roster is now sent to the server as removed (WithdrawAndRemoveContract), one not in the roster yet is looked
        /// for again after 2, 10 and 60 s, and every outcome is logged.
        /// </summary>
        private static void RemoveRescueKerbal(string name, string contractGuid, ICollection<string> goneWithOffer, int check)
        {
            var prefix = $"[ShareContracts]: Rescue offer {contractGuid} withdrawn" + (check > 0 ? $" (check {check} of {RescueRecheckSeconds.Length})" : string.Empty);
            try
            {
                if (string.IsNullOrEmpty(name))
                {
                    LunaLog.LogWarning($"{prefix}: the offer saved no kerbalName; Unowned kerbals the withdrawal took out of this roster (sent as removed): {Names(goneWithOffer)}.");
                    return;
                }
                if (goneWithOffer != null && goneWithOffer.Contains(name))
                {
                    LunaLog.Log($"{prefix}: its kerbal {name} went out of this roster with the offer; the removal was sent to the server.");
                    return;
                }
                var roster = HighLogic.CurrentGame?.CrewRoster;
                if (roster == null)
                {
                    LunaLog.LogWarning($"{prefix}: no crew roster to look for its kerbal {name} in: kept.");
                    return;
                }
                var pcm = roster.Crew.Concat(roster.Applicants).Concat(roster.Tourist).Concat(roster.Unowned).FirstOrDefault(k => k != null && k.name == name);
                if (pcm == null)
                {
                    if (check < RescueRecheckSeconds.Length)
                    {
                        var wait = RescueRecheckSeconds[check];
                        var next = check + 1;
                        LunaLog.Log($"{prefix}: its kerbal {name} is not in this roster (yet); looked for again in {wait:0} s.");
                        CoroutineUtil.StartDelayedRoutine("R4-338 rescue kerbal", () => RemoveRescueKerbal(name, contractGuid, null, next), wait);
                    }
                    else
                    {
                        LunaLog.Log($"{prefix}: its kerbal {name} never came into this roster: nothing to remove.");
                    }
                    return;
                }
                if (pcm.type != ProtoCrewMember.KerbalType.Unowned)
                {
                    LunaLog.Log($"{prefix}: the kerbal it names, {name}, is {pcm.type} ({pcm.rosterStatus}), not one the offer made: kept.");
                    return;
                }
                if (Aboard(name) || (KerbalSys.KerbalSystem.Singleton?.IsAboardKnownVessel(name, out _) ?? true))
                {
                    LunaLog.Log($"{prefix}; its kerbal {name} is aboard a craft (or the craft could not be read): kept.");
                    return;
                }
                if (check > 0 && MainSystem.NetworkState < ClientState.Connected)
                {
                    LunaLog.Log($"{prefix}: its kerbal {name} (Unowned, on no craft) is still here, but this game is no longer connected: kept.");
                    return;
                }
                roster.Remove(pcm);
                KerbalSys.KerbalSystem.Singleton?.MessageSender.SendKerbalRemove(name);
                LunaLog.Log($"{prefix}; the kerbal it made, {name} (Unowned, on no craft), removed here and on the server.");
            }
            catch (Exception e)
            {
                LunaLog.LogWarning($"{prefix}: its kerbal {name} not removed: {e.Message}");
            }
        }

        private static string Names(ICollection<string> names) => names == null || names.Count == 0 ? "none" : string.Join(", ", names.ToArray());

        /// <summary>FORK: R4-338 (r4) -- the names of the Unowned kerbals in this roster (empty when there is none).</summary>
        private static List<string> UnownedNames()
        {
            try
            {
                var roster = HighLogic.CurrentGame?.CrewRoster;
                return roster == null ? new List<string>() : roster.Unowned.Where(k => k != null).Select(k => k.name).ToList();
            }
            catch (Exception)
            {
                return new List<string>();
            }
        }

        /// <summary>FORK: R4-338 (r4) -- a craft in this game lists the kerbal aboard (loaded: its parts; unloaded: its proto). True when unsure.</summary>
        private static bool Aboard(string name)
        {
            try
            {
                foreach (var v in FlightGlobals.Vessels)
                {
                    if (v == null) continue;
                    var crew = v.loaded ? v.GetVesselCrew() : v.protoVessel?.GetVesselCrew();
                    if (crew != null && crew.Any(k => k != null && k.name == name)) return true;
                }
                return false;
            }
            catch (Exception)
            {
                return true;
            }
        }

        /// <summary>
        /// FORK: R4-338 (r4) -- returns the Unowned kerbals the withdrawal took out of this roster, each sent to the server as
        /// removed: LMP sent such a kerbal when the game made it (its status change), but nothing sends a roster removal, so
        /// the server kept it and gave it to every game that joined after.
        /// </summary>
        private static List<string> WithdrawAndRemoveContract(Contract contract)
        {
            var guid = contract.ContractGuid.ToString();
            var unownedBefore = UnownedNames();
            contract.Withdraw();
            ContractSystem.Instance.Contracts.Remove(contract);
            contract.Unregister();
            var gone = unownedBefore.Except(UnownedNames()).ToList();
            foreach (var name in gone)
            {
                KerbalSys.KerbalSystem.Singleton?.MessageSender.SendKerbalRemove(name);
                LunaLog.Log($"[ShareContracts]: Offer {guid} ({contract.GetType().Name}) withdrawn; the game took its Unowned kerbal {name} out of the roster with it: removal sent to the server.");
            }
            return gone;
        }
    }
}
