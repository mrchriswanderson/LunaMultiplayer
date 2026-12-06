using LmpCommon.Message.Data.Universe;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Message.Base;
using Server.Server;
using Server.System;
using System;

namespace Server.Message
{
    // FORK: lmp-cs24 -- a game asks for the server's record of the universe; the reply goes to that game only
    // (a new file)
    public class UniverseMsgReader : ReaderBase
    {
        public override void HandleMessage(ClientStructure client, IClientMessageBase message)
        {
            if (!(message.Data is UniverseRequestMsgData request))
            {
                message.Recycle();
                return;
            }
            var requestId = request.RequestId;
            var sections = request.Sections;
            message.Recycle();

            string json;
            try
            {
                json = UniverseQuerySystem.Build(sections);
            }
            catch (Exception e)
            {
                LunaLog.Error($"Universe query from {client.PlayerName} failed: {e.Message}");
                json = "{\"error\":\"the server could not build its record\"}";
            }

            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<UniverseReplyMsgData>();
            msgData.RequestId = requestId;
            msgData.Json = json;
            MessageQueuer.SendToClient<UniverseSrvMsg>(client, msgData);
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
