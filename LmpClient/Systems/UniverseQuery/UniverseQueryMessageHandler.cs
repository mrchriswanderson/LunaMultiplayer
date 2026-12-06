using LmpClient.Base;
using LmpClient.Base.Interface;
using LmpCommon.Message.Data.Universe;
using LmpCommon.Message.Interface;
using System.Collections.Concurrent;

namespace LmpClient.Systems.UniverseQuery
{
    // FORK: lmp-cs24 -- keeps the server's reply for whoever asked (a new file)
    public class UniverseQueryMessageHandler : SubSystem<UniverseQuerySystem>, IMessageHandler
    {
        public ConcurrentQueue<IServerMessageBase> IncomingMessages { get; set; } = new ConcurrentQueue<IServerMessageBase>();

        public void HandleMessage(IServerMessageBase msg)
        {
            if (!(msg.Data is UniverseReplyMsgData msgData)) return;
            System.Replies[msgData.RequestId] = msgData.Json ?? string.Empty;
            // replies nobody took are dropped once there are many
            if (System.Replies.Count > 50)
                foreach (var key in System.Replies.Keys)
                    if (key < msgData.RequestId - 50) System.Replies.TryRemove(key, out _);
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
