using System.Linq;
using LmpCommon;
using LmpCommon.Message.Data.PlayerStatus;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Server;
using LmpCommon.Message.Types;
using Server.Client;
using Server.Context;
using Server.Message.Base;
using Server.Server;

namespace Server.Message
{
    public class PlayerStatusMsgReader : ReaderBase
    {
        public override void HandleMessage(ClientStructure client, IClientMessageBase message)
        {
            var messageData = message.Data as PlayerStatusBaseMsgData;
            switch (messageData?.PlayerStatusMessageType)
            {
                case PlayerStatusMessageType.Request:
                    SendOtherPlayerStatusesToNewPlayer(client);
                    //We don't use this message anymore so we can recycle it
                    message.Recycle();
                    break;
                case PlayerStatusMessageType.Set:
                    var data = (PlayerStatusSetMsgData)messageData;
                    if (data.PlayerStatus.PlayerName != client.PlayerName) return;
                    // FORK: lmp-cs20 (8) -- a spectator's status marked "Spectator - " by the server, so every game's
                    // status window shows the role (an older game too: no new field) whatever the spectator's game sent
                    if (client.IsSpectator) data.PlayerStatus.StatusText = PlayerRoles.SpectatorStatus(data.PlayerStatus.StatusText);

                    client.PlayerStatus.VesselText = data.PlayerStatus.VesselText;
                    client.PlayerStatus.StatusText = data.PlayerStatus.StatusText;
                    MessageQueuer.RelayMessage<PlayerStatusSrvMsg>(client, data);
                    break;
            }
        }

        private static void SendOtherPlayerStatusesToNewPlayer(ClientStructure client)
        {
            var otherClientsStatus = ClientRetriever.GetAuthenticatedClients().Where(c => !Equals(c, client)).Select(c => new PlayerStatusInfo
            {
                PlayerName = c.PlayerName,
                StatusText = c.IsSpectator ? PlayerRoles.SpectatorStatus(c.PlayerStatus.StatusText) : c.PlayerStatus.StatusText, // FORK: lmp-cs20 (8)
                VesselText = c.PlayerStatus.VesselText
            }).ToArray();

            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<PlayerStatusReplyMsgData>();
            msgData.PlayerStatus = otherClientsStatus;
            msgData.PlayerStatusCount = msgData.PlayerStatus.Length;

            MessageQueuer.SendToClient<PlayerStatusSrvMsg>(client, msgData);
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
// 2026-12-07 - lmp-cs20 (8): "Spectator - " in front of a spectator's status.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs20-spectator.md
//   Stamped by the server on the status it relays and on the list a new player gets,
//   so every game's status window shows the role, older games included.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
