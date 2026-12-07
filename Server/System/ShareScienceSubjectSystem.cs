using LmpCommon.Message.Data.ShareProgress;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.System.Scenario;

namespace Server.System
{
    public static class ShareScienceSubjectSystem
    {
        public static void ScienceSubjectReceived(ClientStructure client, ShareProgressScienceSubjectMsgData data)
        {
            LunaLog.Debug($"Science experiment received: {data.ScienceSubject.Id}");

            // FORK: lmp-cs15 (8) -- S6: a subject holding less collected science than the server's is not stored or relayed;
            //   its sender is sent the server's subject instead (P8: a later, smaller arrival made an experiment's value come back)
            if (!ScenarioDataUpdater.MergeScienceSubject(data.ScienceSubject, out var stored))
            {
                if (stored != null)
                {
                    var reply = ServerContext.ServerMessageFactory.CreateNewMessageData<ShareProgressScienceSubjectMsgData>();
                    reply.ScienceSubject = stored;
                    MessageQueuer.SendToClient<ShareProgressSrvMsg>(client, reply);
                }
                return;
            }

            //send the science subject update to all other clients
            MessageQueuer.RelayMessage<ShareProgressSrvMsg>(client, data);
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
// 2026-12-07 - lmp-cs15 (8): science subjects merged, the larger collected amount kept (S6, P8).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   A subject with less collected science ("sci") than the stored one is neither stored nor
//   relayed; its sender gets the stored subject back. Equal or more: stored and relayed as
//   upstream (stored now in order, on the message thread, not on a background task).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
