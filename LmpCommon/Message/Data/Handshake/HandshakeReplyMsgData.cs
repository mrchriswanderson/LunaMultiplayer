using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Handshake
{
    public class HandshakeReplyMsgData : HandshakeBaseMsgData
    {
        /// <inheritdoc />
        internal HandshakeReplyMsgData() { }
        public override HandshakeMessageType HandshakeMessageType => HandshakeMessageType.Reply;

        public HandshakeReply Response;
        public string Reason;
        public bool ModControl;
        public long ServerStartTime;
        public string ModFileData;
        // FORK: lmp-cs17 (3) -- the server's name (GeneralSettings ServerName) and its fork build, at the end of the
        // message: an older client stops reading before them; from an older server they come back empty
        public string ServerName = string.Empty;
        public string ServerBuild = string.Empty;
        // FORK: R4-30 (r4) -- the server's word on the game's release or build when they differ from its own, after
        // the build: empty when they match; an older client stops reading before it, an older server never sends it
        public string VersionNote = string.Empty;

        public override string ClassName { get; } = nameof(HandshakeReplyMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);

            lidgrenMsg.Write((int)Response);
            lidgrenMsg.Write(Reason);

            lidgrenMsg.Write(ModControl);
            lidgrenMsg.WritePadBits();

            lidgrenMsg.Write(ServerStartTime);
            lidgrenMsg.Write(ModFileData);
            // FORK: lmp-cs17 (3)
            lidgrenMsg.Write(ServerName ?? string.Empty);
            lidgrenMsg.Write(ServerBuild ?? string.Empty);
            lidgrenMsg.Write(VersionNote ?? string.Empty); // FORK: R4-30 (r4)
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);

            Response = (HandshakeReply)lidgrenMsg.ReadInt32();
            Reason = lidgrenMsg.ReadString();

            ModControl = lidgrenMsg.ReadBoolean();
            lidgrenMsg.SkipPadBits();

            ServerStartTime = lidgrenMsg.ReadInt64();

            ModFileData = lidgrenMsg.ReadString();
            // FORK: lmp-cs17 (3) -- only when the server sent them (an older server's reply ends here)
            ServerName = lidgrenMsg.Position < lidgrenMsg.LengthBits ? lidgrenMsg.ReadString() : string.Empty;
            ServerBuild = lidgrenMsg.Position < lidgrenMsg.LengthBits ? lidgrenMsg.ReadString() : string.Empty;
            VersionNote = lidgrenMsg.Position < lidgrenMsg.LengthBits ? lidgrenMsg.ReadString() : string.Empty; // FORK: R4-30 (r4)
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + sizeof(HandshakeReply) + Reason.GetByteCount() + sizeof(byte) //We write pad bits so it's size of byte
                + sizeof(long) + ModFileData.GetByteCount()
                + (ServerName ?? string.Empty).GetByteCount() + (ServerBuild ?? string.Empty).GetByteCount() // FORK: lmp-cs17 (3)
                + (VersionNote ?? string.Empty).GetByteCount(); // FORK: R4-30 (r4)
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
// 2026-12-06 - lmp-cs17: which server, which build.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs17-server-and-build-info.md
//   The server's name and fork build appended to the handshake reply, read only
//   when present, so old and new clients and servers still talk to each other.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
