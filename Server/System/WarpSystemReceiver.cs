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
                // FORK: lmp-cs41 (8) -- per player: the hold, another's window (not its own: R4-126), another's warp turn, another
                // player warping; only where the games are told the gate (WarpGateSystem.Active)
                var shut = WarpGateSystem.Active ? WarpGateSystem.WhyNoWarp(client.PlayerName) : null;
                if (shut != null && WarpGateSystem.WarpBeganWhileShut(client.PlayerName) && message.ServerTimeDifference > previousLatestSubspaceTime) // FORK: lmp-cs27 (23)
                {
                    shut = ForLog(shut, client.PlayerName); // FORK: lmp-cs41 (21) -- the reason in the log's words (test-14 F2)
                    LunaLog.Warning($"Warp gate: {client.PlayerName} began a warp while {shut}: its new subspace is held to the newest time " +
                                    $"({(message.ServerTimeDifference - previousLatestSubspaceTime):F1} s refused)");
                    // FORK: lmp-cs41 (12) -- the warp log
                    WarpTurnSystem.Log("clamp", client.PlayerName, "began a warp while " + shut + ": " +
                                       TimeKeeperSystem.Fmt(message.ServerTimeDifference - previousLatestSubspaceTime) + " s refused");
                    message.ServerTimeDifference = previousLatestSubspaceTime;
                }

                // FORK: lmp-cs41 (28) -- phase 2: no warp passes a shared alarm: its new time is held to 60 s before the first alarm
                // it would pass (every warp, its owner's too: R8; a client of this phase eases down before it by itself)
                if (WarpGateSystem.Active)
                {
                    var clock = TimeKeeperSystem.LatestUt() - previousLatestSubspaceTime;
                    // FORK: R4-245 (r4) -- not to an alarm this warp had already passed when it was set (no jump back in time)
                    var cutUt = WarpAlarmSystem.CutAt(clock + previousLatestSubspaceTime, clock + message.ServerTimeDifference, client.PlayerName, out var alarm, out var skipped);
                    foreach (var s in skipped)
                    {
                        LunaLog.Warning($"Warp alarm: {client.PlayerName}'s warp is not held back to {WarpAlarmSystem.Describe(s)}: its game had passed it when it was set");
                        WarpTurnSystem.Log("alarm", client.PlayerName, "warp not held back to " + WarpAlarmSystem.Describe(s) + ": its game had passed it when it was set");
                    }
                    if (alarm != null)
                    {
                        LunaLog.Warning($"Warp alarm: {client.PlayerName}'s warp is held to UT {TimeKeeperSystem.Fmt(cutUt)}, {WarpAlarmSystem.LeadSeconds} s before {WarpAlarmSystem.Describe(alarm)}");
                        WarpTurnSystem.Log("clamp", client.PlayerName, "warp held to " + WarpAlarmSystem.LeadSeconds + " s before " + WarpAlarmSystem.Describe(alarm) + ": " +
                                           TimeKeeperSystem.Fmt(clock + message.ServerTimeDifference - cutUt) + " s refused");
                        message.ServerTimeDifference = cutUt - clock;
                    }
                }

                // FORK: lmp-cs41 (35) -- R11b's guard: no game gains time past a missed checkpoint (its limit has slack for a checkpoint's
                // delay; time gained with nobody else online is never refused)
                var ceiling = WarpCheckpointSystem.Ceiling(client.PlayerName);
                if (!double.IsNaN(ceiling) && message.ServerTimeDifference > global::System.Math.Max(ceiling, previousLatestSubspaceTime))
                {
                    var heldTo = global::System.Math.Max(ceiling, previousLatestSubspaceTime);
                    LunaLog.Warning($"Warp checkpoint: {client.PlayerName}'s warp went past a checkpoint: its new subspace is held to " +
                                    $"{TimeKeeperSystem.Fmt(heldTo)} ({TimeKeeperSystem.Fmt(message.ServerTimeDifference - heldTo)} s refused)");
                    WarpTurnSystem.Log("clamp", client.PlayerName, "warp went past a checkpoint: " +
                                       TimeKeeperSystem.Fmt(message.ServerTimeDifference - heldTo) + " s refused");
                    message.ServerTimeDifference = heldTo;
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

                // FORK: lmp-cs41 (12) -- the warp log: each time the newest time moves forward, by whom and how far
                if (deltaSeconds > 0)
                    WarpTurnSystem.Log("warp", client.PlayerName, "+" + TimeKeeperSystem.Fmt(deltaSeconds) + " s: the newest time is UT " +
                                       TimeKeeperSystem.Fmt(TimeKeeperSystem.LatestUt()) + " (subspace " + (WarpContext.NextSubspaceId - 1) + ")");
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
                WarpAlarmSystem.WarpChanged(client.PlayerName); // FORK: R4-245 (r4) -- its reported times and passed alarms go

                if (newSubspace != -1)
                {
                    client.Subspace = newSubspace;
                    RejoinTimeSystem.InSubspace(client.PlayerName); // FORK: R4-235 (r4) -- no longer warping

                    //Try to remove their old subspace
                    WarpSystem.RemoveSubspace(oldSubspace);

                    // FORK: lmp-cs16 (8) -- a client that lands behind the newest subspace (a join, a sync to an older one)
                    // is told to move forward; one that made the newest moves the others
                    ForcedSyncSystem.PushLagging($"{client.PlayerName} is in subspace {newSubspace}");
                }
            }
        }

        // FORK: lmp-cs41 (21) -- the gate's reason is written to the player ("you are queued 1st"); the server log and the warp log
        // name the player instead (a warp-turn test: the log read "<player> began a warp while ...: you are queued 1st")
        private static string ForLog(string why, string player)
        {
            if (string.IsNullOrEmpty(why)) return why;
            return why.Replace(": you are queued ", ": " + player + " is queued ").Replace(": /warp turn queues you", ": " + player + " was not queued");
        }

        public void HandleWarpingTime(ClientStructure client, WarpingTimeMsgData message)
        {
            if (message.PlayerName != client.PlayerName) return;

            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<WarpingTimeMsgData>();
            msgData.PlayerName = message.PlayerName;
            msgData.ServerTimeDifference = message.ServerTimeDifference;
            WarpCheckpointSystem.WarpingTime(message.PlayerName, message.ServerTimeDifference); // FORK: lmp-cs41 (34) -- R11b: game time gained
            RejoinTimeSystem.Warping(message.PlayerName, message.ServerTimeDifference); // FORK: R4-235 (r4) -- a warping game's time, for a leave
            WarpAlarmSystem.WarpingTime(message.PlayerName, TimeKeeperSystem.ServerClock() + message.ServerTimeDifference); // FORK: R4-245 (r4) -- its UT now

            MessageQueuer.RelayMessage<WarpSrvMsg>(client, msgData);
        }

        // FORK: lmp-cs41 (16) -- a game's warp state: while busy (a program or flight plan runs) its warp turn does not end for
        // lack of warps (the hold fields are for a later phase)
        public void HandleState(ClientStructure client, WarpStateMsgData message)
        {
            if (message.PlayerName != client.PlayerName) return;
            WarpTurnSystem.SetBusy(client.PlayerName, message.Busy);
            // FORK: lmp-cs41 (25) -- phase 3: the flight hold the game reports for the craft it flies (never from a spectator)
            WarpTurnSystem.SetHold(client.PlayerName, message.HoldOn && !client.IsSpectator, message.HoldReason);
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
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs16: the master keeps time (phase A, forced sync).
//   Change set lmp-cs16
//   (7) After a new subspace is made, and (8) after a client changes subspace,
//   ForcedSyncSystem.PushLagging tells every client behind the newest subspace to move.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: the warp gate.
//   Change set lmp-cs27
//   (8) A warp starting or ending goes to WarpGateSystem (one warp at a time); the gate's
//   state is sent with the subspaces at a join.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27 (19): a new subspace made while the gate is shut (the hold or a window)
//   is held to the newest time, so a warp the client did not refuse gains nothing (the
//   server's own guard; a test showed a client path that skipped the refusal).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (8) The guard asks WarpGateSystem.WhyNoWarp(player): a warp begun during another
//   player's turn (or while another warps) gains no time either, and a window's owner
//   keeps the time of its own warp (R4-126). Only where the games are told the gate.
//   (12) The warp log: each clamp, and each time the newest time moves forward.
//   (16) HandleState: a game's busy report goes to WarpTurnSystem.SetBusy.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 3): HandleState passes the flight hold to
//   WarpTurnSystem.SetHold (never a spectator's). Change set lmp-cs41 (25).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 2): the subspace guard holds a warp's new time to 60 s
//   before the first shared alarm it would pass (every warp, its owner's too: R8).
//   Change set lmp-cs41 (28).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (35): R11b's guard: a new subspace is held to
//   WarpCheckpointSystem.Ceiling (a checkpoint's limit plus slack, only while another game
//   is online), with a warning and a warp-log "clamp" line.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - R4-235: a warping game's reported time is kept for a leave
//   (RejoinTimeSystem.Warping), dropped when it is in a subspace again (InSubspace).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - R4-245: a warping game's reported time also goes to WarpAlarmSystem (as a UT:
//   the server clock plus its difference), a subspace change drops it, and the alarm guard of a
//   new subspace skips an alarm the creator's warp had already passed when it was set (logged).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
