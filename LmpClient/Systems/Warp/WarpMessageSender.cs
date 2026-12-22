using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.TimeSync;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Interface;

namespace LmpClient.Systems.Warp
{
    public class WarpMessageSender : SubSystem<WarpSystem>, IMessageSender
    {
        public void SendMessage(IMessageData msg)
        {
            TaskFactory.StartNew(() => NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<WarpCliMsg>(msg)));
        }

        public void SendWarpSubspacesRequest()
        {
            TaskFactory.StartNew(() => NetworkSender.QueueOutgoingMessage(NetworkMain.CliMsgFactory.CreateNew<WarpCliMsg, WarpSubspacesRequestMsgData>()));
        }

        /// <summary>
        /// Sends the EXISTING subspace that we jumped into
        /// </summary>
        public void SendChangeSubspaceMsg(int subspaceId)
        {
            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<WarpChangeSubspaceMsgData>();
            msgData.PlayerName = SettingsSystem.CurrentSettings.PlayerName;
            msgData.Subspace = subspaceId;

            SendMessage(msgData);
        }

        /// <summary>
        /// Sends the new subspace that we jumped into
        /// </summary>
        public void SendNewSubspace()
        {
            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<WarpNewSubspaceMsgData>();
            msgData.ServerTimeDifference = TimeSyncSystem.UniversalTime - TimeSyncSystem.ServerClockSec;
            msgData.PlayerCreator = SettingsSystem.CurrentSettings.PlayerName;
            //we don't send the SubspaceKey as it will be given by the server except when warping that we set it to -1

            SendMessage(msgData);
        }

        /// <summary>
        /// Sends our current time difference against the server clock so other players can see
        /// how far ahead/behind we are while we are warping
        /// </summary>
        public void SendWarpingTimeMsg(double serverTimeDifference)
        {
            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<WarpingTimeMsgData>();
            msgData.PlayerName = SettingsSystem.CurrentSettings.PlayerName;
            msgData.ServerTimeDifference = serverTimeDifference;

            SendMessage(msgData);
        }

        // FORK: lmp-cs41 (19) -- this game's warp state for the server's warp turns: busy and why (empty: not busy); the flight
        // hold fields stay off until their phase
        // FORK: lmp-cs41 (26) -- phase 3: the flight hold (empty: none)
        public void SendWarpStateMsg(string busy, string hold = "")
        {
            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<WarpStateMsgData>();
            msgData.PlayerName = SettingsSystem.CurrentSettings.PlayerName;
            msgData.Busy = busy ?? string.Empty;
            msgData.HoldOn = !string.IsNullOrEmpty(hold);
            msgData.HoldReason = hold ?? string.Empty;

            SendMessage(msgData);
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (19) SendWarpStateMsg: the State message (busy and why; the flight hold off), for
//   WarpSystem's busy reporter.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 3): SendWarpStateMsg takes the flight hold (HoldOn,
//   HoldReason). Change set lmp-cs41 (26).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
