using LmpCommon;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Handshake;
using LmpCommon.Message.Data.PlayerConnection;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Plugin;
using Server.Server;

namespace Server.System
{
    public partial class HandshakeSystem
    {
        public void HandleHandshakeRequest(ClientStructure client, HandshakeRequestMsgData data)
        {
            var valid = CheckServerFull(client, out var reason);
            valid &= valid && CheckGameRelease(client, data, out reason); // FORK: R4-30 (r4) (HandshakeSystemValidator.cs)
            valid &= valid && CheckWarpProtocol(client, data, out reason); // FORK: lmp-cs41 (4) -- a game without warp turns, when the server needs them
            valid &= valid && CheckUsernameLength(client, data.PlayerName, out reason);
            valid &= valid && CheckUsernameCharacters(client, data.PlayerName, out reason);
            valid &= valid && CheckPlayerIsAlreadyConnected(client, data.PlayerName, out reason);
            valid &= valid && CheckUsernameIsReserved(client, data.PlayerName, out reason);
            valid &= valid && CheckPlayerIsBanned(client, data.UniqueIdentifier, out reason);
            valid &= valid && CheckSpectatorAllowed(client, data.Role, out reason); // FORK: lmp-cs20 (6)
            // FORK: lmp-cs20 (6) -- a spectator joins while the master is away: it changes nothing the master would verify
            valid &= valid && (PlayerRoles.IsSpectator(data.Role) || CheckMasterIsOnline(client, data.PlayerName, out reason)); // FORK: lmp-cs15 (2) (notes in HandshakeSystemValidator.cs)

            if (!valid)
            {
                LunaLog.Normal($"Client {data.PlayerName} ({data.UniqueIdentifier}) failed to handshake: {reason}. Disconnecting");
                client.DisconnectClient = true;
                ClientConnectionHandler.DisconnectClient(client, reason);
            }
            else
            {
                client.PlayerName = data.PlayerName;
                client.UniqueIdentifier = data.UniqueIdentifier;
                client.KspVersion = string.IsNullOrWhiteSpace(data.KspVersion) ? "Unknown" : data.KspVersion;
                client.LmpVersion = $"{data.MajorVersion}.{data.MinorVersion}.{data.BuildVersion}";
                client.Role = PlayerRoles.IsSpectator(data.Role) ? PlayerRoles.Spectator : PlayerRoles.Full; // FORK: lmp-cs20 (6)
                client.Authenticated = true;

                LmpPluginHandler.FireOnClientAuthenticated(client);

                LunaLog.Normal($"Client {data.PlayerName} ({data.UniqueIdentifier}) handshake successful, LMP Version: {client.LmpVersion}, KSP Version: {client.KspVersion}, role: {client.Role}"); // FORK: lmp-cs20 (6)

                // FORK: R4-30 (r4) -- the game's build in the log at each join, and a warning to both sides when its
                // release or build is not the server's
                LunaLog.Normal($"Client {data.PlayerName} game build: {(string.IsNullOrEmpty(data.ForkBuild) ? "not reported (older than r4, or upstream LMP)" : data.ForkBuild)}");
                var versionNote = GameVersionNote(data);
                if (!string.IsNullOrEmpty(versionNote))
                    LunaLog.Warning($"Client {data.PlayerName}: {versionNote}");

                HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.HandshookSuccessfully, "success", versionNote); // FORK: R4-30 (r4)
                LockSystemSender.MasterJoined(client); // FORK: lmp-cs15 (3) (notes in LockSystemSender.cs)

                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<PlayerConnectionJoinMsgData>();
                msgData.PlayerName = client.PlayerName;
                MessageQueuer.RelayMessage<PlayerConnectionSrvMsg>(client, msgData);

                LunaLog.Debug($"Online Players: {ServerContext.PlayerCount}, connected: {ClientRetriever.GetClients().Length}");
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
// 2026-12-07 - lmp-cs20 (6): the role checked and kept at the handshake.
//   Change set lmp-cs20
//   AllowSpectators checked (CheckSpectatorAllowed); the role stored on ClientStructure
//   and written in the handshake's log line. A spectator is not refused while the
//   master is away (lmp-cs15 S11): it changes nothing the master would verify.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (4) CheckWarpProtocol after the release check: GeneralSettings MinimumWarpProtocol
//   (notes in HandshakeSystemValidator.cs).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
