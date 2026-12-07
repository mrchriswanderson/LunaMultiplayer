using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;

namespace Server.System
{
    public class WarpSystemReceiver
    {
        private static readonly object CreateSubspaceLock = new object();

        public void HandleNewSubspace(ClientStructure client, WarpNewSubspaceMsgData message)
        {
            lock (CreateSubspaceLock)
            {
                if (message.PlayerCreator != client.PlayerName) return;

                LunaLog.Debug($"{client.PlayerName} created the new subspace '{WarpContext.NextSubspaceId}'");

                // Snapshot the server's latest subspace time before adding ours so we can attribute any
                // forward advancement of the server clock to the player who created this subspace.
                var previousLatestSubspaceTime = WarpContext.LatestSubspace.Time;

                // FORK: lmp-cs27 (19) -- the server's own guard: a warp made while the hold is on or a no-warp window is open
                // (a client that refused nothing: an old build, a key path not caught) gains no time: its subspace is held to
                // the newest time
                var shut = WarpGateSystem.WhyNoWarp();
                if (shut != null && WarpGateSystem.WarpBeganWhileShut(client.PlayerName) && message.ServerTimeDifference > previousLatestSubspaceTime) // FORK: lmp-cs27 (23)
                {
                    LunaLog.Warning($"Warp gate: {client.PlayerName} began a warp while {shut}: its new subspace is held to the newest time " +
                                    $"({(message.ServerTimeDifference - previousLatestSubspaceTime):F1} s refused)");
                    message.ServerTimeDifference = previousLatestSubspaceTime;
                }

                //Create Subspace
                WarpContext.Subspaces.TryAdd(WarpContext.NextSubspaceId, new Subspace(WarpContext.NextSubspaceId, message.ServerTimeDifference, client.PlayerName));

                //Tell all Clients about the new Subspace
                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<WarpNewSubspaceMsgData>();
                msgData.ServerTimeDifference = message.ServerTimeDifference;
                msgData.PlayerCreator = message.PlayerCreator;
                msgData.SubspaceKey = WarpContext.NextSubspaceId;

                MessageQueuer.SendToAllClients<WarpSrvMsg>(msgData);
                WarpContext.NextSubspaceId++;

                // The server's latest time only advances when this new subspace is more future than every
                // existing one; that is the moment when the operator-visible "server warps forward to match
                // a player" event has occurred. Charge the delta to the creator's allotment.
                var deltaSeconds = message.ServerTimeDifference - previousLatestSubspaceTime;
                WarpAllotmentTracker.RecordWarp(client.UniqueIdentifier, client.PlayerName, deltaSeconds);
            }

            // FORK: lmp-cs16 (7) -- a newer subspace: everyone behind it is moved forward (outside the lock: the
            // creator is placed in it by its own ChangeSubspace, which pushes again)
            ForcedSyncSystem.PushLagging($"{client.PlayerName} moved time forward");
        }

        public void HandleChangeSubspace(ClientStructure client, WarpChangeSubspaceMsgData message)
        {
            if (message.PlayerName != client.PlayerName) return;

            var oldSubspace = client.Subspace;
            var newSubspace = message.Subspace;

            if (oldSubspace != newSubspace)
            {
                if (newSubspace < 0)
                    LunaLog.Debug($"{client.PlayerName} is warping");
                else if (WarpContext.Subspaces[newSubspace].Creator != client.PlayerName)
                    LunaLog.Debug($"{client.PlayerName} synced with subspace '{message.Subspace}' created by {WarpContext.Subspaces[newSubspace].Creator}");

                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<WarpChangeSubspaceMsgData>();
                msgData.PlayerName = client.PlayerName;
                msgData.Subspace = message.Subspace;

                MessageQueuer.RelayMessage<WarpSrvMsg>(client, msgData);

                // FORK: lmp-cs27 (8) -- a warp starting (-1) or ending: one warp at a time
                WarpGateSystem.SubspaceChanged(client, newSubspace);

                if (newSubspace != -1)
                {
                    client.Subspace = newSubspace;

                    //Try to remove their old subspace
                    WarpSystem.RemoveSubspace(oldSubspace);

                    // FORK: lmp-cs16 (8) -- a client that lands behind the newest subspace (a join, a sync to an older one)
                    // is told to move forward; one that made the newest moves the others
                    ForcedSyncSystem.PushLagging($"{client.PlayerName} is in subspace {newSubspace}");
                }
            }
        }

        public void HandleWarpingTime(ClientStructure client, WarpingTimeMsgData message)
        {
            if (message.PlayerName != client.PlayerName) return;

            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<WarpingTimeMsgData>();
            msgData.PlayerName = message.PlayerName;
            msgData.ServerTimeDifference = message.ServerTimeDifference;

            MessageQueuer.RelayMessage<WarpSrvMsg>(client, msgData);
        }

        public void HandleSubspaceRequest(ClientStructure client)
        {
            lock (CreateSubspaceLock)
            {
                WarpSystemSender.SendAllSubspaces(client);
            }
            // FORK: lmp-cs27 (8) -- the warp gate's state, at the join
            WarpGateSystem.SendTo(client);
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
// 2026-12-06 - lmp-cs16: the master keeps time (phase A, forced sync).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs16-master-time-authority.md
//   (7) After a new subspace is made, and (8) after a client changes subspace,
//   ForcedSyncSystem.PushLagging tells every client behind the newest subspace to move.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: the warp gate.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs27-warp-gate.md
//   (8) A warp starting or ending goes to WarpGateSystem (one warp at a time); the gate's
//   state is sent with the subspaces at a join.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27 (19): a new subspace made while the gate is shut (the hold or a window)
//   is held to the newest time, so a warp the client did not refuse gains nothing (the
//   server's own guard; G3 on 8801 showed a client path that skipped the refusal).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
