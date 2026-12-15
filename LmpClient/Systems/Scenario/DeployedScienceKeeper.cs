using System;
using System.Collections.Generic;
using UniLinq;
using UnityEngine;

namespace LmpClient.Systems.Scenario
{
    // FORK: R4-319 (r4) -- Breaking Ground science stations survive a join.
    //
    // At a join the server's scenarios go into the game before LunaMultiplayer loads the craft. KSP builds DeployedScience
    // at the scene start, finds no control station for each science station (its craft is not there yet) and removes the
    // station ("[DeployedScience]: Unable to find Manned Science controller with Id N in current Game. Removed."). The
    // first scenario send after the join has no record of what was sent, so it sent the stripped list back and the server
    // stored it: one join wiped every station for every player.
    //
    // Here the server's copy is kept when it arrives; once the craft are in the game, the stations KSP removed are put back
    // from it (their parts, power and science as the server had them), and until then DeployedScience is not sent. A
    // version to send that lacks a station whose control-station part is still in the game gets that station back from
    // the last copy known, so a game that lost one never wipes it for the others. A station whose craft is gone (recovered,
    // destroyed) is not put back: its removal still reaches the server.
    public static class DeployedScienceKeeper
    {
        private const string ModuleName = "DeployedScience";
        private const string ListNode = "SCIENCECLUSTERS";
        private const string StationNode = "SCIENCECLUSTER";
        private const string ControllerKey = "ControlModulePartId";

        /// <summary>How long after the scene is ready the craft may take to arrive before the stations found are put back.</summary>
        private const float CraftWaitSeconds = 60f;

        private static readonly object Gate = new object();
        private static ConfigNode _lastKnown;
        private static bool _pending;
        private static float _sceneReadyAt = -1f;
        private static readonly HashSet<string> Reported = new HashSet<string>();

        /// <summary>The server's DeployedScience as it arrived at the join (called before it goes into the game).</summary>
        public static void Received(ConfigNode serverScenario)
        {
            if (serverScenario == null) return;
            lock (Gate)
            {
                _lastKnown = serverScenario.CreateCopy();
                _pending = Stations(_lastKnown).Count > 0;
                _sceneReadyAt = -1f;
                Reported.Clear();
            }
            if (_pending)
                LunaLog.Log($"[LMP]: DeployedScience: the server has {Stations(_lastKnown).Count} science station(s); they are put back once their craft are loaded");
        }

        /// <summary>Forgets the server's copy (the game left the server).</summary>
        public static void Reset()
        {
            lock (Gate)
            {
                _lastKnown = null;
                _pending = false;
                _sceneReadyAt = -1f;
                Reported.Clear();
            }
        }

        /// <summary>
        /// Run about once a second on the main thread: once the craft are loaded, puts back the stations KSP removed at the
        /// scene start.
        /// </summary>
        public static void PutBackWhenCraftLoaded()
        {
            ConfigNode serverCopy;
            lock (Gate)
            {
                if (!_pending || _lastKnown == null) return;
                serverCopy = _lastKnown;
            }
            if (HighLogic.CurrentGame == null || !HighLogic.LoadedSceneIsGame || HighLogic.LoadedScene == GameScenes.EDITOR) return;
            if (FlightGlobals.Vessels == null) return;
            var live = LiveModule();
            if (live == null) return;

            if (_sceneReadyAt < 0f) _sceneReadyAt = Time.realtimeSinceStartup;

            var liveNode = new ConfigNode();
            live.Save(liveNode);
            var have = new HashSet<string>(Stations(liveNode).Select(Controller));
            var missing = Stations(serverCopy).Where(s => !have.Contains(Controller(s))).ToList();
            if (missing.Count == 0)
            {
                lock (Gate) _pending = false;
                return;
            }

            var inGame = ControllerParts();
            var present = missing.Where(s => inGame.Contains(Controller(s))).ToList();
            var waitedOut = Time.realtimeSinceStartup - _sceneReadyAt >= CraftWaitSeconds;
            if (present.Count < missing.Count && !waitedOut) return;   // (some craft are still on their way)
            // FORK: R4-332 (r4) -- and every part's craft, not only the control station's: put back before an experiment's or a
            // power source's craft had loaded, KSP found no vessel for it and removed the part from the station half a minute later
            if (present.Any(s => !PartIds(s).All(inGame.Contains)) && !waitedOut) return;

            if (present.Count > 0)
            {
                var list = liveNode.GetNode(ListNode) ?? liveNode.AddNode(ListNode);
                foreach (var station in present) list.AddNode(station.CreateCopy());
                try
                {
                    live.Load(liveNode);
                    LunaLog.Log($"[LMP]: DeployedScience: {present.Count} science station(s) put back from the server's copy (KSP removed them at the scene start, before their craft were loaded): {string.Join(", ", present.Select(Controller).ToArray())}");
                }
                catch (Exception e)
                {
                    LunaLog.LogError($"[LMP]: DeployedScience: putting {present.Count} station(s) back failed: {e}");
                }
            }
            var gone = missing.Count - present.Count;
            if (gone > 0)
                LunaLog.Log($"[LMP]: DeployedScience: {gone} station(s) of the server's copy have no control station in this game after {CraftWaitSeconds:0} s: not put back");
            lock (Gate) _pending = false;
        }

