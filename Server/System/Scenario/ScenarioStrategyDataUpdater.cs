using LmpCommon.Message.Data.ShareProgress;
using Server.Log;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// We received a strategy message so update the scenario file accordingly
        /// </summary>
        public static void WriteStrategyDataToFile(StrategyInfo strategy)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    lock (Semaphore.GetOrAdd("StrategySystem", new object()))
                    {
                        if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue("StrategySystem", out var scenario)) return;

                        var receivedNode = ParseClientConfigNode(strategy.Data, strategy.NumBytes, "STRATEGY");
                        if (receivedNode.IsEmpty()) return;

                        var strategiesNode = scenario.GetNode("STRATEGIES")?.Value;
                        if (strategiesNode != null)
                        {
                            var strategiesList = strategiesNode.GetNodes("STRATEGY").Select(v => v.Value);
                            var specificstrategyNode = strategiesList.FirstOrDefault(n =>
                            {
                                var name = n.GetValue("name");
                                return name != null && name.Value == strategy.Name;
                            });
                            // FORK: lmp-cs46 (1) -- R4-214: an ended strategy is taken out, not kept with isActive = False. A game
                            // that loads the scenario activates every STRATEGY node it lists, whatever its isActive (stock saves
                            // only active ones), so an ended strategy came back in every game that joined and charged twice.
                            var ended = string.Equals(receivedNode.GetValue("isActive")?.Value, "False", StringComparison.OrdinalIgnoreCase);
                            if (ended)
                            {
                                if (specificstrategyNode != null)
                                {
                                    strategiesNode.RemoveNode(specificstrategyNode);
                                    LunaLog.Normal($"Strategy {strategy.Name} ended: taken out of the StrategySystem scenario");
                                }
                            }
                            else if (specificstrategyNode != null)
                            {
                                strategiesNode.ReplaceNode(specificstrategyNode, receivedNode);
                            }
                            else
                            {
                                strategiesNode.AddNode(receivedNode);
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error updating strategy scenario data: {e}");
                }
            });
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-13 - lmp-cs46 (1): an ended strategy is taken out of the scenario (R4-214).
//   Change set lmp-cs46
//   A strategy message whose node says isActive = False removes that strategy's node from
//   the server's StrategySystem scenario instead of replacing it: a joining game activates
//   every STRATEGY node it loads, so an ended strategy came back in every game (seen on
//   r3-Test-12: Unpaid Research ended in one game, active again in three after a rejoin,
//   every contract then cost reputation twice).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
