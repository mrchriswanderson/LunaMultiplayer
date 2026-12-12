using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Handshake
{
    public class HandshakeRequestMsgData : HandshakeBaseMsgData
    {
        /// <inheritdoc />
        internal HandshakeRequestMsgData() { }
        public override HandshakeMessageType HandshakeMessageType => HandshakeMessageType.Request;

        public string PlayerName;
        public string UniqueIdentifier;
        public string KspVersion;
        // FORK: lmp-cs20 (2) -- the player's role (PlayerRoles: "full" or "spectator"), at the end of the message: an
        // older server stops reading before it; from an older game it comes back empty (a full player)
        public string Role = string.Empty;
        // FORK: R4-30 (r4) -- the game's fork release ("r4"), commit and build line, after the role: the server checks
        // the release at the join and logs the build; from a game older than r4 they come back empty
        public string ForkRelease = string.Empty;
        public string ForkCommit = string.Empty;
        public string ForkBuild = string.Empty;
        // FORK: lmp-cs41 (3) -- the game's warp protocol (ForkInfo.WarpProtocol), after the build line: the server may refuse
        // a game older than its MinimumWarpProtocol; from a game older than lmp-cs41 it comes back 0
        public int WarpProtocol;

        public override string ClassName { get; } = nameof(HandshakeRequestMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write(PlayerName);
            lidgrenMsg.Write(UniqueIdentifier);
            lidgrenMsg.Write(KspVersion);
            // FORK: lmp-cs20 (2)
            lidgrenMsg.Write(Role ?? string.Empty);
            // FORK: R4-30 (r4)
            lidgrenMsg.Write(ForkRelease ?? string.Empty);
            lidgrenMsg.Write(ForkCommit ?? string.Empty);
            lidgrenMsg.Write(ForkBuild ?? string.Empty);
            // FORK: lmp-cs41 (3)
            lidgrenMsg.Write(WarpProtocol);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            PlayerName = lidgrenMsg.ReadString();
            UniqueIdentifier = lidgrenMsg.ReadString();

            //  For backwards compatibility with v0.29.0, only continue reading if there are more bytes to read
            if (lidgrenMsg.Position < lidgrenMsg.LengthBits)
                KspVersion = lidgrenMsg.ReadString();
            // FORK: lmp-cs20 (2) -- only when the game sent it (an older game's request ends here)
            Role = lidgrenMsg.Position < lidgrenMsg.LengthBits ? lidgrenMsg.ReadString() : string.Empty;
            // FORK: R4-30 (r4) -- only when the game sent them (a request from a game older than r4 ends here)
            ForkRelease = lidgrenMsg.Position < lidgrenMsg.LengthBits ? lidgrenMsg.ReadString() : string.Empty;
            ForkCommit = lidgrenMsg.Position < lidgrenMsg.LengthBits ? lidgrenMsg.ReadString() : string.Empty;
            ForkBuild = lidgrenMsg.Position < lidgrenMsg.LengthBits ? lidgrenMsg.ReadString() : string.Empty;
            // FORK: lmp-cs41 (3) -- only when the game sent it (a request from a game older than lmp-cs41 ends here)
            WarpProtocol = lidgrenMsg.Position < lidgrenMsg.LengthBits ? lidgrenMsg.ReadInt32() : 0;
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + PlayerName.GetByteCount() + UniqueIdentifier.GetByteCount() + KspVersion.GetByteCount()
                + (Role ?? string.Empty).GetByteCount() // FORK: lmp-cs20 (2)
                + (ForkRelease ?? string.Empty).GetByteCount() + (ForkCommit ?? string.Empty).GetByteCount() + (ForkBuild ?? string.Empty).GetByteCount() // FORK: R4-30 (r4)
                + sizeof(int); // FORK: lmp-cs41 (3)
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-07 - lmp-cs20 (2): the player's role in the handshake request.
//   Change set lmp-cs20
//   Role ("full" or "spectator") appended at the end of the request, read only when
//   present (as lmp-cs17's fields in the reply), so old and new games and servers
//   still talk to each other: an older game is a full player.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (3) WarpProtocol (ForkInfo.WarpProtocol, 41 from lmp-cs41) appended after the build
//   line, read only when present (as R4-30's fields): from an older game it is 0. The
//   server refuses a game below its MinimumWarpProtocol at the join.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
