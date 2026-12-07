using LmpCommon.Message.Data.Chat;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Log;
using Server.Message.Base;
using Server.Server;
using Server.System;

namespace Server.Message
{
    public class ChatMsgReader : ReaderBase
    {
        public override void HandleMessage(ClientStructure client, IClientMessageBase message)
        {
            var messageData = (ChatMsgData)message.Data;
            if (messageData.From != client.PlayerName) return;

            // FORK: lmp-cs27 (5) -- "/stay ..." in the chat opens or ends the player's no-warp window (not relayed as typed)
            if (messageData.Text != null && (messageData.Text == "/stay" || messageData.Text.StartsWith("/stay ")))
            {
                LunaLog.ChatMessage($"{messageData.From}: {messageData.Text}");
                WarpGateSystem.FromChat(client, messageData.Text.Trim());
                return;
            }

            if (messageData.Relay)
            {
                MessageQueuer.SendToAllClients<ChatSrvMsg>(messageData);
                LunaLog.ChatMessage($"{messageData.From}: {messageData.Text}");
            }
            else //Is a PM to server msg
            {
                LunaLog.Warning($"{messageData.From}: {messageData.Text}");
            }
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
// 2026-12-06 - lmp-cs27: the warp gate.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs27-warp-gate.md
//   (5) A chat line "/stay ..." goes to WarpGateSystem.FromChat; the server answers in chat.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
