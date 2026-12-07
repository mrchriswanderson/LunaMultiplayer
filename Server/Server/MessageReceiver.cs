using Lidgren.Network;
using LmpCommon;
using LmpCommon.Enums;
using LmpCommon.Message.Interface;
using LmpCommon.Time;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Message;
using Server.Message.Base;
using Server.Plugin;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;

namespace Server.Server
{
    public class MessageReceiver
    {
        #region Handlers

        private static readonly Dictionary<ClientMessageType, ReaderBase> HandlerDictionary = new Dictionary
            <ClientMessageType, ReaderBase>
        {
            [ClientMessageType.Admin] = new AdminMsgReader(),
            [ClientMessageType.Handshake] = new HandshakeMsgReader(),
            [ClientMessageType.Chat] = new ChatMsgReader(),
            [ClientMessageType.PlayerStatus] = new PlayerStatusMsgReader(),
            [ClientMessageType.PlayerColor] = new PlayerColorMsgReader(),
            [ClientMessageType.Scenario] = new ScenarioDataMsgReader(),
            [ClientMessageType.Kerbal] = new KerbalMsgReader(),
            [ClientMessageType.Settings] = new SettingsMsgReader(),
            [ClientMessageType.Vessel] = new VesselMsgReader(),
            [ClientMessageType.CraftLibrary] = new CraftLibraryMsgReader(),
            [ClientMessageType.Flag] = new FlagSyncMsgReader(),
            [ClientMessageType.Motd] = new MotdMsgReader(),
            [ClientMessageType.Universe] = new UniverseMsgReader(), // FORK: lmp-cs24 -- the universe query
            [ClientMessageType.Warp] = new WarpControlMsgReader(),
            [ClientMessageType.Lock] = new LockSystemMsgReader(),
            [ClientMessageType.Mod] = new ModDataMsgReader(),
            [ClientMessageType.Groups] = new GroupMsgReader(),
            [ClientMessageType.Facility] = new FacilityMsgReader(),
            [ClientMessageType.Screenshot] = new ScreenshotMsgReader(),
            [ClientMessageType.ShareProgress] = new ShareProgressMsgReader(),
        };

        #endregion

        public void ReceiveCallback(ClientStructure client, NetIncomingMessage msg)
        {
            if (client == null || msg.LengthBytes <= 1) return;

            if (client.ConnectionStatus == ConnectionStatus.Connected)
                client.LastReceiveTime = ServerContext.ServerClock.ElapsedMilliseconds;

            var message = DeserializeMessage(msg);
            if (message == null) return;

            LmpPluginHandler.FireOnMessageReceived(client, message);
            //A plugin has handled this message and requested suppression of the default behavior
            if (message.Handled) return;

            if (message.VersionMismatch)
            {
                MessageQueuer.SendConnectionEnd(client, $"Version mismatch: Your version ({message.Data.MajorVersion}.{message.Data.MinorVersion}.{message.Data.BuildVersion}) " +
                                                        $"does not match the server version: {LmpVersioning.CurrentVersion}.");
                return;
            }

            //Clients can only send HANDSHAKE until they are Authenticated.
            if (!client.Authenticated && message.MessageType != ClientMessageType.Handshake)
            {
                MessageQueuer.SendConnectionEnd(client, $"You must authenticate before sending a {message.MessageType} message");
                return;
            }

            // FORK: lmp-cs20 (7) -- the one server check for spectators: what a spectator may not send (PlayerRoles,
            // the same list the game keeps to) is dropped here, before any system sees it, so a modified game cannot
            // get round the role; one log line per player and family, at most once a minute
            if (client.IsSpectator)
            {
                var family = PlayerRoles.RefusedForSpectator(message);
                if (family != null)
                {
                    LogSpectatorRefusal(client, family);
                    message.Recycle();
                    return;
                }
            }

            //Handle the message
            try
            {
                HandlerDictionary[message.MessageType].HandleMessage(client, message);
            }
            catch (Exception e)
            {
                LunaLog.Error($"Error handling a message from {client.PlayerName}! {e}");
            }
        }

        // FORK: lmp-cs20 (7) -- "player|family" -> (last logged, dropped since): one line a minute per player and family
        private static readonly ConcurrentDictionary<string, Tuple<long, int>> SpectatorRefusals = new ConcurrentDictionary<string, Tuple<long, int>>();

        private static void LogSpectatorRefusal(ClientStructure client, string family)
        {
            var now = ServerContext.ServerClock.ElapsedMilliseconds;
            var key = client.PlayerName + "|" + family;
            var logged = false;
            var dropped = 0;
            SpectatorRefusals.AddOrUpdate(key,
                k => { logged = true; dropped = 1; return Tuple.Create(now, 0); },
                (k, old) =>
                {
                    if (now - old.Item1 < 60000) return Tuple.Create(old.Item1, old.Item2 + 1);
                    logged = true;
                    dropped = old.Item2 + 1;
                    return Tuple.Create(now, 0);
                });
            if (logged)
                LunaLog.Warning($"Spectator {client.PlayerName} sent {family}: dropped (a spectator never changes the universe; {dropped} in the last minute)");
        }

        private static IClientMessageBase DeserializeMessage(NetIncomingMessage msg)
        {
            try
            {
                return ServerContext.ClientMessageFactory.Deserialize(msg, LunaNetworkTime.UtcNow.Ticks) as IClientMessageBase;
            }
            catch (Exception e)
            {
                LunaLog.Error($"Error deserializing message! {e}");
                return null;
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
// 2026-12-06 - lmp-cs24: the server's universe as a query point.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs24-universe-query.md
//   UniverseMsgReader answers a game's universe query.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs20 (7): the server's one check for spectators.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs20-spectator.md
//   A spectator's message that PlayerRoles.RefusedForSpectator names (vessels but Sync,
//   lock acquires but Spectator, a new subspace or warping time, scenarios, kerbals,
//   facilities, career shares) is dropped before any system sees it; one warning per
//   player and family a minute, with the count dropped.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
