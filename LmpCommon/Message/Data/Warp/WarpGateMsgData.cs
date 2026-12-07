using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Warp
{
    // FORK: lmp-cs27 (3) -- the server's warp gate: the incident hold, the no-warp windows, the player warping (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// Sent to every game at its join and whenever any part changes. While the hold is on or any window is open, no game
    /// warps (Chris: "Nobody warps"); while a player warps, no other player starts a warp (one warp at a time).
    /// </summary>
    public class WarpGateMsgData : WarpBaseMsgData
    {
        /// <inheritdoc />
        internal WarpGateMsgData() { }
        public override WarpMessageType WarpMessageType => WarpMessageType.Gate;

        /// <summary>The incident hold (lmp-cs25) and its reason.</summary>
        public bool HoldOn;
        public string HoldReason = string.Empty;

        /// <summary>The player warping now (empty: none), the first to start; the others wait for its end.</summary>
        public string WarpingPlayer = string.Empty;

        /// <summary>The no-warp windows: who asked, why, and the seconds left (negative: open until ended).</summary>
        public int WindowCount;
        public string[] WindowOwners = new string[0];
        public string[] WindowReasons = new string[0];
        public double[] WindowSecondsLeft = new double[0];

        public override string ClassName { get; } = nameof(WarpGateMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write(HoldOn);
            lidgrenMsg.Write(HoldReason ?? string.Empty);
            lidgrenMsg.Write(WarpingPlayer ?? string.Empty);
            lidgrenMsg.Write(WindowCount);
            for (var i = 0; i < WindowCount; i++)
            {
                lidgrenMsg.Write(WindowOwners[i] ?? string.Empty);
                lidgrenMsg.Write(WindowReasons[i] ?? string.Empty);
                lidgrenMsg.Write(WindowSecondsLeft[i]);
            }
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            HoldOn = lidgrenMsg.ReadBoolean();
            HoldReason = lidgrenMsg.ReadString();
            WarpingPlayer = lidgrenMsg.ReadString();
            WindowCount = lidgrenMsg.ReadInt32();
            WindowOwners = new string[WindowCount];
            WindowReasons = new string[WindowCount];
            WindowSecondsLeft = new double[WindowCount];
            for (var i = 0; i < WindowCount; i++)
            {
                WindowOwners[i] = lidgrenMsg.ReadString();
                WindowReasons[i] = lidgrenMsg.ReadString();
                WindowSecondsLeft[i] = lidgrenMsg.ReadDouble();
            }
        }

        internal override int InternalGetMessageSize()
        {
            var size = base.InternalGetMessageSize() + sizeof(bool) + (HoldReason ?? string.Empty).GetByteCount()
                       + (WarpingPlayer ?? string.Empty).GetByteCount() + sizeof(int);
            for (var i = 0; i < WindowCount; i++)
                size += (WindowOwners[i] ?? string.Empty).GetByteCount() + (WindowReasons[i] ?? string.Empty).GetByteCount() + sizeof(double);
            return size;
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
// 2026-12-06 - lmp-cs27: the warp gate (a new file).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs27-warp-gate.md
//   The hold, the player warping and the no-warp windows, so each game refuses a warp
//   itself (its keys, its buttons, the AI Bridge's warps), with the reason. A window's end
//   travels as seconds left, not a clock time, so the games' clocks need not agree.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
