using Contracts;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Extensions;
using LmpClient.Systems.ShareCareer;
using LmpClient.Systems.ShareExperimentalParts;
using LmpClient.Systems.ShareFunds;
using LmpClient.Systems.ShareReputation;
using LmpClient.Systems.ShareScience;
using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace LmpClient.Systems.ShareContracts
{
    public class ShareContractsMessageHandler : SubSystem<ShareContractsSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is ShareProgressBaseMsgData msgData)) return;
            if (msgData.ShareProgressMessageType != ShareProgressMessageType.ContractsUpdate) return;

            if (msgData is ShareProgressContractsMsgData data)
            {
                var contractInfos = CopyContracts(data.Contracts); //create a deep copy of the contracts array so it will not change in the future.

                LunaLog.Log("Queue ContractsUpdate.");
                ShareCareerSystem.Singleton.QueueAction(() =>
                {
                    ContractUpdate(contractInfos);
                });
            }
        }

        private static ContractInfo[] CopyContracts(ContractInfo[] contracts)
        {
            var newContracts = new ContractInfo[contracts.Length];
            for (var i = 0; i < contracts.Length; i++)
            {
                newContracts[i] = new ContractInfo(contracts[i]);
            }

            return newContracts;
        }

        private static void ContractUpdate(ContractInfo[] contractInfos)
        {
            LunaLog.Log($"[ShareContracts]: Syncing {contractInfos.Length} contract(s).");

            //Don't listen to these events for the time this message is processing.
            System.StartIgnoringEvents();
            ShareFundsSystem.Singleton.StartIgnoringEvents();
            ShareScienceSystem.Singleton.StartIgnoringEvents();
            ShareReputationSystem.Singleton.StartIgnoringEvents();
            ShareExperimentalPartsSystem.Singleton.StartIgnoringEvents();

            var failedCount = 0;
            ShareContractsSystem.ApplyingReceivedChange = true;   // FORK: R4-34, R4-35 (r4) -- no local advance/reward/penalty
            try
            {
                foreach (var cInfo in contractInfos)
                {
                    var incomingContract = ConvertByteArrayToContract(cInfo.Data, cInfo.NumBytes);
                    if (incomingContract == null)
                    {
                        failedCount++;
                        continue;
                    }

                    LunaLog.Log($"[ShareContracts]: Contract - GUID: {incomingContract.ContractGuid} | Title: {incomingContract.Title} | Type: {incomingContract.GetType().Name} | State: {incomingContract.ContractState}");

                    var contractIndex = ContractSystem.Instance.Contracts.FindIndex(c => c.ContractGuid == cInfo.ContractGuid);

                    if (contractIndex != -1)
                    {
                        //found the contract in the local ContractSystem
                        UpdateContract(contractIndex, incomingContract);
                    }
                    else
                    {
                        //There is no matching contract in the local ContractSystem
                        AddContract(incomingContract);
                    }
                }
            }
            finally
            {
                ShareContractsSystem.ApplyingReceivedChange = false;   // FORK: R4-34, R4-35 (r4)
            }
            LaunchIdKeeper.Raise("contract change received");   // FORK: R4-128 (r4)

            //Listen to the events again.
            //Restore funds, science and reputation in case the contract action changed some of that.
            ShareFundsSystem.Singleton.StopIgnoringEvents(true);
            ShareScienceSystem.Singleton.StopIgnoringEvents(true);
            ShareReputationSystem.Singleton.StopIgnoringEvents(true);
            ShareExperimentalPartsSystem.Singleton.StopIgnoringEvents();

            if (failedCount > 0)
            {
                LunaScreenMsg.PostScreenMessage(
                    $"[LMP] {failedCount} contract(s) could not be loaded — missing parts or mods. Check KSP.log for details.",
                    20f,
                    ScreenMessageStyle.UPPER_LEFT,
                    Color.yellow);
            }

            GameEvents.Contract.onContractsListChanged.Fire();
            System.StopIgnoringEvents();
        }

        /// <summary>
        /// Convert a byte array to a ConfigNode and then to a Contract.
        /// If anything goes wrong it will return null.
        /// </summary>
        private static Contract ConvertByteArrayToContract(byte[] data, int numBytes)
        {
            ConfigNode node;
            try
            {
                node = data.DeserializeToConfigNode(numBytes);
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Error while deserializing contract configNode: {e}");
                return null;
            }

            if (node == null)
            {
                LunaLog.LogError("[LMP]: Error, the contract configNode was null.");
                return null;
            }

            // Extract identifying fields before modifying the node or attempting a load,
            // so failure messages always include as much context as possible.
            var contractTypeName = node.GetValue("type") ?? "Unknown";
            var contractGuid = node.GetValue("guid") ?? "Unknown";
            var partName = node.GetValue("part"); // Only present on PartTest contracts

            node.RemoveValues("type");

            var contractType = ContractSystem.GetContractType(contractTypeName);
            if (contractType == null)
            {
                // Contract's C# type isn't registered in this KSP install (e.g. the mod
                // that defines the contract class isn't installed on this client).
                // Skip it cleanly rather than letting Activator.CreateInstance NRE.
                LunaLog.Log($"[LMP]: Skipping contract (GUID: {contractGuid}) with unknown type '{contractTypeName}'. The mod that defines it is likely not installed on this client.");
                return null;
            }

            // FORK: lmp-cs15 (13) -- N28: a finished contract (withdrawn, declined, done) needs no parts: nothing will fly it,
            //   and stock PartTest saves "part = Part" when its part was not resolved, which refused a withdrawal
            var incomingState = node.GetValue("state") ?? string.Empty;
            var finishedState = incomingState != "Offered" && incomingState != "Active";
            // FORK: lmp-cs15 (17) -- N37: a finished PartTest saved while its part or body was not resolved (part "Part",
            //   dest -1) makes stock PartTest.OnLoad throw; repaired from this game's own copy, or skipped
            if (finishedState && contractTypeName == "PartTest" && !RepairUnresolvedPartTest(node, contractGuid, incomingState))
                return null;
            if (!finishedState && ContractPartReferenceChecker.TryFindUnknownPartReference(node, out var unknownPartName))
            {
                // A contract parameter (typically ContractConfigurator's PartValidation)
                // references a part that PartLoader doesn't know about on this client.
                // Rehydrating it would throw deep inside the parameter loader and spam
                // the log with a stack trace; skip it cleanly instead.
                LunaLog.Log($"[LMP]: Skipping contract '{contractTypeName}' (GUID: {contractGuid}, state {incomingState}) because it references part '{unknownPartName}' which is not installed on this client (its part values: {string.Join(", ", AllPartValues(node))}).");
                return null;
            }

            Contract contract;
            try
            {
                contract = Contract.Load((Contract)Activator.CreateInstance(contractType), node);
            }
            catch (Exception e)
            {
                var partDetail = partName != null ? $", requires part: '{partName}'" : "";
                LunaLog.LogError($"[LMP]: Cannot load {contractTypeName} contract (GUID: {contractGuid}{partDetail}): {e.Message}");
                return null;
            }

            return contract;
        }

        /// <summary>
        /// FORK: lmp-cs15 (17) -- N37 (seen in a test): the lock holder's game withdrew a PartTest offer and, at its next
        /// scene load, sent it with "part = Part" and "dest = -1" (stock PartTest.OnSave writes those when tgtPart or the
        /// destination body is null). Stock OnLoad then throws on FlightGlobals.Bodies[-1] ("Exception while OnLoad()"),
        /// caught by Contract.Load with an [ERR] line. A finished state needs only the state to be right, so the node is
        /// rebuilt from this game's own copy of the contract (its part, body and parameters) with the received values
        /// (state, dates, ...) over it. Without a copy here there is nothing to update: skipped with a log line.
        /// False: skip the node.
        /// </summary>
        private static bool RepairUnresolvedPartTest(ConfigNode node, string guid, string state)
        {
            var part = node.GetValue("part");
            var dest = node.GetValue("dest");
            var bodies = FlightGlobals.Bodies?.Count ?? 0;
            var destOk = int.TryParse(dest, out var d) && d >= 0 && (bodies == 0 || d < bodies);
            if (part != "Part" && destOk) return true;

            Contract local = null;
            if (ContractSystem.Instance != null)
            {
                local = ContractSystem.Instance.Contracts.Find(c => c != null && c.ContractGuid.ToString() == guid)
                        ?? ContractSystem.Instance.ContractsFinished.Find(c => c != null && c.ContractGuid.ToString() == guid);
            }
            if (local == null)
            {
                LunaLog.Log($"[LMP]: Skipping PartTest {guid} ({state}): sent with part '{part}' and dest '{dest}' (not resolved in the sender's game) and this game has no copy of it.");
                return false;
            }

            var own = new ConfigNode();
            try { local.Save(own); }
            catch (Exception e)
            {
                LunaLog.Log($"[LMP]: Skipping PartTest {guid} ({state}): sent unresolved and this game's copy did not save: {e.Message}");
                return false;
            }
            own.RemoveValues("type");
            foreach (ConfigNode.Value v in node.values)
            {
                if (v.name == "part" || v.name == "dest" || v.name == "sit") continue;
                own.SetValue(v.name, v.value, true);
            }
            node.ClearData();
            own.CopyTo(node);
            LunaLog.Log($"[LMP]: PartTest {guid} ({state}) arrived with part '{part}' and dest '{dest}' (not resolved in the sender's game): loaded with this game's part '{node.GetValue("part")}' and dest '{node.GetValue("dest")}'.");
            return true;
        }

        // FORK: lmp-cs15 (13) -- every "part" value in a contract node, for the skip's log line (N28)
        private static System.Collections.Generic.List<string> AllPartValues(ConfigNode node)
        {
            var found = new System.Collections.Generic.List<string>();
            if (node == null) return found;
            found.AddRange(node.GetValues("part"));
            foreach (var child in node.GetNodes()) found.AddRange(AllPartValues(child));
            return found;
        }

        /// <summary>
        /// Updates the local contract at given index in the ContractSystem.Instance.Contracts list
        /// with the given incomingContract data.
        /// </summary>
        private static void UpdateContract(int contractIndex, Contract incomingContract)
        {
            var local = ContractSystem.Instance.Contracts[contractIndex];  // FORK: R4-45 (r4) -- kept: finishing it may take it off the list
            if (ContractSystem.Instance.Contracts[contractIndex].ContractState != incomingContract.ContractState)
            {
                //Do the same action on the contract that the incoming contract has already done.
                switch (incomingContract.ContractState)
                {
                    case Contract.State.Active:
                        ContractSystem.Instance.Contracts[contractIndex].Accept();
                        RegisterAgainInFlight(local);   // FORK: R4-88 (r4)
                        break;
                    case Contract.State.Cancelled:
                        ContractSystem.Instance.Contracts[contractIndex].Cancel();
                        break;
                    case Contract.State.Completed:
                        ContractSystem.Instance.Contracts[contractIndex].Complete();
                        break;
                    case Contract.State.Declined:
                        ContractSystem.Instance.Contracts[contractIndex].Decline();
                        break;
                    case Contract.State.Failed:
                        ContractSystem.Instance.Contracts[contractIndex].Fail();
                        break;
                    case Contract.State.Offered:
                        ContractSystem.Instance.Contracts[contractIndex].Offer();
                        break;
                    case Contract.State.Withdrawn:
                        ContractSystem.Instance.Contracts[contractIndex].Withdraw();
                        break;
                    case Contract.State.OfferExpired:
                        // FORK: R4-11 (r4) -- the holder's offer ended (time up, or no longer meets its requirements).
                        //   Stock has no public way to expire one; Withdraw ends it the same way (off the list, not archived).
                        if (ContractSystem.Instance.Contracts[contractIndex].ContractState == Contract.State.Offered)
                            ContractSystem.Instance.Contracts[contractIndex].Withdraw();
                        break;
                }
                // FORK: R4-45 (r4) -- a contract finished in another game: its parameters as that game sent them
                if (incomingContract.IsFinished())
                    CopyParameterStates(local, incomingContract);
                // FORK: R4-89 (r4) -- accepted here on another game's word: the goals that game already met for good
                else if (incomingContract.ContractState == Contract.State.Active && local.ContractState == Contract.State.Active)
                    ContractGoalShare.MergeFinalGoals(local, incomingContract);
            }
            else if (incomingContract.ContractState == Contract.State.Active)
            {
                // FORK: R4-89 (r4) -- an active contract another game sent because one of its goals is met there for good:
                //   only such goals are set here (never opened again). Replacing the whole contract, as upstream did, would
                //   bring that game's other goals too: goals stock checks again and again (met there by another craft), and
                //   open ones that this game had met.
                ContractGoalShare.MergeFinalGoals(local, incomingContract);
            }
            else
            {
                //The incoming contract has the same state as the current one (so it doesn't have changed).

                //Maybe update the parameters and trigger some parameter changed event or something simelar.

                //Or replace the complete contract and hope everything goes fine:
                ContractSystem.Instance.Contracts[contractIndex].Unregister();
                ContractSystem.Instance.Contracts[contractIndex] = incomingContract;
                if (ContractSystem.Instance.Contracts[contractIndex].ContractState == Contract.State.Active)
                {
                    ContractSystem.Instance.Contracts[contractIndex].Register();
                }
            }

            LunaLog.Log($"Contract update received - contract state changed on: {incomingContract.ContractGuid} - {incomingContract.Title}");
        }

        /// <summary>
        /// FORK: R4-88 (r4) -- stock accepts a contract only in the Space Center, and a flight registers the active
        /// contracts when its scene loads. A contract another game accepted while this game was in flight was accepted
        /// here (Accept()) but its goals did not watch the running flight: survey points did not count a reading taken
        /// right there until the next scene change. Registered again here (Unregister first, so nothing watches twice).
        /// </summary>
        private static void RegisterAgainInFlight(Contract contract)
        {
            if (contract == null || contract.ContractState != Contract.State.Active || !HighLogic.LoadedSceneIsFlight) return;
            var before = SurveyGoalFlags(contract);
            try { contract.Unregister(); }
            catch (Exception e) { LunaLog.Log($"[ShareContracts]: Contract {contract.ContractGuid}: unregister before registering again: {e.Message}"); }
            // FORK: R4-88 (r4) -- a survey point adds its experiment listener only once ("eventsAdded"); after the unregister the
            //   flag may still say it is there, and registering again would then add nothing (seen in a test: no reaction to a
            //   reading at the point). Cleared so the register below adds it.
            foreach (var goal in contract.AllParameters)
                if (goal is FinePrint.Contracts.Parameters.SurveyWaypointParameter && SurveyEventsAdded != null)
                    SurveyEventsAdded.SetValue(goal, false);
            try
            {
                contract.Register();
                // FORK: R4-88 (r4) -- in a test the listener came back but the point's waypoint stayed unset (submittedWaypoint
                //   False) and a reading there still brought nothing; a flight's start sets it up. Stock's own ProcessWaypoint()
                //   does that for each point whose waypoint is not set up yet.
                foreach (var goal in contract.AllParameters)
                {
                    if (!(goal is FinePrint.Contracts.Parameters.SurveyWaypointParameter survey) || SurveySubmitted == null) continue;
                    if (SurveySubmitted.GetValue(survey) is bool submitted && submitted) continue;
                    try { survey.ProcessWaypoint(); }
                    catch (Exception e) { LunaLog.Log($"[ShareContracts]: Contract {contract.ContractGuid}: setting up a survey point for this flight failed: {e.Message}"); }
                }
                LunaLog.Log($"[ShareContracts]: Contract {contract.ContractGuid} ({contract.Title}) accepted in another game during this flight: its goals now watch this flight (survey points before: {before}; after: {SurveyGoalFlags(contract)})");
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[ShareContracts]: Contract {contract.ContractGuid}: registering for this flight failed: {e.Message}");
            }
        }

        /// <summary>
        /// FORK: R4-112 (r4) -- a contract copy taken from another game (ContractGoalShare.AdoptLongerGoalList) and just
        /// registered: in a flight its open survey points get their waypoint as a flight's start gives them (R4-88: a
        /// register alone left submittedWaypoint False and a reading at the point brought nothing). Logs the flags.
        /// </summary>
        internal static void SetUpSurveyPointsInFlight(Contract contract)
        {
            if (contract == null || contract.ContractState != Contract.State.Active || !HighLogic.LoadedSceneIsFlight) return;
            foreach (var goal in contract.AllParameters)
            {
                if (!(goal is FinePrint.Contracts.Parameters.SurveyWaypointParameter survey) || SurveySubmitted == null) continue;
                if (survey.State != ParameterState.Incomplete || !survey.Enabled) continue;
                if (SurveySubmitted.GetValue(survey) is bool submitted && submitted) continue;
                try { survey.ProcessWaypoint(); }
                catch (Exception e) { LunaLog.Log($"[ShareContracts]: Contract {contract.ContractGuid}: setting up a survey point for this flight failed: {e.Message}"); }
            }
            LunaLog.Log($"[ShareContracts]: Contract {contract.ContractGuid}: survey points for this flight: {SurveyGoalFlags(contract)}");
        }

        // FORK: R4-88 (r4) -- stock survey point flags, read for the log and to clear eventsAdded before registering again
        private static readonly FieldInfo SurveyEventsAdded = typeof(FinePrint.Contracts.Parameters.SurveyWaypointParameter).GetField("eventsAdded", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static readonly FieldInfo SurveySubmitted = typeof(FinePrint.Contracts.Parameters.SurveyWaypointParameter).GetField("submittedWaypoint", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        /// <summary>FORK: R4-88 (r4) -- each survey point's state, enabled, eventsAdded and submittedWaypoint, for the log.</summary>
        private static string SurveyGoalFlags(Contract contract)
        {
            var parts = new System.Collections.Generic.List<string>();
            try
            {
                foreach (var goal in contract.AllParameters)
                {
                    if (!(goal is FinePrint.Contracts.Parameters.SurveyWaypointParameter)) continue;
                    parts.Add($"{goal.State}/{(goal.Enabled ? "on" : "off")}/events {SurveyEventsAdded?.GetValue(goal)}/waypoint {SurveySubmitted?.GetValue(goal)}");
                }
            }
            catch (Exception e) { return "unreadable: " + e.Message; }
            return parts.Count == 0 ? "none" : string.Join("; ", parts.ToArray());
        }

        /// <summary>
        /// Adds a contract to the local ContractSystem.
        /// </summary>
        private static readonly FieldInfo ParameterStateField = typeof(ContractParameter).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        /// <summary>
        /// FORK: R4-45 (r4) -- this game finished its own copy of a contract (Complete(), Fail() ...) on another game's word,
        /// and its parameters stayed as they were here: a completed contract kept its goals Incomplete, and the contract-lock
        /// holder's ContractSystem, sent whole, then stored them so on the server (N45). The received parameters' states are
        /// set on this game's copy, field by field: no reward, no event (the contract is finished, nothing listens).
        /// The two trees come from one contract, so they are matched in order; a different shape is left alone.
        /// </summary>
        private static void CopyParameterStates(Contract local, Contract incoming)
        {
            if (ParameterStateField == null) return;
            try
            {
                var mine = local.AllParameters.ToList();
                var theirs = incoming.AllParameters.ToList();
                if (mine.Count != theirs.Count)
                {
                    LunaLog.Log($"[LMP]: Contract {incoming.ContractGuid}: {mine.Count} parameters here, {theirs.Count} received; their states not copied");
                    return;
                }
                var changed = 0;
                for (var i = 0; i < mine.Count; i++)
                {
                    if (mine[i] == null || theirs[i] == null || mine[i].GetType() != theirs[i].GetType()) return;
                    if (mine[i].State == theirs[i].State) continue;
                    ParameterStateField.SetValue(mine[i], theirs[i].State);
                    changed++;
                }
                if (changed > 0)
                    LunaLog.Log($"[LMP]: Contract {incoming.ContractGuid} ({incoming.ContractState}): {changed} parameter state(s) set as received");
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Contract {incoming.ContractGuid}: copying parameter states failed: {e.Message}");
            }
        }

        private static void AddContract(Contract incomingContract)
        {
            if (!incomingContract.IsFinished())
            {
                ContractSystem.Instance.Contracts.Add(incomingContract);
                var contractIndex = ContractSystem.Instance.Contracts.FindIndex(c => c.ContractGuid == incomingContract.ContractGuid);

                //Trigger the contract events manually because the incoming contract object has already the state that it should have.
                ContractSystem.Instance.Contracts[contractIndex].OnStateChange.Fire(incomingContract.ContractState);
                switch (ContractSystem.Instance.Contracts[contractIndex].ContractState)
                {
                    case Contract.State.Active:
                        ContractSystem.Instance.Contracts[contractIndex].Register();
                        GameEvents.Contract.onAccepted.Fire(ContractSystem.Instance.Contracts[contractIndex]);
                        break;
                    case Contract.State.Cancelled:
                        GameEvents.Contract.onCancelled.Fire(ContractSystem.Instance.Contracts[contractIndex]);
                        GameEvents.Contract.onFailed.Fire(ContractSystem.Instance.Contracts[contractIndex]);
                        GameEvents.Contract.onFinished.Fire(ContractSystem.Instance.Contracts[contractIndex]);
                        break;
                    case Contract.State.Completed:
                        GameEvents.Contract.onCompleted.Fire(ContractSystem.Instance.Contracts[contractIndex]);
                        GameEvents.Contract.onFinished.Fire(ContractSystem.Instance.Contracts[contractIndex]);
                        break;
                    case Contract.State.Declined:
                        GameEvents.Contract.onDeclined.Fire(ContractSystem.Instance.Contracts[contractIndex]);
                        break;
                    case Contract.State.Failed:
                        GameEvents.Contract.onFailed.Fire(ContractSystem.Instance.Contracts[contractIndex]);
                        GameEvents.Contract.onFinished.Fire(ContractSystem.Instance.Contracts[contractIndex]);
                        break;
                    case Contract.State.Offered:
                        // Do not fire the global onOffered event here. KSP systems such as
                        // ContractPreLoader listen to it and enforce slot limits by withdrawing
                        // existing server contracts when new ones are offered, which causes
                        // contracts received in earlier batches to disappear. The Available tab
                        // will still refresh because onContractsListChanged is fired at the end
                        // of ContractUpdate(), which is all the UI needs.
                        break;
                    case Contract.State.Withdrawn:
                        GameEvents.Contract.onFinished.Fire(ContractSystem.Instance.Contracts[contractIndex]);
                        break;
                }
            }
            else
            {
                incomingContract.Unregister();
                if (incomingContract.ContractState == Contract.State.Completed ||
                    incomingContract.ContractState == Contract.State.DeadlineExpired ||
                    incomingContract.ContractState == Contract.State.Failed ||
                    incomingContract.ContractState == Contract.State.Cancelled)
                {
                    ContractSystem.Instance.ContractsFinished.Add(incomingContract);
                }
            }

            LunaLog.Log($"New contract received: {incomingContract.ContractGuid} - {incomingContract.Title}");
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-07 - lmp-cs15 (13): N28, offers lost on a game without the contract lock.
//   (a) Harmony/Contract_Update.cs: on a non-holder, an Offered contract's Update is
//   skipped, so stock's expiry and MeetRequirements() checks run only in the holder's
//   game and reach the others as messages (seen in a test: three PartTest offers
//   arrived in another game before the FirstLaunch they require and were expired at
//   once).
//   (b) A contract received in a finished state skips the part check (stock PartTest
//   saves "part = Part" when its part was unresolved, and a withdrawal was refused);
//   a skip's line names every part value found.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs15 (17): N37, a finished PartTest sent unresolved.
//   The holder's game sent a withdrawn PartTest at a scene load with "part = Part" and
//   "dest = -1" (stock OnSave's values for a null part or body); stock OnLoad threw in the
//   other game ([ERR] Exception while OnLoad(), in a test). RepairUnresolvedPartTest
//   rebuilds such a node from this game's own copy (part, body, parameters) with the
//   received values over it, or skips it when there is no copy. The sender logs a line
//   when it sends one (ShareContractsMessageSender).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs15 (18): N39, a PartTest for a hidden part.
//   Stock PartTest.Generate can pick a TechHidden part (the retired "liquidEngine2");
//   the game that made it keeps it Offered, every game that loads its node has it
//   Withdrawn (in a test: 7356207e, 48c3c6b0; 11 offers in one game, 10 in another).
//   ShareContractsEvents.ContractOffered now withdraws such an offer at once in the
//   holder's game and does not send it ("Withdrawing PartTest ... hidden (TechHidden)").
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs15 (19): N40, "Contract config is invalid" at a join.
//   ShareContractsEvents.CreateUnavailableContractStubs took a server offer that loaded
//   and was then finished (48c3c6b0, loaded Withdrawn: N39) for a missing one, and its
//   stub node had no agent, which stock Contract.Load refuses (an [ERR], no stub). Now an
//   offer found in ContractsFinished gets no stub, and a stub node names an agency.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-08 - R4-45 (r4): a contract finished in another game keeps its parameters' states.
//   UpdateContract finished this game's copy with Complete() (Fail() ...), and its
//   parameters stayed Incomplete here; the contract-lock holder sends its ContractSystem
//   whole, so the server stored the completed contract with its goals Incomplete (N45:
//   10 of 11 finished contracts on a test server). CopyParameterStates sets the received
//   states on this game's copy, by field: no reward, no event.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-09 - R4-89 (r4): an active contract received while it is active here is no longer replaced whole:
//   ContractGoalShare.MergeFinalGoals sets only the goals the other game met (or failed) for good.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-09 - R4-88 (r4): a contract another game accepted while this game is in flight is registered again after
//   Accept() (RegisterAgainInFlight), so its goals watch the running flight (a survey reading at its point counted
//   only after the next scene change).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-10 - R4-112 (r4): SetUpSurveyPointsInFlight, for a contract copy taken whole from another game because its
//   goal list is longer (a survey point bounced there): its open survey points get their waypoint in a flight.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
