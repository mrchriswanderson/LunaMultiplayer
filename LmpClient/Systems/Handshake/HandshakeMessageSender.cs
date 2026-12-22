using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpClient.Network;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;
using LmpCommon;
using LmpCommon.Message.Client;
using LmpCommon.Message.Data.Handshake;
using LmpCommon.Message.Interface;

namespace LmpClient.Systems.Handshake
{
    public class HandshakeMessageSender : SubSystem<HandshakeSystem>, IMessageSender
    {
        public void SendMessage(IMessageData msg)
        {
            TaskFactory.StartNew(() => NetworkSender.QueueOutgoingMessage(MessageFactory.CreateNew<HandshakeCliMsg>(msg)));
        }

        public void SendHandshakeRequest()
        {
            var msgData = NetworkMain.CliMsgFactory.CreateNewMessageData<HandshakeRequestMsgData>();
            msgData.PlayerName = SettingsSystem.CurrentSettings.PlayerName;
            msgData.UniqueIdentifier = MainSystem.UniqueIdentifier;
            msgData.KspVersion = $"{CompatibilityChecker.KspVersion}";
            msgData.Role = SpectatorRole.Role; // FORK: lmp-cs20 (11) -- the role chosen in the connect window
            // FORK: R4-30 (r4) -- this game's fork release, commit and build, for the server's version check
            msgData.ForkRelease = ForkInfo.Release;
            msgData.ForkCommit = ForkInfo.Commit;
            msgData.ForkBuild = ForkInfo.Text;
            msgData.WarpProtocol = ForkInfo.WarpProtocol; // FORK: lmp-cs41 (3) -- the warp-turn protocol this game speaks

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
// 2026-12-07 - lmp-cs20 (11): the role in the handshake request.
//   Change set lmp-cs20
//   Role = SpectatorRole.Role ("full" or "spectator", chosen in the connect window).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (3) WarpProtocol = ForkInfo.WarpProtocol (41) in the handshake request, beside the
//   fork release.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
