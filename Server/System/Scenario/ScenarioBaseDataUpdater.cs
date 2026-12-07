using LunaConfigNode.CfgNode;
using Server.Log;
using System;
using System.Collections.Concurrent;
using System.Text;
using System.Threading.Tasks;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        #region Semaphore

        /// <summary>
        /// To not overwrite our own data we use a lock
        /// </summary>
        private static readonly ConcurrentDictionary<string, object> Semaphore = new ConcurrentDictionary<string, object>();

        // FORK: lmp-cs15 (7) -- a change added to a shared total in order, under the scenario's own lock (P3, S2)
        /// <summary>Adds the change to the scenario's value and gives the new total; false where the scenario or the
        /// value is not kept (a sandbox game), so the caller falls back to upstream's relay.</summary>
        public static bool AddToValue(string scenarioName, string key, double change, out double total)
        {
            total = 0;
            lock (Semaphore.GetOrAdd(scenarioName, new object()))
            {
                if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue(scenarioName, out var scenario)) return false;
                var text = scenario.GetValue(key)?.Value;
                if (text == null || !double.TryParse(text, global::System.Globalization.NumberStyles.Float, global::System.Globalization.CultureInfo.InvariantCulture, out var current)) return false;
                total = current + change;
                scenario.UpdateValue(key, total.ToString(global::System.Globalization.CultureInfo.InvariantCulture));
                return true;
            }
        }

        #endregion

        /// <summary>
        /// Creates a ConfigNode from raw bytes, stripping the outer { } braces that KSP's
        /// ConfigNode.WriteNode() adds. LunaConfigNode's parser wraps braced content in an
        /// unnamed child node, which causes GetValue() on the root to return null.
        /// </summary>
        private static ConfigNode ParseClientConfigNode(byte[] data, int numBytes, string nodeName)
        {
            var raw = Encoding.UTF8.GetString(data, 0, numBytes);
            var trimmed = raw.Trim();

            // KSP serializes unnamed ConfigNodes as "{\n\tkey = val\n}" — strip the wrapper
            if (trimmed.StartsWith("{") && trimmed.EndsWith("}"))
                trimmed = trimmed.Substring(1, trimmed.Length - 2);

            return new ConfigNode(trimmed) { Name = nodeName };
        }

        /// <summary>
        /// Raw updates a scenario in the dictionary, stripping outer { } braces
        /// that KSP's ConfigNode serializer adds (same fix as ParseClientConfigNode).
        /// </summary>
        public static void RawConfigNodeInsertOrUpdate(string scenarioModule, string scenarioAsConfigNode)
        {
            _ = Task.Run(() =>
            {
                var trimmed = scenarioAsConfigNode.Trim();
                if (trimmed.StartsWith("{") && trimmed.EndsWith("}"))
                    trimmed = trimmed.Substring(1, trimmed.Length - 2);

                var scenario = new ConfigNode(trimmed) { Name = scenarioModule };
                lock (Semaphore.GetOrAdd(scenarioModule, new object()))
                {
                    ScenarioStoreSystem.CurrentScenarios.AddOrUpdate(scenarioModule, scenario, (key, existingVal) => scenario);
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
// 2026-12-07 - lmp-cs15 (7): AddToValue: a change added to a shared total in order (P3, S2).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   Under the same per-scenario lock as upstream's writers, so two games' changes both
//   count (upstream wrote each game's total, the last one winning).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
