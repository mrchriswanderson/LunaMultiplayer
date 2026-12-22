using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Diagnostics;
using LmpClient.Extensions;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Scenario;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;
using System;
using System.Collections.Concurrent;
using System.Linq;

namespace LmpClient.Systems.Scenario
{
    public class ScenarioMessageHandler : SubSystem<ScenarioSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is ScenarioBaseMsgData msgData)) return;

            switch (msgData.ScenarioMessageType)
            {
                case ScenarioMessageType.Data:
                    QueueAllReceivedScenarios(msgData);
                    break;
                case ScenarioMessageType.Proto:
                    var data = (ScenarioProtoMsgData)msgData;
                    QueueScenarioBytes(data.ScenarioData.Module, data.ScenarioData.Data, data.ScenarioData.NumBytes);
                    break;
                default:
                    throw new ArgumentOutOfRangeException();
            }
        }

        private static void QueueAllReceivedScenarios(ScenarioBaseMsgData msgData)
        {
            var data = (ScenarioDataMsgData)msgData;
            if (ScenarioSyncDiagnostics.Enabled)
            {
                var totalBytes = 0;
                for (var i = 0; i < data.ScenarioCount; i++)
                    totalBytes += data.ScenariosData[i]?.NumBytes ?? 0;

                var modules = string.Join(", ", Enumerable.Range(0, data.ScenarioCount)
                    .Select(i => data.ScenariosData[i] == null
                        ? "(null)"
                        : $"{data.ScenariosData[i].Module}={data.ScenariosData[i].NumBytes}"));
                ScenarioSyncDiagnostics.ReplyReceived(data.ScenarioCount, totalBytes, modules);
            }

            for (var i = 0; i < data.ScenarioCount; i++)
            {
                QueueScenarioBytes(data.ScenariosData[i].Module, data.ScenariosData[i].Data, data.ScenariosData[i].NumBytes);
            }

            if (MainSystem.NetworkState < ClientState.ScenariosSynced)
                MainSystem.NetworkState = ClientState.ScenariosSynced;
        }

        private static void QueueScenarioBytes(string scenarioModule, byte[] scenarioData, int numBytes)
        {
            var scenarioNode = scenarioData.DeserializeToConfigNode(numBytes);
            if (scenarioNode != null)
            {
                if (scenarioModule == "ContractSystem")
                {
                    var contracts = scenarioNode.GetNode("CONTRACTS")?.GetNodes("CONTRACT") ?? new ConfigNode[0];
                    var finishedContracts = scenarioNode.GetNode("CONTRACTS_FINISHED")?.GetNodes("CONTRACT") ?? new ConfigNode[0];
                    // FORK: lmp-cs15 (14) -- N30: stock keeps finished contracts as CONTRACT_FINISHED inside CONTRACTS (the
                    //   server's file holds them so); CONTRACTS_FINISHED is an older LMP layout. Count and list both.
                    var stockFinished = scenarioNode.GetNode("CONTRACTS")?.GetNodes("CONTRACT_FINISHED") ?? new ConfigNode[0];
                    if (stockFinished.Length > 0)
                    {
                        var all = new ConfigNode[finishedContracts.Length + stockFinished.Length];
                        finishedContracts.CopyTo(all, 0);
                        stockFinished.CopyTo(all, finishedContracts.Length);
                        finishedContracts = all;
                    }
                    LunaLog.Log($"[ShareContracts]: Received ContractSystem from server — {contracts.Length} in CONTRACTS, {finishedContracts.Length} finished ({stockFinished.Length} as CONTRACT_FINISHED, {finishedContracts.Length - stockFinished.Length} in CONTRACTS_FINISHED).");
                    foreach (var contract in contracts)
                    {
                        LunaLog.Log($"[ShareContracts]: Contract - GUID: {contract.GetValue("guid")} | Type: {contract.GetValue("type")} | State: {contract.GetValue("state")}");
                    }
                    foreach (var contract in finishedContracts)
                    {
                        LunaLog.Log($"[ShareContracts]: Finished Contract - GUID: {contract.GetValue("guid")} | Type: {contract.GetValue("type")} | State: {contract.GetValue("state")}");
                    }

                    // Capture all Offered GUIDs and their full ConfigNodes from the server snapshot.
                    // GUIDs are used by the ContractOffered guard to prevent re-fired onOffered
                    // events from withdrawing valid server contracts.
                    // Full nodes are injected into ContractPreLoader so KSPCF's patched
                    // GenerateContracts can restore all server contracts when it runs (triggered
                    // by CC's onContractsLoaded handler).  Without them, KSPCF treats every
                    // server contract as unlisted and clears them, leaving 0 Available.
                    var offeredGuids = new System.Collections.Generic.List<string>();
                    var offeredNodes = new System.Collections.Generic.List<ConfigNode>();
                    foreach (var contract in contracts)
                    {
                        if (contract.GetValue("state") == "Offered")
                        {
                            var guid = contract.GetValue("guid");
                            if (!string.IsNullOrEmpty(guid))
                            {
                                offeredGuids.Add(guid);
                                offeredNodes.Add(contract);
                            }
                        }
                    }
                    LunaLog.Log($"[ShareContracts]: Captured {offeredGuids.Count} Offered GUIDs and full nodes from server snapshot.");
                    ShareContracts.ShareContractsSystem.Singleton?.SetServerOfferedContractGuids(offeredGuids);
                    ShareContracts.ShareContractsSystem.Singleton?.SetServerOfferedContractNodes(offeredNodes);
                }
                var entry = new ScenarioEntry
                {
                    ScenarioModule = scenarioModule,
                    ScenarioNode = scenarioNode
                };
                System.ScenarioQueue.Enqueue(entry);
            }
            else
            {
                LunaLog.LogError($"[LMP]: Scenario data has been lost for {scenarioModule}");
                byte[] rawCopy = null;
                if (scenarioData != null && numBytes > 0)
                {
                    var len = global::System.Math.Min(numBytes, scenarioData.Length);
                    rawCopy = new byte[len];
                    global::System.Buffer.BlockCopy(scenarioData, 0, rawCopy, 0, len);
                }

                System.ScenarioQueue.Enqueue(new ScenarioEntry
                {
                    ScenarioModule = scenarioModule,
                    ScenarioNode = null,
                    RawScenarioBytes = rawCopy,
                    RawNumBytes = numBytes
                });
            }
        }
    }
}//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-07 - lmp-cs15 (14): N30, the receive line counted finished contracts only in
//   CONTRACTS_FINISHED (an older LMP layout); the server keeps them as stock does,
//   CONTRACT_FINISHED inside CONTRACTS, so every join read "0 in CONTRACTS_FINISHED".
//   Both are now counted and listed. Log only: what the game loads is unchanged.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
