using LmpCommon.Message.Data.Chat;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Log;
using Server.Message.Base;
using Server.Server;
using Server.System;
using System;
using System.Collections.Generic;

namespace Server.Message
{
    public class ChatMsgReader : ReaderBase
    {
        // FORK: lmp-cs41 (13) -- the warp commands typed in the chat, by their first word in any case; each gets the words after
        // it and answers the asker (a spectator may list but takes no turn and opens no window)
        private static readonly Dictionary<string, Action<ClientStructure, string>> WarpCommands =
            new Dictionary<string, Action<ClientStructure, string>>(StringComparer.OrdinalIgnoreCase)
            {
                ["/stay"] = WarpGateSystem.FromChat,
                ["/warp"] = WarpTurnSystem.WarpFromChat,
                ["/queue"] = WarpTurnSystem.QueueFromChat,
                ["/time"] = WarpTurnSystem.TimeFromChat,
                ["/warplog"] = WarpTurnSystem.LogFromChat,
                // FORK: lmp-cs41 (28) -- phase 2: shared alarms
                ["/alarm"] = WarpAlarmSystem.FromChat,
                ["/alarms"] = WarpAlarmSystem.ListFromChat
            };

        public override void HandleMessage(ClientStructure client, IClientMessageBase message)
        {
            var messageData = (ChatMsgData)message.Data;
            if (messageData.From != client.PlayerName) return;

            // FORK: lmp-cs27 (5) -- "/stay ..." in the chat opens or ends the player's no-warp window (not relayed as typed)
            // FORK: lmp-cs41 (13) -- and the other warp commands of the table above (not relayed either)
            var text = messageData.Text?.Trim();
            if (!string.IsNullOrEmpty(text) && text[0] == '/')
            {
                var space = text.IndexOf(' ');
                if (WarpCommands.TryGetValue(space < 0 ? text : text.Substring(0, space), out var command))
                {
                    LunaLog.ChatMessage($"{messageData.From}: {messageData.Text}");
                    command(client, space < 0 ? string.Empty : text.Substring(space + 1).Trim());
                    return;
                }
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
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs27: the warp gate.
//   Change set lmp-cs27
//   (5) A chat line "/stay ..." goes to WarpGateSystem.FromChat; the server answers in chat.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (13) The "/stay" special case became a small table of warp commands, matched on the
//   first word in any case: /stay, /warp (alone: this player's turn or place; "turn":
//   ask for the turn; "done": end it or leave the queue), /queue, /time and /warplog [n].
//   Each answers the asker in the chat and is not relayed. The time keeper's /warp stays
//   a console command (WarpCommand).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 2): /alarm and /alarms in the chat's warp commands
//   (WarpAlarmSystem). Change set lmp-cs41 (28).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
