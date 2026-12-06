using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Universe;
using LmpCommon.Message.Interface;

namespace LmpClient.Systems.UniverseQuery
{
    // FORK: lmp-cs24 -- sends a universe query (a new file)
    public class UniverseQueryMessageSender : SubSystem<UniverseQuerySystem>, IMessageSender
    {
        public void SendMessage(IMessageData msg)
        {
            TaskFactory.StartNew(() => NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<UniverseCliMsg>(msg)));
        }

        public void SendRequest(int requestId, string sections)
        {
            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<UniverseRequestMsgData>();
            msgData.RequestId = requestId;
            msgData.Sections = sections ?? string.Empty;
            SendMessage(msgData);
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
// 2026-12-06 - lmp-cs24: the server's universe as a query point (a new file).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs24-universe-query.md
//   A game asks the server for its record of the universe (craft, kerbals, times, locks,
//   players) over the LMP connection (Chris: "the master is always available ... the
//   final place of information"; the owner's choice: the server's record).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
