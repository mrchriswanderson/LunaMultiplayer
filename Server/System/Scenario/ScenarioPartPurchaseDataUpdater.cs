using LmpCommon.Message.Data.ShareProgress;
using LunaConfigNode.CfgNode;
using Server.Log;
using System.Globalization;
using System.Threading.Tasks;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// We received a experimental part message so update the scenario file accordingly
        /// </summary>
        public static void WriteExperimentalPartDataToFile(ShareProgressExperimentalPartMsgData experimentalPartMsg)
        {
            _ = Task.Run(() =>
            {
                lock (Semaphore.GetOrAdd("ResearchAndDevelopment", new object()))
                {
                    if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue("ResearchAndDevelopment", out var scenario)) return;

                    var expPartNode = scenario.GetNode("ExpParts");
                    if (expPartNode == null && experimentalPartMsg.Count > 0)
                    {
                        scenario.AddNode(new ConfigNode("ExpParts", scenario));
                        expPartNode = scenario.GetNode("ExpParts");
                    }

                    // FORK: R4-50 (r4) -- drop the placeholder older servers wrote (see below)
                    if (expPartNode?.Value.GetValue("dummyPart") != null)
                        expPartNode.Value.RemoveValue("dummyPart");

                    var specificExpPart = expPartNode?.Value.GetValue(experimentalPartMsg.PartName);
                    // FORK: R4-50 (r4) -- a removal (count 0) of a part not in the list adds nothing (before: "part = 0")
                    if (specificExpPart == null)
                    {
                        if (experimentalPartMsg.Count > 0)
                        {
                            var newVal = new CfgNodeValue<string, string>(experimentalPartMsg.PartName,
                                experimentalPartMsg.Count.ToString(CultureInfo.InvariantCulture));

                            expPartNode?.Value.CreateValue(newVal);
                        }
                    }
                    else
                    {
                        if (experimentalPartMsg.Count == 0)
                        {
                            expPartNode?.Value.RemoveValue(experimentalPartMsg.PartName);
                            LunaLog.Debug($"Removing experimental part: {experimentalPartMsg.PartName}");
                        }
                        else
                            specificExpPart.Value = experimentalPartMsg.Count.ToString(CultureInfo.InvariantCulture);
                    }

                    // FORK: R4-50 (r4) -- no "dummyPart = 0" placeholder once the list empties: KSP's R&D OnLoad threw on it
                    // (no such part) in every game that joined, and lost every entry after it. An empty ExpParts node
                    // is kept and found again by GetNode (checked with LunaConfigNode 1.9.1).
                    ScenarioStoreSystem.BackupScenarios();
                }
            });
        }
    }
}
