using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Warp
{
    // FORK: lmp-cs27 (3) -- the server's warp gate: the incident hold, the no-warp windows, the player warping (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// Sent to every game at its join and whenever any part changes. While the hold is on or any window is open, no game
    /// warps; while a player warps, no other player starts a warp (one warp at a time).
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

        // FORK: lmp-cs41 (2) -- the warp turn, its queue, the flight holds and the shared alarms, appended at the end: a
        // game older than lmp-cs41 stops reading before them; from a server older than lmp-cs41 they come back empty
        /// <summary>The player holding the warp turn (empty: no turn), its seconds left (-1: no turn) and whether its clock is paused.</summary>
        public string TurnOwner = string.Empty;
        public double TurnSecondsLeft = -1;
        public bool TurnPaused;

        /// <summary>The players waiting for the warp turn, first come first served.</summary>
        public int QueueCount;
        public string[] Queue = new string[0];

        /// <summary>The flight holds (a later phase; sent empty now): whose craft, why, the seconds left.</summary>
        public int HoldCount;
        public string[] HoldOwners = new string[0];
        public string[] HoldReasons = new string[0];
        public double[] HoldSecondsLeft = new double[0];

        /// <summary>The shared alarms (a later phase; sent empty now): the game time, who set it, its name.</summary>
        public int AlarmCount;
        public double[] AlarmUts = new double[0];
        public string[] AlarmOwners = new string[0];
        public string[] AlarmNames = new string[0];

        // FORK: lmp-cs41 (33) -- R12: the pause of the warp under way, appended after the alarms (read only when sent)
        /// <summary>Who paused the warp (empty: no pause), why, whose warp it was, and the seconds left at most (-1: none).</summary>
        public string PauseBy = string.Empty;
        public string PauseReason = string.Empty;
        public string PauseWarper = string.Empty;
        public double PauseSecondsLeft = -1;

        /// <summary>Not sent: true when the message carried the block above (a server with warp turns, lmp-cs41 or newer).</summary>
        public bool HasTurns;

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

            // FORK: lmp-cs41 (2)
            lidgrenMsg.Write(TurnOwner ?? string.Empty);
            lidgrenMsg.Write(TurnSecondsLeft);
            lidgrenMsg.Write(TurnPaused);
            lidgrenMsg.Write(QueueCount);
            for (var i = 0; i < QueueCount; i++)
                lidgrenMsg.Write(Queue[i] ?? string.Empty);
            lidgrenMsg.Write(HoldCount);
            for (var i = 0; i < HoldCount; i++)
            {
                lidgrenMsg.Write(HoldOwners[i] ?? string.Empty);
                lidgrenMsg.Write(HoldReasons[i] ?? string.Empty);
                lidgrenMsg.Write(HoldSecondsLeft[i]);
            }
            lidgrenMsg.Write(AlarmCount);
            for (var i = 0; i < AlarmCount; i++)
            {
                lidgrenMsg.Write(AlarmUts[i]);
                lidgrenMsg.Write(AlarmOwners[i] ?? string.Empty);
                lidgrenMsg.Write(AlarmNames[i] ?? string.Empty);
            }
            // FORK: lmp-cs41 (33)
            lidgrenMsg.Write(PauseBy ?? string.Empty);
            lidgrenMsg.Write(PauseReason ?? string.Empty);
            lidgrenMsg.Write(PauseWarper ?? string.Empty);
            lidgrenMsg.Write(PauseSecondsLeft);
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

            // FORK: lmp-cs41 (2) -- only when the server sent them (a gate message from an older server ends here); the
            // message is reused from a pool, so every field is set either way
            HasTurns = lidgrenMsg.Position < lidgrenMsg.LengthBits;
            if (!HasTurns)
            {
                TurnOwner = string.Empty;
                TurnSecondsLeft = -1;
                TurnPaused = false;
                QueueCount = HoldCount = AlarmCount = 0;
                Queue = HoldOwners = HoldReasons = AlarmOwners = AlarmNames = new string[0];
                HoldSecondsLeft = AlarmUts = new double[0];
                PauseBy = PauseReason = PauseWarper = string.Empty; // FORK: lmp-cs41 (33)
                PauseSecondsLeft = -1;
                return;
            }
            TurnOwner = lidgrenMsg.ReadString();
            TurnSecondsLeft = lidgrenMsg.ReadDouble();
            TurnPaused = lidgrenMsg.ReadBoolean();
            QueueCount = lidgrenMsg.ReadInt32();
            Queue = new string[QueueCount];
            for (var i = 0; i < QueueCount; i++)
                Queue[i] = lidgrenMsg.ReadString();
            HoldCount = lidgrenMsg.ReadInt32();
            HoldOwners = new string[HoldCount];
            HoldReasons = new string[HoldCount];
            HoldSecondsLeft = new double[HoldCount];
            for (var i = 0; i < HoldCount; i++)
            {
                HoldOwners[i] = lidgrenMsg.ReadString();
                HoldReasons[i] = lidgrenMsg.ReadString();
                HoldSecondsLeft[i] = lidgrenMsg.ReadDouble();
            }
            AlarmCount = lidgrenMsg.ReadInt32();
            AlarmUts = new double[AlarmCount];
            AlarmOwners = new string[AlarmCount];
            AlarmNames = new string[AlarmCount];
            for (var i = 0; i < AlarmCount; i++)
            {
                AlarmUts[i] = lidgrenMsg.ReadDouble();
                AlarmOwners[i] = lidgrenMsg.ReadString();
                AlarmNames[i] = lidgrenMsg.ReadString();
            }
            // FORK: lmp-cs41 (33) -- R12: the pause, from a server that sends it (an older one ends here)
            if (lidgrenMsg.Position < lidgrenMsg.LengthBits)
            {
                PauseBy = lidgrenMsg.ReadString();
                PauseReason = lidgrenMsg.ReadString();
                PauseWarper = lidgrenMsg.ReadString();
                PauseSecondsLeft = lidgrenMsg.ReadDouble();
            }
            else
            {
                PauseBy = PauseReason = PauseWarper = string.Empty;
                PauseSecondsLeft = -1;
            }
        }

        internal override int InternalGetMessageSize()
        {
            var size = base.InternalGetMessageSize() + sizeof(bool) + (HoldReason ?? string.Empty).GetByteCount()
                       + (WarpingPlayer ?? string.Empty).GetByteCount() + sizeof(int);
            for (var i = 0; i < WindowCount; i++)
                size += (WindowOwners[i] ?? string.Empty).GetByteCount() + (WindowReasons[i] ?? string.Empty).GetByteCount() + sizeof(double);
            // FORK: lmp-cs41 (2)
            size += (TurnOwner ?? string.Empty).GetByteCount() + sizeof(double) + sizeof(bool) + sizeof(int) * 3;
            for (var i = 0; i < QueueCount; i++)
                size += (Queue[i] ?? string.Empty).GetByteCount();
            for (var i = 0; i < HoldCount; i++)
                size += (HoldOwners[i] ?? string.Empty).GetByteCount() + (HoldReasons[i] ?? string.Empty).GetByteCount() + sizeof(double);
            for (var i = 0; i < AlarmCount; i++)
                size += sizeof(double) + (AlarmOwners[i] ?? string.Empty).GetByteCount() + (AlarmNames[i] ?? string.Empty).GetByteCount();
            // FORK: lmp-cs41 (33)
            size += (PauseBy ?? string.Empty).GetByteCount() + (PauseReason ?? string.Empty).GetByteCount() + (PauseWarper ?? string.Empty).GetByteCount() + sizeof(double);
            return size;
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs27: the warp gate (a new file).
//   Change set lmp-cs27
//   The hold, the player warping and the no-warp windows, so each game refuses a warp
//   itself (its keys, its buttons, the AI Bridge's warps), with the reason. A window's end
//   travels as seconds left, not a clock time, so the games' clocks need not agree.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (2) Appended after the windows: the turn's owner, its seconds left and whether it is
//   paused; the queue; the flight holds and the shared alarms (both sent empty until
//   their phases). Read only when the message has data left, so a server and a game on
//   either side of lmp-cs41 still read each other's gate (an older game stops reading
//   before the block; from an older server the block comes back empty and HasTurns is
//   false). Later phases append after this block in the same way.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (33): R12, the pause of the warp under way (who, why, whose warp,
//   the seconds left at most), appended after the alarms and read only when sent.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
