using LmpCommon.Message.Data.ShareProgress;
using LunaConfigNode.CfgNode;
using Server.Log;
using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// KSP stores active and finished contracts together under a single CONTRACTS parent.
        /// </summary>
        private const string ContractsParentNodeName = "CONTRACTS";

        /// <summary>
        /// Child node name KSP expects for active contracts.
        /// </summary>
        private const string ActiveContractNodeName = "CONTRACT";

        /// <summary>
        /// Child node name KSP expects for archived/finished contracts.
        /// Storing finished contracts as CONTRACT here causes them to load as Active
        /// and never appear in the Mission Control "Archived" tab.
        /// </summary>
        private const string FinishedContractNodeName = "CONTRACT_FINISHED";

        /// <summary>
        /// Applies incoming contract updates by state-normalizing each node and upserting by guid.
        /// The CONTRACTS parent is then rebuilt (clear + add) to avoid LunaConfigNode 1.8.1
        /// RemoveNode list-sync issues that can leave stale duplicate entries on disk.
        /// </summary>
        public static void WriteContractDataToFile(ShareProgressContractsMsgData contractsMsg)
        {
            ObserveBackgroundTask(Task.Run(() =>
            {
                try
                {
                    lock (Semaphore.GetOrAdd("ContractSystem", new object()))
                    {
                        if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue("ContractSystem", out var scenario)) return;

                        var contractsParent = scenario.GetNode(ContractsParentNodeName)?.Value;
                        if (contractsParent == null)
                        {
                            scenario.AddNode(new ConfigNode(ContractsParentNodeName, scenario));
                            contractsParent = scenario.GetNode(ContractsParentNodeName)?.Value;
                            if (contractsParent == null) return;
                        }

                        var byGuid = IndexExistingContractsByGuid(contractsParent, out var unidentified);
                        var nonContractChildren = CollectNonContractChildren(contractsParent);

                        foreach (var contractInfo in contractsMsg.Contracts)
                        {
                            var incomingNode = ParseClientConfigNode(contractInfo.Data, contractInfo.NumBytes, ActiveContractNodeName);
                            var stateValue = incomingNode.GetValue("state")?.Value;
                            incomingNode.Name = IsFinishedContractState(stateValue) ? FinishedContractNodeName : ActiveContractNodeName;

                            var guid = incomingNode.GetValue("guid")?.Value;
                            if (string.IsNullOrEmpty(guid))
                            {
                                unidentified.Add(incomingNode);
                                continue;
                            }

                            // FORK: R4-11 (r4) -- an offer that ended unaccepted (OfferExpired) is dropped: KSP keeps none in its
                            //   own save, and a game loading one would only drop it.
                            if (stateValue == "OfferExpired")
                            {
                                byGuid.Remove(guid);
                                LunaLog.Debug($"Contract {guid}: offer ended (OfferExpired), removed");
                                continue;
                            }

                            // FORK: R4-89 (r4) -- an active contract sent while the server holds it active comes from a game that
                            //   met or failed one of its goals for good: only such goals are taken, the stored contract stays
                            //   (the sender's other goals may be met there by another craft, or open where another game met them)
                            if (stateValue == "Active" && byGuid.TryGetValue(guid, out var storedNode) &&
                                storedNode.Name == ActiveContractNodeName && storedNode.GetValue("state")?.Value == "Active")
                            {
                                byGuid[guid] = TakeFinalGoals(storedNode, incomingNode, guid);   // FORK: R4-112 (r4) -- or the longer list
                                continue;
                            }

                            byGuid[guid] = incomingNode;
                        }

                        var survivors = new List<ConfigNode>(byGuid.Count + unidentified.Count);
                        survivors.AddRange(byGuid.Values);
                        survivors.AddRange(unidentified);

                        RebuildContractsParent(contractsParent, nonContractChildren, survivors);
                    }
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error updating contract scenario data: {e}");
                }
            }));
        }

        private static void ObserveBackgroundTask(Task task)
        {
            if (task == null) return;

            var ignored = task.ContinueWith(
                t => LunaLog.Error($"Background contract update task failed: {t.Exception}"),
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted,
                TaskScheduler.Default);
        }

        /// <summary>
        /// Builds a guid-keyed view of the contract children currently under the parent.
        /// Entries without a guid are returned via <paramref name="unidentified"/> so they
        /// can be preserved verbatim during the rebuild.
        /// </summary>
        private static Dictionary<string, ConfigNode> IndexExistingContractsByGuid(ConfigNode contractsParent, out List<ConfigNode> unidentified)
        {
            var index = new Dictionary<string, ConfigNode>();
            unidentified = new List<ConfigNode>();

            foreach (var child in contractsParent.GetAllNodes())
            {
                if (child.Name != ActiveContractNodeName && child.Name != FinishedContractNodeName)
                    continue;

                var guid = child.GetValue("guid")?.Value;
                if (string.IsNullOrEmpty(guid))
                {
                    unidentified.Add(child);
                    continue;
                }

                index[guid] = child;
            }

            return index;
        }

        /// <summary>
        /// Returns true for contract states that KSP persists as CONTRACT_FINISHED.
        /// Mirrors KSP's Contract.State enum members that drive ContractsFinished bucketing.
        /// </summary>
        internal static bool IsFinishedContractState(string state)
        {
            if (string.IsNullOrEmpty(state)) return false;

            switch (state)
            {
                case "Completed":
                case "Cancelled":
                case "DeadlineExpired":
                case "Failed":
                case "Withdrawn":
                    return true;
                default:
                    return false;
            }
        }
    }
}
