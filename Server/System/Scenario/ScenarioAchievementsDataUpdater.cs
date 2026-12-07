using LunaConfigNode.CfgNode;
using LmpCommon.Message.Data.ShareProgress;
using Server.Log;
using System;
using System.Threading.Tasks;

namespace Server.System.Scenario
{
    public partial class ScenarioDataUpdater
    {
        /// <summary>
        /// We received an achievement message so update the scenario file accordingly
        /// </summary>
        public static void WriteAchievementDataToFile(ShareProgressAchievementsMsgData achievementMsg)
        {
            _ = Task.Run(() =>
            {
                try
                {
                    lock (Semaphore.GetOrAdd("ProgressTracking", new object()))
                    {
                        if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue("ProgressTracking", out var scenario)) return;

                        var progressNodeHeader = scenario.GetNode("Progress")?.Value;
                        if (progressNodeHeader != null)
                        {
                            var specificNode = progressNodeHeader.GetNode(achievementMsg.Id);
                            var receivedNode = ParseClientConfigNode(achievementMsg.Data, achievementMsg.NumBytes, achievementMsg.Id);

                            // Strip any duplicate crew item entries before persisting. Without this
                            // the file grows unboundedly across sessions and triggers multi-second
                            // hangs on every client scene transition (see issue #542).
                            DedupeCrewLists(receivedNode);

                            if (specificNode != null)
                            {
                                KeepHigherRecord(achievementMsg.Id, specificNode.Value, receivedNode); // FORK: lmp-cs15 (16)
                                progressNodeHeader.ReplaceNode(specificNode.Value, receivedNode);
                            }
                            else
                            {
                                progressNodeHeader.AddNode(receivedNode);
                            }
                        }
                    }
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Error updating achievement scenario data: {e}");
                }
            });
        }

        /// <summary>
        /// FORK: lmp-cs15 (16) -- a record node (RecordsAltitude, Speed, Distance, Depth) keeps the higher record: a late or
        /// out-of-order send, or a game that has not seen another game's record, never lowers the stored one (stock works
        /// out the next reward threshold from the record when a game loads it, so a lower stored record would let a joining
        /// game be paid again for thresholds already crossed: N33). A received "reached = 0" (saved inside the reach event,
        /// before KSP sets the date) does not replace a stored date.
        /// </summary>
        private static void KeepHigherRecord(string id, ConfigNode stored, ConfigNode received)
        {
            if (id == null || !id.StartsWith("Records", StringComparison.Ordinal) || stored == null || received == null) return;
            var inv = global::System.Globalization.CultureInfo.InvariantCulture;
            var flt = global::System.Globalization.NumberStyles.Float;
            var storedText = stored.GetValue("record")?.Value;
            var receivedText = received.GetValue("record")?.Value;
            if (storedText != null && double.TryParse(storedText, flt, inv, out var storedRecord))
            {
                if (receivedText == null || !double.TryParse(receivedText, flt, inv, out var receivedRecord))
                    received.CreateValue(new CfgNodeValue<string, string>("record", storedText));
                else if (receivedRecord < storedRecord)
                {
                    received.UpdateValue("record", storedText);
                    LunaLog.Debug($"Achievement {id}: record kept at {storedRecord:0.##} (received {receivedRecord:0.##})");
                }
                else if (receivedRecord > storedRecord)
                    LunaLog.Debug($"Achievement {id}: record raised from {storedRecord:0.##} to {receivedRecord:0.##}");
            }
            var storedReached = stored.GetValue("reached")?.Value;
            var receivedReached = received.GetValue("reached")?.Value;
            if (storedReached != null && storedReached != "0" && receivedReached == "0")
                received.UpdateValue("reached", storedReached);
        }
    }
}
