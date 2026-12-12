using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Warp
{
    // FORK: lmp-cs41 (1) -- a game's own warp state for the server's warp turns (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// Client to server, when the game's state changes and every 60 s while it is busy. Busy (an autopilot program or a
    /// flight plan runs) keeps the server from ending this player's warp turn after 3 minutes without a warp. The hold fields
    /// are for a later phase (a flight hold raised by the craft flown); this phase sends them off and empty.
    /// </summary>
    public class WarpStateMsgData : WarpBaseMsgData
    {
        /// <inheritdoc />
        internal WarpStateMsgData() { }
        public override WarpMessageType WarpMessageType => WarpMessageType.State;

        public string PlayerName = string.Empty;
        /// <summary>Empty: not busy; else why ("a flight plan runs").</summary>
        public string Busy = string.Empty;
        /// <summary>Reserved for the flight holds of a later phase (sent false and empty now).</summary>
        public bool HoldOn;
        public string HoldReason = string.Empty;

        public override string ClassName { get; } = nameof(WarpStateMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write(PlayerName ?? string.Empty);
            lidgrenMsg.Write(Busy ?? string.Empty);
            lidgrenMsg.Write(HoldOn);
            lidgrenMsg.Write(HoldReason ?? string.Empty);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            PlayerName = lidgrenMsg.ReadString();
            Busy = lidgrenMsg.ReadString();
            HoldOn = lidgrenMsg.ReadBoolean();
            HoldReason = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + (PlayerName ?? string.Empty).GetByteCount() + (Busy ?? string.Empty).GetByteCount()
                   + sizeof(bool) + (HoldReason ?? string.Empty).GetByteCount();
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue (a new file).
//   Change set lmp-cs41
//   (1) The State message (subtype 8, client to server): the player, busy and why (an
//   autopilot program or a flight plan runs: the server then does not end its warp turn
//   after 3 minutes without a warp), and a flight hold reserved for a later phase.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
