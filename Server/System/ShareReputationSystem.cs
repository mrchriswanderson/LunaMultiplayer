using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.System.Scenario;

namespace Server.System
{
    public static class ShareReputationSystem
    {
        public static void ReputationReceived(ClientStructure client, ShareProgressReputationMsgData data)
        {
            LunaLog.Debug($"Reputation received: {data.Reputation} Reason: {data.Reason}");

            // FORK: lmp-cs15 (7) -- a game that sent its change: added to the shared total, the total sent to every game,
            //   the sender included (P3, S2). An older game's total is relayed as upstream does
            if (!double.IsNaN(data.Change) && ScenarioDataUpdater.AddToValue("Reputation", "rep", data.Change, out var total))
            {
                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<ShareProgressReputationMsgData>();
                msgData.Reputation = (float)total;
                msgData.Reason = data.Reason;
                msgData.Change = double.NaN;
                MessageQueuer.SendToAllClients<ShareProgressSrvMsg>(msgData);
                LunaLog.Debug($"Reputation: {client.PlayerName} {data.Change:+0.##;-0.##} ({data.Reason}), total {total:0.##}");
                return;
            }

            //send the reputation update to all other clients
            MessageQueuer.RelayMessage<ShareProgressSrvMsg>(client, data);
            ScenarioDataUpdater.WriteReputationDataToFile(data.Reputation);
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-07 - lmp-cs15 (7): reputation changes added in order (P3, S2).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   A message with Change is added to the Reputation scenario's "rep" under its lock and the
//   new total sent to every game, the sender included; one without (an older game) is
//   relayed and written as upstream does.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