        /// <summary>
        /// Before the periodic send: false while the stations are still to be put back (the version would be the stripped
        /// one). Otherwise a station the last known copy has, whose control-station part is still in the game, is added to
        /// the outgoing version if it lacks it; the result becomes the last known copy.
        /// </summary>
        public static bool PrepareToSend(ConfigNode outgoing)
        {
            ConfigNode known;
            lock (Gate)
            {
                if (_pending) return false;
                known = _lastKnown;
            }
            if (outgoing == null) return false;
            if (known != null)
            {
                var have = new HashSet<string>(Stations(outgoing).Select(Controller));
                var missing = Stations(known).Where(s => !have.Contains(Controller(s))).ToList();
                if (missing.Count > 0)
                {
                    var inGame = ControllerParts();
                    var list = outgoing.GetNode(ListNode) ?? outgoing.AddNode(ListNode);
                    foreach (var station in missing.Where(s => inGame.Contains(Controller(s))))
                    {
                        list.AddNode(station.CreateCopy());
                        lock (Gate)
                        {
                            if (Reported.Add(Controller(station)))
                                LunaLog.LogWarning($"[LMP]: DeployedScience: this game has no science station {Controller(station)}, but its control station is in the game: the station is kept in what is sent (it would be wiped for every player)");
                        }
                    }
                }

                // FORK: R4-332 (r4) -- the same for the parts of a station both copies have: a part (an experiment with its
                // science, a power source) the last known copy has and this game's lacks, whose craft is still in the game, is
                // kept in what is sent. (A part KSP unlinked on purpose while its craft stays would be kept too; deployed parts
                // are moved by taking them up, which removes their craft.)
                var knownStations = Stations(known).GroupBy(Controller).ToDictionary(g => g.Key, g => g.First());
                HashSet<string> partsInGame = null;
                foreach (var station in Stations(outgoing))
                {
                    if (!knownStations.TryGetValue(Controller(station), out var knownStation)) continue;
                    var lacking = PartIds(knownStation).Except(PartIds(station)).ToList();
                    if (lacking.Count == 0) continue;
                    if (partsInGame == null) partsInGame = ControllerParts();
                    var parts = station.GetNode(PartsNode) ?? station.AddNode(PartsNode);
                    foreach (var part in knownStation.GetNode(PartsNode).GetNodes(PartNode).Where(p => lacking.Contains(p.GetValue(PartIdKey)) && partsInGame.Contains(p.GetValue(PartIdKey))))
                    {
                        parts.AddNode(part.CreateCopy());
                        lock (Gate)
                        {
                            if (Reported.Add(Controller(station) + ":" + part.GetValue(PartIdKey)))
                                LunaLog.LogWarning($"[LMP]: DeployedScience: this game's science station {Controller(station)} lacks part {part.GetValue(PartIdKey)}, whose craft is in the game: the part is kept in what is sent (it would be stripped for every player)");
                        }
                    }
                }
            }
            lock (Gate) _lastKnown = outgoing.CreateCopy();
            return true;
        }

        private static ScenarioModule LiveModule()
        {
            var modules = ScenarioRunner.GetLoadedModules();
            return modules?.FirstOrDefault(m => m != null && m.GetType().Name == ModuleName);
        }

        private static List<ConfigNode> Stations(ConfigNode scenario)
        {
            var list = scenario?.GetNode(ListNode);
            return list == null ? new List<ConfigNode>() : list.GetNodes(StationNode).Where(s => !string.IsNullOrEmpty(Controller(s))).ToList();
        }

        private static string Controller(ConfigNode station) => station.GetValue(ControllerKey);

        // FORK: R4-332 (r4) -- a station's parts: MANNEDSCIENCEPARTS / MANNEDSCIENCEPART { PartId, ..., EXPERIMENT { ... } }
        private const string PartsNode = "MANNEDSCIENCEPARTS";
        private const string PartNode = "MANNEDSCIENCEPART";
        private const string PartIdKey = "PartId";

        private static List<string> PartIds(ConfigNode station)
        {
            var parts = station?.GetNode(PartsNode);
            return parts == null ? new List<string>() : parts.GetNodes(PartNode).Select(p => p.GetValue(PartIdKey)).Where(id => !string.IsNullOrEmpty(id)).ToList();
        }

        /// <summary>The persistent ids of every part in the game, loaded craft or not, as text.</summary>
        private static HashSet<string> ControllerParts()
        {
            var ids = new HashSet<string>();
            foreach (var v in FlightGlobals.Vessels)
            {
                if (v == null) continue;
                if (v.loaded && v.parts != null)
                    foreach (var p in v.parts) ids.Add(p.persistentId.ToString());
                else if (v.protoVessel?.protoPartSnapshots != null)
                    foreach (var p in v.protoVessel.protoPartSnapshots) ids.Add(p.persistentId.ToString());
            }
            return ids;
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-15 - R4-319 (r4): new file. A join no longer wipes Breaking Ground science stations: the server's
//   DeployedScience is kept at the join and the stations KSP removed at the scene start (their craft were not loaded
//   yet) are put back once the craft are there; nothing is sent before that, and a version to send keeps every station
//   whose control-station part is still in the game. Seen on a test server: one join took a deployed Ionographer's
//   station, its parts' links and its science away for every player.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-15 - R4-332 (r4): the stations are put back only once every part's craft is in the game (not only the control
//   station's), and a part of a station the last known copy has, whose craft is still in the game, is kept in what is sent.
//   Seen on a test server: put back before the experiment's and a power source's craft had loaded, the station lost both
//   parts half a minute later, and the game's copy then stripped them on the server every time it was sent.
//-------------------------------------------------------------------------------------/
