using LmpClient.Base;
using LmpClient.Network;
using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.Threading;

namespace LmpClient.Systems.UniverseQuery
{
    // FORK: lmp-cs24 -- asks the server for its record of the universe and keeps each reply until it is taken
    // (a new file). Used by the KSP AI Bridge by reflection: ServerAnswers, Request(sections), TryTake(id, out json)
    public class UniverseQuerySystem : MessageSystem<UniverseQuerySystem, UniverseQueryMessageSender, UniverseQueryMessageHandler>
    {
        public override string SystemName { get; } = nameof(UniverseQuerySystem);

        // Replies are kept in a concurrent dictionary and nothing touches Unity, so they are handled as they arrive
        protected override bool ProcessMessagesInUnityThread => false;

        private static int _lastId;

        /// <summary>Replies by request id, until taken</summary>
        public readonly ConcurrentDictionary<int, string> Replies = new ConcurrentDictionary<int, string>();

        /// <summary>
        /// True when the connected server answers the query: a fork server from lmp-cs24 on (its build, from the
        /// handshake, names its change set). An older server is never asked
        /// </summary>
        public static bool ServerAnswers
        {
            get
            {
                var match = Regex.Match(ConnectedServer.Build ?? string.Empty, @"lmp-cs(\d+)");
                return match.Success && int.Parse(match.Groups[1].Value) >= 24;
            }
        }

        /// <summary>
        /// Sends a query; returns its id (0 when the server does not answer queries)
        /// </summary>
        public int Request(string sections)
        {
            if (!ServerAnswers) return 0;
            var id = Interlocked.Increment(ref _lastId);
            MessageSender.SendRequest(id, sections);
            return id;
        }

        /// <summary>
        /// Takes the reply to a query, when it has come
        /// </summary>
        public bool TryTake(int id, out string json) => Replies.TryRemove(id, out json);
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
