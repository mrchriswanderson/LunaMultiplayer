using Lidgren.Network;
using LmpClient.Systems.SettingsSys;
using LmpCommon;
using LmpCommon.Enums;
using LmpCommon.Message.Interface;
using LmpCommon.RepoRetrievers;
using LmpCommon.Time;
using System;
using System.Collections.Concurrent;
using System.Net;
using System.Threading;

namespace LmpClient.Network
{
    public class NetworkSender
    {
        public static ConcurrentQueue<IMessageBase> OutgoingMessages { get; set; } = new ConcurrentQueue<IMessageBase>();
        private const int MaxMessagesPerBatch = 128;

        /// <summary>
        /// Main sending thread
        /// </summary>
        public static void SendMain()
        {
            LunaLog.Log("[LMP]: Send thread started");
            try
            {
                while (!NetworkConnection.ResetRequested)
                {
                    var sentAnyMessages = false;
                    var sentMessages = 0;

                    while (sentMessages < MaxMessagesPerBatch && OutgoingMessages.TryDequeue(out var sendMessage))
                    {
                        sentAnyMessages |= SendNetworkMessage(sendMessage);
                        sentMessages++;
                    }

                    if (sentAnyMessages)
                    {
                        NetworkMain.ClientConnection?.FlushSendQueue();
                    }
                    else
                    {
                        Thread.Sleep(SettingsSystem.CurrentSettings.SendReceiveMsInterval);
                    }
                }
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Send thread error: {e}");
            }
            LunaLog.Log("[LMP]: Send thread exited");
        }

        /// <summary>
        /// Adds a new message to the queue
        /// </summary>
        public static void QueueOutgoingMessage(IMessageBase message)
        {
            // FORK: lmp-cs20 (10) -- the game's one check for spectators: every message to the server passes here, so a
            // spectator's game drops what would change the universe (PlayerRoles' list) whichever system made it
            if (SpectatorRole.Refuses(message))
            {
                message.Recycle();
                return;
            }
            OutgoingMessages.Enqueue(message);
        }

        /// <summary>
        /// Sends the network message. It will skip client messages to send when we are not connected,
        /// except if it's directed at master servers, then it will start the NetClient and socket.
        /// </summary>
        private static bool SendNetworkMessage(IMessageBase message)
        {
            message.Data.SentTime = LunaNetworkTime.UtcNow.Ticks;
            try
            {
                if (message is IMasterServerMessageBase)
                {
                    if (NetworkMain.ClientConnection.Status == NetPeerStatus.NotRunning)
                    {
                        LunaLog.Log("Starting client to send unconnected message");
                        NetworkMain.ClientConnection.Start();
                    }
                    while (NetworkMain.ClientConnection.Status != NetPeerStatus.Running)
                    {
                        LunaLog.Log("Waiting for client to start up to send unconnected message");
                        // Still trying to start up
                        Thread.Sleep(50);
                    }

                    // FORK: lmp-cs18 (3) -- a master server of our own (CustomMasterServer): the private mode on, so
                    // nothing else is asked of the internet (no GitHub list, no lookup of this machine's address)
                    if (!string.IsNullOrEmpty(SettingsSystem.CurrentSettings.CustomMasterServer) && !MasterServerRetriever.Own)
                        MasterServerRetriever.UseOwn(SettingsSystem.CurrentSettings.CustomMasterServer);

                    IPEndPoint[] masterServers;
                    if (string.IsNullOrEmpty(SettingsSystem.CurrentSettings.CustomMasterServer))
                        masterServers = MasterServerRetriever.MasterServers.GetValues;
                    else
                    {
                        masterServers = new[]
                        {
                            LunaNetUtils.CreateEndpointFromString(SettingsSystem.CurrentSettings.CustomMasterServer)
                        };

                    }
                    foreach (var masterServer in masterServers)
                    {
                        // Don't reuse lidgren messages, it does that on it's own
                        var lidgrenMsg = NetworkMain.ClientConnection.CreateMessage(message.GetMessageSize());

                        message.Serialize(lidgrenMsg);
                        NetworkMain.ClientConnection.SendUnconnectedMessage(lidgrenMsg, masterServer);
                    }
                    message.Recycle();
                    return true;
                }

                if (NetworkMain.ClientConnection == null || NetworkMain.ClientConnection.Status == NetPeerStatus.NotRunning
                    || MainSystem.NetworkState < ClientState.Connected)
                {
                    return false;
                }

                var outgoingMessage = NetworkMain.ClientConnection.CreateMessage(message.GetMessageSize());

                message.Serialize(outgoingMessage);
                NetworkMain.ClientConnection.SendMessage(outgoingMessage, message.NetDeliveryMethod, message.Channel);

                message.Recycle();
                return true;
            }
            catch (Exception e)
            {
                NetworkMain.HandleDisconnectException(e);
                return false;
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
// 2026-12-06 - lmp-cs18: our own master server, nothing asked of the internet.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs18-own-master-server.md
//   With CustomMasterServer set (upstream's setting in settings.xml), the private mode
//   is turned on before the first request to it (MasterServerRetriever.UseOwn).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs20 (10): the game's one check for spectators.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs20-spectator.md
//   QueueOutgoingMessage drops (and recycles) what SpectatorRole.Refuses names (the list
//   in PlayerRoles, shared with the server): every message to the server passes here.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
