using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;

namespace LmpCommon.Message.Data.Universe
{
    // FORK: lmp-cs24 -- the server's record, as JSON text (a new file)
    public class UniverseReplyMsgData : UniverseBaseMsgData
    {
        /// <inheritdoc />
        internal UniverseReplyMsgData() { }
        public override UniverseMessageType UniverseMessageType => UniverseMessageType.Reply;

        public string Json = string.Empty;

        public override string ClassName { get; } = nameof(UniverseReplyMsgData);

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            base.InternalSerialize(lidgrenMsg);
            lidgrenMsg.Write(Json ?? string.Empty);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            base.InternalDeserialize(lidgrenMsg);
            Json = lidgrenMsg.ReadString();
        }

        internal override int InternalGetMessageSize()
        {
            return base.InternalGetMessageSize() + (Json ?? string.Empty).GetByteCount();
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
// 2026-12-06 - lmp-cs24: the server's universe as a query point (a new file).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs24-universe-query.md
//   A game asks the server for its record of the universe (craft, kerbals, times, locks,
//   players) over the LMP connection (Chris: "the master is always available ... the
//   final place of information"; the owner's choice: the server's record).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
