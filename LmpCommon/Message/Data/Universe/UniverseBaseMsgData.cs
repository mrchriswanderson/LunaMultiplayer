using Lidgren.Network;
using LmpCommon.Message.Base;
using LmpCommon.Message.Types;
using System;

namespace LmpCommon.Message.Data.Universe
{
    // FORK: lmp-cs24 -- the universe query's messages: RequestId pairs a reply with its request (a new file)
    public abstract class UniverseBaseMsgData : MessageData
    {
        /// <inheritdoc />
        internal UniverseBaseMsgData() { }
        public override ushort SubType => (ushort)(int)UniverseMessageType;
        public virtual UniverseMessageType UniverseMessageType => throw new NotImplementedException();

        public int RequestId;

        internal override void InternalSerialize(NetOutgoingMessage lidgrenMsg)
        {
            lidgrenMsg.Write(RequestId);
        }

        internal override void InternalDeserialize(NetIncomingMessage lidgrenMsg)
        {
            RequestId = lidgrenMsg.ReadInt32();
        }

        internal override int InternalGetMessageSize()
        {
            return sizeof(int);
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
