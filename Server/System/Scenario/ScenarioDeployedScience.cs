using LunaConfigNode.CfgNode;
using Server.Log;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Server.System.Scenario
{
    // FORK: R4-319 (r4) -- a game's DeployedScience never drops a Breaking Ground science station whose craft are still on
    // the server. At a join KSP removed every station whose control station was not loaded yet, and the game sent that
    // stripped list back: one join wiped every station for every player. The client now keeps them (DeployedScienceKeeper);
    // this is the server's net for a game without that fix.
    public partial class ScenarioDataUpdater
    {
        private const string ScienceStationList = "SCIENCECLUSTERS";
        private const string ScienceStation = "SCIENCECLUSTER";
        private const string ScienceStationController = "ControlModulePartId";

        /// <summary>
        /// A station the stored DeployedScience has and the incoming one lacks is added to the incoming one while a craft on
        /// the server still holds its control-station part (a part with that persistentId). A station whose craft is gone
        /// (recovered, destroyed) is left out, so its removal is stored.
        /// </summary>
        private static void KeepDeployedScienceStations(ConfigNode incomingScenario)
        {
            if (!ScenarioStoreSystem.CurrentScenarios.TryGetValue("DeployedScience", out var storedScenario)) return;
            var storedList = storedScenario.GetNode(ScienceStationList)?.Value;
            var incomingList = incomingScenario.GetNode(ScienceStationList)?.Value;
            if (storedList == null || incomingList == null) return;

            var have = new HashSet<string>(incomingList.GetAllNodes().Where(n => n.Name == ScienceStation)
                .Select(n => n.GetValue(ScienceStationController)?.Value).Where(id => !string.IsNullOrEmpty(id)));
            var missing = storedList.GetAllNodes().Where(n => n.Name == ScienceStation)
                .Where(n => !string.IsNullOrEmpty(n.GetValue(ScienceStationController)?.Value) && !have.Contains(n.GetValue(ScienceStationController).Value))
                .ToList();
            KeepDeployedSciencePartsOfStations(storedList, incomingList);   // FORK: R4-332 (r4)
            if (missing.Count == 0) return;

            HashSet<string> partsOnServer;
            try
            {
                partsOnServer = PartIdsOnServer();
            }
            catch (Exception e)
            {
                // (when the craft cannot be read, every station is kept: a stale station is better than a wiped one)
                LunaLog.Warning($"DeployedScience: the craft could not be read ({e.Message}); {missing.Count} station(s) missing from the game's copy kept");
                partsOnServer = null;
            }

            var kept = new List<string>();
            foreach (var station in missing)
            {
                var id = station.GetValue(ScienceStationController).Value;
                if (partsOnServer != null && !partsOnServer.Contains(id)) continue;
                incomingList.AddNode(station);
                kept.Add(id);
            }
            if (kept.Count > 0)
                LunaLog.Warning($"DeployedScience: a game's copy lacks {kept.Count} science station(s) whose craft are on the server: kept ({string.Join(", ", kept)})");
            var dropped = missing.Count - kept.Count;
            if (dropped > 0)
                LunaLog.Debug($"DeployedScience: {dropped} station(s) removed (their control station is on no craft of the server)");
        }

        private const string ScienceStationParts = "MANNEDSCIENCEPARTS";
        private const string ScienceStationPart = "MANNEDSCIENCEPART";
        private const string ScienceStationPartId = "PartId";

        /// <summary>
        /// FORK: R4-332 (r4) -- the same for the parts of a station both copies have: a part (an experiment with its science,
        /// a power source) the stored station has and the incoming one lacks is put back while a craft on the server still
        /// holds that part. A joining game whose station was put back before every part's craft had loaded lost two of four
        /// parts (the Ionographer and an RTG) half a minute later, and its copy would have stripped them for everyone.
        /// </summary>
        private static void KeepDeployedSciencePartsOfStations(ConfigNode storedList, ConfigNode incomingList)
        {
            var stored = storedList.GetAllNodes().Where(n => n.Name == ScienceStation && !string.IsNullOrEmpty(n.GetValue(ScienceStationController)?.Value))
                .GroupBy(n => n.GetValue(ScienceStationController).Value).ToDictionary(g => g.Key, g => g.First());
            HashSet<string> partsOnServer = null;
            var kept = new List<string>();
            foreach (var station in incomingList.GetAllNodes().Where(n => n.Name == ScienceStation).ToList())
            {
                var id = station.GetValue(ScienceStationController)?.Value;
                if (string.IsNullOrEmpty(id) || !stored.TryGetValue(id, out var storedStation)) continue;
                var storedParts = storedStation.GetNode(ScienceStationParts)?.Value;
                if (storedParts == null) continue;
                var incomingParts = station.GetNode(ScienceStationParts)?.Value;
                var have = new HashSet<string>((incomingParts?.GetAllNodes() ?? Enumerable.Empty<ConfigNode>()).Where(p => p.Name == ScienceStationPart)
                    .Select(p => p.GetValue(ScienceStationPartId)?.Value).Where(p => !string.IsNullOrEmpty(p)));
                var lacking = storedParts.GetAllNodes().Where(p => p.Name == ScienceStationPart)
                    .Where(p => !string.IsNullOrEmpty(p.GetValue(ScienceStationPartId)?.Value) && !have.Contains(p.GetValue(ScienceStationPartId).Value)).ToList();
                if (lacking.Count == 0) continue;
                if (partsOnServer == null)
                {
                    try { partsOnServer = PartIdsOnServer(); }
                    catch (Exception e)
                    {
                        LunaLog.Warning($"DeployedScience: the craft could not be read ({e.Message}); parts missing from a game's copy are not put back");
                        return;
                    }
                }
                if (incomingParts == null) continue;   // (no parts list at all: the game's station is not usable; leave it as it came)
                foreach (var part in lacking)
                {
                    var partId = part.GetValue(ScienceStationPartId).Value;
                    if (!partsOnServer.Contains(partId)) continue;
                    incomingParts.AddNode(part);
                    kept.Add(id + ":" + partId);
                }
            }
            if (kept.Count > 0)
                LunaLog.Warning($"DeployedScience: a game's copy lacks {kept.Count} part(s) of science stations whose craft are on the server: kept (station:part {string.Join(", ", kept)})");
        }

        /// <summary>The persistentId of every part of every craft the server holds, as text.</summary>
        private static HashSet<string> PartIdsOnServer()
        {
            var ids = new HashSet<string>();
            foreach (var vessel in VesselStoreSystem.CurrentVessels.Values.ToArray())
            {
                foreach (var part in vessel.Parts.GetAllValues())
                {
                    var id = part.Fields.GetSingle("persistentId")?.Value;
                    if (!string.IsNullOrEmpty(id)) ids.Add(id);
                }
            }
            return ids;
        }
    }
}
//=====================================================================================\
// Fork Change Notes
//-------------------------------------------------------------------------------------/
// 2026-12-15 - R4-319 (r4): new file. A game's DeployedScience no longer wipes a Breaking Ground science station whose craft
//   are still on the server (a join stripped them in the game and sent the empty list back); a station whose craft are
//   gone is still removed.
// 2026-12-15 - R4-332 (r4): a part of a station (an experiment with its science, a power source) that the stored copy has
//   and a game's copy lacks is kept while a craft on the server holds that part.
//-------------------------------------------------------------------------------------/
