using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using System.Linq;

namespace Server.System
{
    public class WarpSystemSender
    {
        public static void SendAllSubspaces(ClientStructure client)
        {
            LunaLog.Debug($"Sending {client.PlayerName} {WarpContext.Subspaces.Count} possible subspaces");

            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<WarpSubspacesReplyMsgData>();

            // FORK: R4-235 (r4) -- a player that left a crewed craft in flight starts at the time it left: a subspace made for it,
            // with its own name in it (the client starts in the subspace that lists it, else the newest)
            var rejoin = RejoinTimeSystem.RejoinSubspace(client);

            var subspaces = WarpContext.Subspaces.ToArray().Select(s =>
            {
                var players = ClientRetriever.GetAuthenticatedClients()
                    .Where(c => !Equals(c, client) && c.Subspace == s.Key)
                    .Select(c => c.PlayerName)
                    .ToArray();
                if (s.Key == rejoin) players = players.Concat(new[] { client.PlayerName }).ToArray();

                return new SubspaceInfo
                {
                    PlayerCount = players.Length,
                    Players = players,
                    SubspaceKey = s.Key,
                    SubspaceTime = s.Value.Time
                };
            }).ToArray();


            msgData.Subspaces = subspaces;
            msgData.SubspaceCount = subspaces.Length;

            MessageQueuer.SendToClient<WarpSrvMsg>(client, msgData);
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-13 - R4-235: SendAllSubspaces (the join's subspace list) first asks
//   RejoinTimeSystem for a subspace at the time this player left a crewed craft in flight,
//   and lists the player in it, so the client starts there.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
