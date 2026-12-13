using System.Collections.Concurrent;
using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Interface;
using LmpCommon.Message.Types;

namespace LmpClient.Systems.Warp
{
    public class WarpMessageHandler : SubSystem<WarpSystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is WarpBaseMsgData msgData)) return;

            switch (msgData.WarpMessageType)
            {
                case WarpMessageType.SubspacesReply:
                    {
                        var data = (WarpSubspacesReplyMsgData)msgData;
                        for (var i = 0; i < data.SubspaceCount; i++)
                        {
                            var subspaceKey = data.Subspaces[i].SubspaceKey;
                            AddSubspace(subspaceKey, data.Subspaces[i].SubspaceTime);
                            for (var j = 0; j < data.Subspaces[i].PlayerCount; j++)
                            {
                                var player = data.Subspaces[i].Players[j];
                                if (System.ClientSubspaceList.ContainsKey(player))
                                {
                                    System.ClientSubspaceList[player] = subspaceKey;
                                }
                                else
                                {
                                    System.ClientSubspaceList.TryAdd(player, subspaceKey);
                                }
                            }
                        }

                        AddSubspace(-1, 0);//Add warping subspace

                        MainSystem.NetworkState = ClientState.WarpsubspacesSynced;
                    }
                    break;
                case WarpMessageType.NewSubspace:
                    {
                        var data = (WarpNewSubspaceMsgData)msgData;
                        AddSubspace(data.SubspaceKey, data.ServerTimeDifference);
                        if (data.PlayerCreator == SettingsSystem.CurrentSettings.PlayerName)
                        {
                            //It's our subspace that we just created so set it as ours
                            System.WaitingSubspaceIdFromServer = false;
                            System.SkipSubspaceProcess = true;
                            System.CurrentSubspace = data.SubspaceKey;
                        }
                    }
                    break;
                case WarpMessageType.ChangeSubspace:
                    {
                        var data = (WarpChangeSubspaceMsgData)msgData;
                        System.ClientSubspaceList[data.PlayerName] = data.Subspace;
                    }
                    break;
                case WarpMessageType.WarpingTime:
                    {
                        var data = (WarpingTimeMsgData)msgData;
                        if (data.PlayerName != SettingsSystem.CurrentSettings.PlayerName && !System.CurrentlyWarping)
                            System.WarpingSubspaceTime = data.ServerTimeDifference;
                        // FORK: lmp-cs42 (4) -- every player's warping time kept apart, whatever this game does (B1)
                        if (data.PlayerName != SettingsSystem.CurrentSettings.PlayerName)
                            WarpFollow.Heard(data.PlayerName, data.ServerTimeDifference);
                    }
                    break;
                // FORK: lmp-cs16 (11) -- the server's order to move forward, held until a safe moment (WarpSystem.ApplyForcedSync)
                case WarpMessageType.ForceSync:
                    {
                        var data = (WarpForceSyncMsgData)msgData;
                        AddSubspace(data.Subspace, data.ServerTimeDifference);
                        ForcedSync.Order(data.Subspace, data.ServerTimeDifference, data.Reason);
                    }
                    break;
                // FORK: lmp-cs27 (15) -- the server's warp gate (the hold, the no-warp windows, the player warping)
                case WarpMessageType.Gate:
                    {
                        var data = (WarpGateMsgData)msgData;
                        var wasShut = WarpGate.Shut();
                        // FORK: lmp-cs41 (20) -- the turn, the queue, the flight holds and the alarms first (Told stamps ToldAt);
                        // a log line when the turn changes hands or this player's place moves
                        var turnWas = WarpGate.TurnOwner;
                        var placeWas = WarpGate.QueuePlace;
                        WarpGate.ToldTurn(data.HasTurns, data.TurnOwner, data.TurnSecondsLeft, data.TurnPaused, data.Queue,
                            data.HoldOwners, data.HoldReasons, data.HoldSecondsLeft, data.AlarmUts, data.AlarmOwners, data.AlarmNames);
                        var pauseWas = WarpGate.PauseBy;
                        WarpGate.ToldPause(data.PauseBy, data.PauseReason, data.PauseWarper, data.PauseSecondsLeft); // FORK: lmp-cs41 (33) -- R12
                        if (WarpGate.PauseBy != pauseWas)
                            LunaLog.Log(string.IsNullOrEmpty(WarpGate.PauseBy) ? "[LMP]: Warp pause ended: warps may go on" : $"[LMP]: Warp paused by {WarpGate.PauseBy} ({WarpGate.PauseWarper}'s warp)");
                        if (WarpGate.TurnOwner != turnWas)
                            LunaLog.Log(string.IsNullOrEmpty(WarpGate.TurnOwner) ? $"[LMP]: Warp turn: nobody ({turnWas}'s ended)" : $"[LMP]: Warp turn: {WarpGate.TurnOwner} ({WarpGate.TurnSecondsLeft:F0} s left)");
                        if (WarpGate.QueuePlace != placeWas)
                            LunaLog.Log(WarpGate.QueuePlace > 0 ? $"[LMP]: Warp turn: queued {WarpGate.Ordinal(WarpGate.QueuePlace)} of {WarpGate.Queue.Length}" : "[LMP]: Warp turn: no longer queued");
                        WarpGate.Told(data.HoldOn, data.HoldReason, data.WarpingPlayer, data.WindowOwners, data.WindowReasons, data.WindowSecondsLeft);
                        var shut = WarpGate.Shut();
                        // (opening is logged by WarpSystem.EnforceWarpGate, which sees both the server's update and a window's end)
                        if (shut != null && shut != wasShut)
                            LunaLog.Log($"[LMP]: Warp gate shut: {shut}");
                    }
                    break;
                default:
                    {
                        LunaLog.LogError($"[LMP]: Unhandled WARP_MESSAGE type: {msgData.WarpMessageType}");
                        break;
                    }
            }
        }

        private static void AddSubspace(int subspaceId, double subspaceTime)
        {
            if (!System.Subspaces.ContainsKey(subspaceId))
                System.Subspaces.TryAdd(subspaceId, subspaceTime);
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
//   (11) ForceSync received: the subspace added if new, the order kept in ForcedSync.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: the warp gate.
//   Change set lmp-cs27
//   (15) Gate received: kept in WarpGate; a log line when it shuts or opens.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (20) Gate received: its turn block (the turn, the queue, holds and alarms, and
//   whether the server sent it) goes to WarpGate.ToldTurn before Told; a log line when the
//   turn changes hands or this player's place in the queue moves.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs42 (4): B1, a spectator following a pilot's warp (WarpFollow).
//   Change set lmp-cs42
//   WarpingTime received: also kept per player in WarpFollow.Heard (B1).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
