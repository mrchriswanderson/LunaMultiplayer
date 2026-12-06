using Lidgren.Network;
using LmpCommon.Enums;
using LmpCommon.Message.Server.Base;
using LmpCommon.Message.Data.Universe;
using LmpCommon.Message.Types;
using System;
using System.Collections.Generic;

namespace LmpCommon.Message.Server
{
    // FORK: lmp-cs24 -- the universe query's server message (a new file)
    public class UniverseSrvMsg : SrvMsgBase<UniverseBaseMsgData>
    {
        /// <inheritdoc />
        internal UniverseSrvMsg() { }

        /// <inheritdoc />
        public override string ClassName { get; } = nameof(UniverseSrvMsg);

        /// <inheritdoc />
        protected override Dictionary<ushort, Type> SubTypeDictionary { get; } = new Dictionary<ushort, Type>
        {
            [(ushort)UniverseMessageType.Reply] = typeof(UniverseReplyMsgData)
        };

        public override ServerMessageType MessageType => ServerMessageType.Universe;
        protected override int DefaultChannel => 12;
        public override NetDeliveryMethod NetDeliveryMethod => NetDeliveryMethod.ReliableOrdered;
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
