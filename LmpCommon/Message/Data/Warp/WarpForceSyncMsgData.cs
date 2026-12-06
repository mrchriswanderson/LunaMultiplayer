using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Warp
{
    // FORK: lmp-cs16 (2) -- the server telling a client to move forward to a subspace (a new file)
    //   (see the Fork Change Notes at the end of this file)
    public class WarpForceSyncMsgData : WarpBaseMsgData
    {
        /// <inheritdoc />
        internal WarpForceSyncMsgData() { }
        public override WarpMessageType WarpMessageType => WarpMessageType.ForceSync;

        /// <summary>The subspace to move to (the newest).</summary>
        public int Subspace;
        /// <summary>That subspace's time difference against the server clock, in seconds.</summary>
        public double ServerTimeDifference;
        /// <summary>Why, for the player's screen and log ("Player2 stopped warping").</summary>
        public string Reason;

        public override string ClassName { get; } = nameof(WarpForceSyncMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write(Subspace);
            lidgrenMsg.Write(ServerTimeDifference);
            lidgrenMsg.Write(Reason ?? string.Empty);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            Subspace = lidgrenMsg.ReadInt32();
            ServerTimeDifference = lidgrenMsg.ReadDouble();
            Reason = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(int) + sizeof(double) + (Reason ?? string.Empty).GetByteCount();
        }
    }
}// 2026-12-06 - lmp-cs16: the master keeps time (phase A, forced sync).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs16-master-time-authority.md
//   A new file: the ForceSync message: the subspace, its time difference (so a client that
//   has not heard of the subspace yet can still move), and a reason for the screen.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.

