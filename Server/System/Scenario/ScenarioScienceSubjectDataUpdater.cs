using LmpCommon.Message.Data.ShareProgress;
using Server.Log;
using System;
using System.Linq;
using System.Text;
using LunaConfigNode.CfgNode;
using System.Threading.Tasks;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        // FORK: lmp-cs15 (8) -- S6: the bytes each subject last arrived in, to send back unchanged to a game whose copy is behind
        private static readonly global::System.Collections.Concurrent.ConcurrentDictionary<string, byte[]> SubjectBytes =
            new global::System.Collections.Concurrent.ConcurrentDictionary<string, byte[]>();

        /// <summary>
        /// S6: stores the subject unless the server's holds more collected science ("sci"). True: stored (relay it).
        /// False: not stored; <paramref name="stored"/> is the server's subject to send back (null if none could be made).
        /// Decided under the scenario's lock on the message thread, so two games' subjects are compared in arrival order.
        /// </summary>
        public static bool MergeScienceSubject(ScienceSubjectInfo incoming, out ScienceSubjectInfo stored)
        {
            stored = null;
            try
            {
                lock (Semaphore.GetOrAdd("ResearchAndDevelopment", new object()))
                {
                    if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue("ResearchAndDevelopment", out var scenario)) return true;

                    var receivedNode = ParseClientConfigNode(incoming.Data, incoming.NumBytes, "Science");
                    receivedNode.Parent = scenario;
                    if (receivedNode.IsEmpty()) return true;
                    var receivedId = receivedNode.GetValue("id");
                    if (receivedId == null)
                    {
                        LunaLog.Error("Science subject update received with no id — skipping");
                        return false;
                    }

                    var specificNode = scenario.GetNodes("Science").Select(v => v.Value).FirstOrDefault(n => n.GetValue("id")?.Value == receivedId.Value);
                    if (specificNode != null && Sci(specificNode) > Sci(receivedNode) + 1e-6)
                    {
                        LunaLog.Normal($"Science subject {receivedId.Value}: kept the server's ({Sci(specificNode):0.###} collected), not the smaller {Sci(receivedNode):0.###}; the sender is sent the server's");
                        var bytes = SubjectBytes.TryGetValue(receivedId.Value, out var b) ? b : Encoding.UTF8.GetBytes(AsClientText(specificNode));
                        stored = new ScienceSubjectInfo { Id = receivedId.Value, NumBytes = bytes.Length, Data = bytes };
                        return false;
                    }

                    if (specificNode != null) scenario.ReplaceNode(specificNode, receivedNode);
                    else scenario.AddNode(receivedNode);
                    var copy = new byte[incoming.NumBytes];
                    Array.Copy(incoming.Data, copy, incoming.NumBytes);
                    SubjectBytes[receivedId.Value] = copy;
                    return true;
                }
            }
            catch (Exception e)
            {
                LunaLog.Error($"Error merging science subject: {e}");
                return true;
            }
        }

        private static double Sci(ConfigNode node) =>
            double.TryParse(node.GetValue("sci")?.Value, global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0;

        /// <summary>A subject as KSP writes an unnamed node: "{", one tabbed "key = value" a line, "}".</summary>
        private static string AsClientText(ConfigNode node) =>
            "{\n" + string.Concat(node.GetAllValues().Select(v => "\t" + v.Key + " = " + v.Value + "\n")) + "}\n";

        /// <summary>
        /// We received a science subject message so update the scenario file accordingly
        /// </summary>
        public static void WriteScienceSubjectDataToFile(ScienceSubjectInfo scienceSubject)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    lock (Semaphore.GetOrAdd("ResearchAndDevelopment", new object()))
                    {
                        if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue("ResearchAndDevelopment", out var scenario)) return;

                        var receivedNode = ParseClientConfigNode(scienceSubject.Data, scienceSubject.NumBytes, "Science");
                        receivedNode.Parent = scenario;
                        if (receivedNode.IsEmpty()) return;

                        var receivedId = receivedNode.GetValue("id");
                        if (receivedId == null)
                        {
                            LunaLog.Error("Science subject update received with no id — skipping");
                            return;
                        }

                        var scienceNodes = scenario.GetNodes("Science").Select(v => v.Value);
                        var specificNode = scienceNodes.FirstOrDefault(n =>
                        {
                            var id = n.GetValue("id");
                            return id != null && id.Value == receivedId.Value;
                        });
                        if (specificNode != null)
                        {
                            scenario.ReplaceNode(specificNode, receivedNode);
                        }
                        else
                        {
                            scenario.AddNode(receivedNode);
                        }
                    }
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error updating science subject scenario data: {e}");
                }
            });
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
// 2026-12-07 - lmp-cs15 (8): science subjects merged, the larger collected amount kept (S6, P8).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   MergeScienceSubject: the comparison and the store under the scenario's lock, on the
//   message thread; the bytes each subject arrived in kept to send back unchanged (after a
//   restart, the stored node written as KSP writes an unnamed node).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
