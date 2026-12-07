using Lidgren.Network;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.ShareProgress
{
    /// <summary>
    /// Data packet for sending reputation changes between clients.
    /// </summary>
    public class ShareProgressReputationMsgData : ShareProgressBaseMsgData
    {
        /// <inheritdoc />
        internal ShareProgressReputationMsgData() { }
        public override ShareProgressMessageType ShareProgressMessageType => ShareProgressMessageType.ReputationUpdate;

        public float Reputation;
        public string Reason;
        // FORK: lmp-cs15 (4) -- the change itself (P3, S2): the server adds it to the shared total. NaN: a total only
        //   (an older game's message, and every message from the server)
        public double Change = double.NaN;

        public override string ClassName { get; } = nameof(ShareProgressReputationMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write(Reputation);
            lidgrenMsg.Write(Reason);
            lidgrenMsg.Write(Change); // FORK: lmp-cs15 (4)
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            Reputation = lidgrenMsg.ReadFloat();
            Reason = lidgrenMsg.ReadString();
            // FORK: lmp-cs15 (4) -- only when sent (an older game's message ends with Reason)
            Change = lidgrenMsg.Position < lidgrenMsg.LengthBits ? lidgrenMsg.ReadDouble() : double.NaN;
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(float) + sizeof(double); // FORK: lmp-cs15 (4)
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
// 2026-12-07 - lmp-cs15 (4): Change, appended to the reputation message (P3).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   The change a game made (its new value less the last it knew); the server adds it to
//   the shared total. Written at the end and read only when present, so older games and
//   servers still mix (an older game's message is a total, as before).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
