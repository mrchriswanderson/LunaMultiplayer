using KSP.UI;
using KSP.UI.Screens;
using LmpClient.Base;
using LmpClient.Events;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.VesselProtoSys;
using LmpClient.Systems.VesselRemoveSys;
using LmpClient.Systems.Warp;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace LmpClient.Systems.KerbalSys
{
    /// <summary>
    /// System that handles the kerbals between client and the server.
    /// </summary>
    public class KerbalSystem : MessageSystem<KerbalSystem, KerbalMessageSender, KerbalMessageHandler>
    {
        #region Fields

        public ConcurrentQueue<string> KerbalsToRemove { get; private set; } = new ConcurrentQueue<string>();
        // FORK: lmp-cs21 (d) -- each received kerbal carries the time it arrived, so an older record
        // never overwrites a status this game sent later (see the Fork Change Notes at the end of this file)
        public ConcurrentQueue<KerbalUpdate> KerbalsToProcess { get; private set; } = new ConcurrentQueue<KerbalUpdate>();

        // FORK: lmp-cs21 (b, d) -- per kerbal: when this game last sent it, and the status the server last
        // had from or for this game (sent or received)
        public ConcurrentDictionary<string, DateTime> LastSent { get; private set; } = new ConcurrentDictionary<string, DateTime>();
        public ConcurrentDictionary<string, ProtoCrewMember.RosterStatus> LastKnownServerStatus { get; private set; } = new ConcurrentDictionary<string, ProtoCrewMember.RosterStatus>();

        private bool _pendingGameUpdate;

        public bool KerbalSystemReady => Enabled && HighLogic.CurrentGame?.CrewRoster != null;

        public KerbalEvents KerbalEvents { get; } = new KerbalEvents();

        private static AstronautComplex _astronautComplex;
        public AstronautComplex AstronautComplex
        {
            get
            {
                if (_astronautComplex == null)
                {
                    _astronautComplex = UnityEngine.Object.FindObjectOfType<AstronautComplex>();
                }
                return _astronautComplex;
            }
        }

        #region Reflection fields

        private static readonly FieldInfo KerbalStatusField = typeof(ProtoCrewMember).GetField("_rosterStatus", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo KerbalTypeField = typeof(ProtoCrewMember).GetField("_type", BindingFlags.Instance | BindingFlags.NonPublic);

        private static readonly MethodInfo CreateAvailableList = typeof(AstronautComplex).GetMethod("CreateAvailableList", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly MethodInfo CreateAssignedList = typeof(AstronautComplex).GetMethod("CreateAssignedList", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly MethodInfo CreateKiaList = typeof(AstronautComplex).GetMethod("CreateKiaList", BindingFlags.NonPublic | BindingFlags.Instance);
        private static readonly MethodInfo InitiateGui = typeof(AstronautComplex).GetMethod("InitiateGUI", BindingFlags.NonPublic | BindingFlags.Instance);

        #endregion

        #endregion

        #region Base overrides

        public override string SystemName { get; } = nameof(KerbalSystem);

        protected override bool ProcessMessagesInUnityThread => false;

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SetupRoutine(new RoutineDefinition(1000, RoutineExecution.Update, RemoveQueuedKerbals));
            SetupRoutine(new RoutineDefinition(1000, RoutineExecution.Update, LoadKerbals));
            // FORK: lmp-cs27 (E1) -- KSP's own respawn check, every 10 s (KSP runs it only at a scene load)
            SetupRoutine(new RoutineDefinition(10000, RoutineExecution.Update, CheckRespawns));

            VesselAssemblyEvent.onVesselValidationBeforAssembly.Add(KerbalEvents.ValidationBeforeAssembly);
            GameEvents.onKerbalLevelUp.Add(KerbalEvents.KerbalLevelUp);
            GameEvents.onKerbalStatusChange.Add(KerbalEvents.StatusChange);
            GameEvents.onKerbalTypeChange.Add(KerbalEvents.TypeChange);
            RevertEvent.onReturningToEditor.Add(KerbalEvents.ReturningToEditor);
            RemoveEvent.onLmpTerminatedVessel.Add(KerbalEvents.OnVesselTerminated);
            RemoveEvent.onLmpRecoveredVessel.Add(KerbalEvents.OnVesselRecovered);
            RemoveEvent.onLmpDestroyVessel.Add(KerbalEvents.OnVesselWillDestroy);

            VesselLoadEvent.onLmpVesselLoaded.Add(KerbalEvents.OnVesselLoaded);
        }

        protected override void OnDisabled()
        {
            base.OnDisabled();
            KerbalsToRemove = new ConcurrentQueue<string>();
            KerbalsToProcess = new ConcurrentQueue<KerbalUpdate>();
            LastSent = new ConcurrentDictionary<string, DateTime>();  // FORK: lmp-cs21 (b, d)
            LastKnownServerStatus = new ConcurrentDictionary<string, ProtoCrewMember.RosterStatus>();
            KerbalSwapWindow.Clear();  // FORK: lmp-cs21 (e)
            _pendingGameUpdate = false;
            VesselAssemblyEvent.onVesselValidationBeforAssembly.Remove(KerbalEvents.ValidationBeforeAssembly);
            GameEvents.onKerbalStatusChange.Remove(KerbalEvents.StatusChange);
            GameEvents.onKerbalTypeChange.Remove(KerbalEvents.TypeChange);
            RevertEvent.onReturningToEditor.Remove(KerbalEvents.ReturningToEditor);
            RemoveEvent.onLmpTerminatedVessel.Remove(KerbalEvents.OnVesselTerminated);
            RemoveEvent.onLmpRecoveredVessel.Remove(KerbalEvents.OnVesselRecovered);
            RemoveEvent.onLmpDestroyVessel.Remove(KerbalEvents.OnVesselWillDestroy);

            VesselLoadEvent.onLmpVesselLoaded.Remove(KerbalEvents.OnVesselLoaded);
        }

        #endregion

        #region Public

        /// <summary>
        /// FORK: lmp-cs27 (E1) -- KSP's own respawn check (KerbalRoster.CheckRosterRespawn): a Missing kerbal whose
        /// respawn time has passed comes back now, not at the next scene load; her change to Available is sent as any.
        /// Also called after a sync (WarpSystem), when time jumps.
        /// </summary>
        public void CheckRespawns()
        {
            if (!Enabled || !HighLogic.LoadedSceneIsGame || HighLogic.CurrentGame?.CrewRoster == null) return;
            if (HighLogic.LoadedScene == GameScenes.LOADING || HighLogic.LoadedScene == GameScenes.LOADINGBUFFER) return;
            // FORK: R4-43 (r4) -- with the server's crew respawn rule, not while this game warps: its clock is then ahead of
            // the server's, which would refuse the kerbal as early; the server returns the kerbal itself at its time
            if (SettingsSystem.ServerSettings.CrewRespawnSeconds != null && WarpSystem.Singleton.CurrentlyWarping) return;
            try
            {
                HighLogic.CurrentGame.CrewRoster.CheckRosterRespawn();
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Respawn check failed: {e.Message}");
            }
        }

        /// <summary>
        /// FORK: R4-43 (r4) -- the crew respawn rule and one line per lost crew member (state and return time), for LMP's
        /// status window: "Crew respawn: 600 s", then e.g. "Bill Kerman: missing, back at 21:34 UTC (in 18 min)" or
        /// "Jebediah Kerman: dead (no respawn on this server)". A missing kerbal's return time is KSP's own (UTaR), which the
        /// server's record sets when the server has a rule. Game time runs at real time unless someone warps.
        /// </summary>
        public string CrewRespawnText()
        {
            var text = new StringBuilder($"Crew respawn: {SettingsSystem.ServerSettings.CrewRespawnText}");
            if (!Enabled || HighLogic.CurrentGame?.CrewRoster == null) return text.ToString();

            var now = Planetarium.GetUniversalTime();
            var respawn = HighLogic.CurrentGame.Parameters?.Difficulty?.MissingCrewsRespawn ?? true;
            var lost = HighLogic.CurrentGame.CrewRoster.Crew
                .Where(k => k.rosterStatus == ProtoCrewMember.RosterStatus.Missing || k.rosterStatus == ProtoCrewMember.RosterStatus.Dead)
                .OrderBy(k => k.rosterStatus == ProtoCrewMember.RosterStatus.Dead ? 1 : 0).ToList();
            for (var i = 0; i < lost.Count; i++)
            {
                var kerbal = lost[i];
                if (i == 10)
                {
                    text.Append($"\n{lost.Count - i} more lost (Astronaut Complex)");
                    break;
                }
                if (kerbal.rosterStatus == ProtoCrewMember.RosterStatus.Missing)
                {
                    var left = kerbal.UTaR - now;
                    text.Append($"\n{kerbal.name}: missing, ");
                    if (!respawn) text.Append("no respawn");
                    else if (left > 0) text.Append($"back at {DateTime.UtcNow.AddSeconds(left):HH:mm} UTC (in {Span(left)})");
                    else text.Append("due back now");
                }
                else
                {
                    text.Append($"\n{kerbal.name}: dead" + (SettingsSystem.ServerSettings.CrewRespawnSeconds == -1 ? " (no respawn on this server)" : string.Empty));
                }
            }
            return text.ToString();
        }

        private static string Span(double seconds)
        {
            if (seconds < 120) return $"{Math.Ceiling(seconds):0} s";
            var minutes = (int)Math.Ceiling(seconds / 60);
            return minutes < 120 ? $"{minutes} min" : $"{minutes / 60} h {minutes % 60} min";
        }

        /// <summary>
        /// Schedules a single <see cref="Game.Updated"/> call to be made on the next routine tick.
        /// Callers should use this instead of calling Updated() directly so that rapid successive
        /// requests (e.g. bulk vessel loads) are coalesced into one call.
        /// </summary>
        public void RequestGameUpdate()
        {
            _pendingGameUpdate = true;
        }

        /// <summary>
        /// Load all the received kerbals from the server into the game
        /// This should be called before the game starts as otherwise loading vessels with crew will fail
        /// </summary>
        public void LoadKerbalsIntoGame()
        {
            ProcessKerbalQueue();
        }

        /// <summary>
        /// Sets the kerbal status without triggering the event (usefull when receiveing kerbals from other clients)
        /// </summary>
        public void SetKerbalStatusWithoutTriggeringEvent(ProtoCrewMember crew, ProtoCrewMember.RosterStatus newStatus)
        {
            if (crew == null) return;

            KerbalStatusField?.SetValue(crew, newStatus);
        }

        /// <summary>
        /// Sets the kerbal type without triggering the event (usefull when receiveing kerbals from other clients)
        /// </summary>
        public void SetKerbalTypeWithoutTriggeringEvent(ProtoCrewMember crew, ProtoCrewMember.KerbalType newType)
        {
            if (crew == null) return;

            KerbalTypeField?.SetValue(crew, newType);
        }

        /// <summary>
        /// FORK: lmp-cs21 (a) -- true when a craft this game knows (loaded, unloaded, or received from the server
        /// and not loaded yet) lists the kerbal aboard. KSP's roster check marks a crewed kerbal "missing" when it
        /// runs before LMP has loaded the server's craft (at every join); that must not reach the server.
        /// </summary>
        public bool IsAboardKnownVessel(string kerbalName, out string vesselName)
        {
            vesselName = null;
            if (string.IsNullOrEmpty(kerbalName)) return false;

            try
            {
                // FORK: lmp-cs21 (a3) -- a craft being terminated or recovered is not a known craft: KSP's
                // tracking station marks its crew lost before it destroys the craft, after LMP has put the craft
                // on its removed list (seen in a test, 2026-12-06: Testy kept Available, not Missing)
                var removed = VesselRemoveSystem.Singleton.RemovedVessels;
                foreach (var vessel in FlightGlobals.Vessels)
                {
                    if (vessel == null || removed.ContainsKey(vessel.id)) continue;
                    foreach (var crew in vessel.GetVesselCrew())
                    {
                        if (crew != null && crew.name == kerbalName)
                        {
                            vesselName = vessel.vesselName;
                            return true;
                        }
                    }
                }

                var needle = "crew = " + kerbalName;
                foreach (var queue in VesselProtoSystem.Singleton.VesselProtos.Values)
                {
                    if (queue == null || !queue.TryPeek(out var proto) || proto?.RawData == null || removed.ContainsKey(proto.VesselId)) continue;
                    var text = Encoding.UTF8.GetString(proto.RawData, 0, Math.Min(proto.NumBytes, proto.RawData.Length));
                    foreach (var line in text.Split('\n'))
                    {
                        if (line.Trim() == needle)
                        {
                            vesselName = proto.VesselId.ToString();
                            return true;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Could not check the craft for kerbal {kerbalName}: {e.Message}");
            }

            return false;
        }

        #endregion

        #region Routines

        /// <summary>
        /// Removes the kerbals that we received
        /// </summary>
        private void RemoveQueuedKerbals()
        {
            if (KerbalSystemReady)
            {
                var refreshDialog = false;
                while (KerbalsToRemove.TryDequeue(out var kerbalNameToRemove))
                {
                    var kerbalToRemove = FindInRoster(kerbalNameToRemove);   // FORK: R4-233 (r4) -- the whole roster, not only Crew
                    if (kerbalToRemove != null)
                    {
                        HighLogic.CurrentGame.CrewRoster.Remove(kerbalToRemove);
                    }
                    refreshDialog = true;
                }

                if (refreshDialog) RefreshCrewDialog();
            }
        }

        /// <summary>
        /// Loads the unloaded (either because they are new or they are updated) kerbals into the game.
        /// We load them only when we are actually ready to play.
        /// Also flushes any pending <see cref="Game.Updated"/> request that was deferred to avoid
        /// calling it once per vessel during bulk loads.
        /// </summary>
        private void LoadKerbals()
        {
            if (KerbalSystemReady && HighLogic.LoadedScene >= GameScenes.SPACECENTER)
            {
                ProcessKerbalQueue();

                if (_pendingGameUpdate)
                {
                    _pendingGameUpdate = false;
                    HighLogic.CurrentGame.Updated();
                }
            }
        }

        #endregion

        #region Private

        /// <summary>
        /// Runs trough the concurrentKerbalQueue and process them
        /// </summary>
        private void ProcessKerbalQueue()
        {
            var refreshDialog = false;
            // FORK: R4-232 (r4) -- the queue taken whole and loaded shorter first names first (a stable order: one kerbal's updates keep
            // theirs). KSP's roster refused "Bob Kerman" when "Bobuki Kerman" was loaded before him, with no word: the server sends its
            // kerbal files oldest first, Bob's file was rewritten at a recovery, and every game that joined after it had no Bob
            var batch = new List<KerbalUpdate>();
            while (KerbalsToProcess.TryDequeue(out var queued)) batch.Add(queued);
            foreach (var kerbalUpdate in batch.OrderBy(k => FirstNameLength(k.Node)))
            {
                var kerbalNode = kerbalUpdate.Node;  // FORK: lmp-cs21 (d)
                try
                {
                    LoadKerbal(kerbalNode, kerbalUpdate.Received);
                }
                catch (Exception e)
                {
                    // Isolate per-kerbal so one corrupt roster entry (e.g. a boolean field that is
                    // not "True"/"False", which makes KSP's ProtoCrewMember ctor throw a
                    // FormatException) cannot abort the whole queue and strand the player at connect
                    // inside MainSystem.StartGameNow. The full node is logged so the offending value
                    // can be identified from the log without a debugger.
                    var kerbalName = kerbalNode?.GetValue("name") ?? "<unknown>";
                    LunaLog.LogError($"[LMP]: Failed to load kerbal '{kerbalName}' from server data; skipping it. " +
                                     $"Exception: {e}{Environment.NewLine}Kerbal node:{Environment.NewLine}{kerbalNode}");
                }
                refreshDialog = true;
            }

            if (refreshDialog) RefreshCrewDialog();
        }

        /// <summary>
        /// Call this method to refresh the crews in the vessel spawn, vessel editor and astronaut complex
        /// </summary>
        public void RefreshCrewDialog()
        {
            if (CrewAssignmentDialog.Instance != null)
            {
                CrewAssignmentDialog.Instance.RefreshCrewLists(CrewAssignmentDialog.Instance.GetManifest(), false, true);
                CrewAssignmentDialog.Instance.ButtonClear();
                CrewAssignmentDialog.Instance.ButtonFill();
            }

            if (AstronautComplex != null)
            {
                InitiateGui.Invoke(AstronautComplex, null);
                CreateAvailableList.Invoke(AstronautComplex, null);
                CreateAssignedList.Invoke(AstronautComplex, null);
                CreateKiaList.Invoke(AstronautComplex, null);
            }
        }

        // FORK: R4-232 (r4) -- a kerbal's first name (its name without the last word), for the load order
        private static string FirstName(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            var space = name.LastIndexOf(' ');
            return space > 0 ? name.Substring(0, space) : name;
        }

        private static int FirstNameLength(ConfigNode node) => FirstName(node?.GetValue("name")).Length;

        // FORK: R4-233 (r4) -- a kerbal by name in the whole roster (Crew, Applicants, Tourist, Unowned). Only Crew was looked in: a server
        // update to an existing applicant, tourist or unowned kerbal went to AddCrewMember (refused: already there) and a removal of one
        // was never applied (a game kept unowned kerbals the server had removed)
        private static ProtoCrewMember FindInRoster(string name)
        {
            var roster = HighLogic.CurrentGame.CrewRoster;
            return roster.Crew.Concat(roster.Applicants).Concat(roster.Tourist).Concat(roster.Unowned).FirstOrDefault(k => k != null && k.name == name);
        }

        // FORK: R4-232 (r4) -- the kerbals already in the roster whose names hold this one's first name (the likely reason for a refusal)
        private static string NamesHolding(string name)
        {
            var first = FirstName(name);
            if (first.Length == 0) return "none";
            var roster = HighLogic.CurrentGame.CrewRoster;
            var all = roster.Crew.Concat(roster.Applicants).Concat(roster.Tourist).Concat(roster.Unowned);
            var names = all.Where(k => k != null && k.name != name && k.name.Contains(first)).Select(k => k.name).ToArray();
            return names.Length > 0 ? string.Join(", ", names) : "none";
        }

        /// <summary>
        /// Creates or updates a kerbal
        /// </summary>
        private void LoadKerbal(ConfigNode crewNode, DateTime received)  // FORK: lmp-cs21 (d)
        {
            var protoCrew = new ProtoCrewMember(HighLogic.CurrentGame.Mode, crewNode);
            if (string.IsNullOrEmpty(protoCrew.name))
            {
                LunaLog.LogError("[LMP]: protoName is blank!");
                return;
            }

            var existingKerbal = FindInRoster(protoCrew.name);   // FORK: R4-233 (r4) -- the whole roster, not only Crew

            if (existingKerbal == null)
            {
                // FORK: R4-232 (r4) -- a kerbal KSP's roster refuses is said, not lost without a word
                if (!HighLogic.CurrentGame.CrewRoster.AddCrewMember(protoCrew))
                {
                    LunaLog.LogWarning($"[LMP]: KSP's roster refused kerbal '{protoCrew.name}' ({protoCrew.type}, {protoCrew.rosterStatus}): it is not in this game. " +
                                       $"Kerbals whose names hold its first name: {NamesHolding(protoCrew.name)}");
                    return;
                }
                LastKnownServerStatus[protoCrew.name] = protoCrew.rosterStatus;  // FORK: lmp-cs21 (b)
            }
            else
            {
                UpdateKerbalData(crewNode, existingKerbal, received);
            }
        }

        /// <summary>
        /// Updates an existing Kerbal
        /// </summary>
        private void UpdateKerbalData(ConfigNode crewNode, ProtoCrewMember existingProtoCrew, DateTime received)  // FORK: lmp-cs21 (d)
        {
            var newProtoCrew = new ProtoCrewMember(HighLogic.CurrentGame.Mode, crewNode);

            var careerLogNode = crewNode.GetNode("CAREER_LOG");
            if (careerLogNode != null)
            {
                //Insert wolf howling at the moon here
                existingProtoCrew.careerLog.Entries.Clear();
                existingProtoCrew.careerLog.Load(careerLogNode);
            }
            else
            {
                LunaLog.Log($"[LMP]: Career log node for {existingProtoCrew.name} is empty!");
            }

            var flightLogNode = crewNode.GetNode("FLIGHT_LOG");
            if (flightLogNode != null)
            {
                //And here. Someone "cannot into" lists and how to protect them.
                existingProtoCrew.flightLog.Entries.Clear();
                existingProtoCrew.flightLog.Load(flightLogNode);
            }
            existingProtoCrew.courage = newProtoCrew.courage;
            existingProtoCrew.experience = newProtoCrew.experience;
            existingProtoCrew.experienceLevel = newProtoCrew.experienceLevel;
            existingProtoCrew.experienceTrait = newProtoCrew.experienceTrait;
            existingProtoCrew.gExperienced = newProtoCrew.gExperienced;
            existingProtoCrew.gIncrement = newProtoCrew.gIncrement;
            existingProtoCrew.geeForce = newProtoCrew.geeForce;
            existingProtoCrew.gender = newProtoCrew.gender;
            existingProtoCrew.hasToured = newProtoCrew.hasToured;
            existingProtoCrew.isBadass = newProtoCrew.isBadass;
            existingProtoCrew.inactiveTimeEnd = newProtoCrew.inactiveTimeEnd;
            existingProtoCrew.outDueToG = newProtoCrew.outDueToG;
            existingProtoCrew.seat = newProtoCrew.seat;
            existingProtoCrew.seatIdx = newProtoCrew.seatIdx;
            existingProtoCrew.stupidity = newProtoCrew.stupidity;
            existingProtoCrew.trait = newProtoCrew.trait;
            existingProtoCrew.UTaR = newProtoCrew.UTaR;
            existingProtoCrew.veteran = newProtoCrew.veteran;

            SetKerbalTypeWithoutTriggeringEvent(existingProtoCrew, newProtoCrew.type);

            // FORK: lmp-cs21 (d) -- a record that arrived before this game last sent the kerbal is older than
            // what the server now has from us: keep our status (lmp-F10: another game's relayed "Assigned",
            // applied mid-join after our "Missing", left the server with our "Missing" and no correction)
            if (LastSent.TryGetValue(existingProtoCrew.name, out var lastSent) && lastSent > received)
            {
                if (existingProtoCrew.rosterStatus != newProtoCrew.rosterStatus)
                    LunaLog.Log($"[LMP]: Kept kerbal {existingProtoCrew.name} {existingProtoCrew.rosterStatus}: the record from the server " +
                                $"({newProtoCrew.rosterStatus}) is older than this game's last update (lmp-cs21)");
                return;
            }

            // FORK: lmp-cs27 (E3) -- the receiving side of a status change, in the log
            if (existingProtoCrew.rosterStatus != newProtoCrew.rosterStatus)
                LunaLog.Log($"[LMP]: Kerbal {existingProtoCrew.name} from the server: {existingProtoCrew.rosterStatus} -> {newProtoCrew.rosterStatus}" +
                            (newProtoCrew.rosterStatus == ProtoCrewMember.RosterStatus.Missing ? $" (back at UT {newProtoCrew.UTaR:F0})" : string.Empty));  // FORK: R4-43 (r4) -- with the return time
            SetKerbalStatusWithoutTriggeringEvent(existingProtoCrew, newProtoCrew.rosterStatus);
            LastKnownServerStatus[existingProtoCrew.name] = newProtoCrew.rosterStatus;  // FORK: lmp-cs21 (b)
        }

        /// <summary>
        /// FORK: lmp-cs21 (d) -- a kerbal received from the server, with the time it arrived
        /// </summary>
        public class KerbalUpdate
        {
            public ConfigNode Node;
            public DateTime Received;

            public KerbalUpdate(ConfigNode node, DateTime received)
            {
                Node = node;
                Received = received;
            }
        }

        #endregion
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs21: kerbal status kept right across joins (lmp-F10, K1).
//   Change set lmp-cs21
//   lmp-F10: KSP's roster check at a join marks every crewed kerbal Missing before LMP
//   has loaded the server's craft, and LMP sent that to the server; another game's relayed
//   Assigned, applied mid-join without a send, then left the server with Missing (Valentina,
//   KSP Co-op, 2026-12-06 09:07). Here: (a) IsAboardKnownVessel, used by KerbalEvents; (b) the
//   status the server last had per kerbal (LastKnownServerStatus); (d) each received kerbal
//   carries its arrival time and does not overwrite a status this game sent later (LastSent).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs21 (a3): IsAboardKnownVessel skips craft on VesselRemoveSystem's
//   removed list. A tracking-station terminate (SpaceTracking.OnVesselDeleteConfirm) fires
//   onVesselTerminated (LMP adds the craft to RemovedVessels), then StartRespawnPeriod for
//   each crew member, then destroys the craft: (a) found the kerbal still aboard and kept
//   her status, so no Missing was sent (seen in a test with Testy Pod).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: respawns follow time (time-keeping part E).
//   Change set lmp-cs27
//   (E1) CheckRespawns: KSP's KerbalRoster.CheckRosterRespawn every 10 s and after a
//   sync, so a kerbal due back comes back then, in whichever game runs it first (in a
//   test Testy came back 10 min late, at a scene change, and only in the game that lost
//   her). (E3) A status change received from the server is logged ("Kerbal X from the
//   server: Missing -> Available"); a test's log had no line for another game's return
//   of Testy.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-08 - lmp-cs21 (e): EVA swaps send the kerbal once (R4-16, r4).
//   Change set lmp-cs21
//   OnDisabled forgets the EVA swaps (KerbalSwapWindow.Clear).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-08 - R4-43 (r4): crew respawn decided by the server.
//   CrewRespawnText: the server's rule and one line per lost crew member (missing with its
//   return time in UTC and in minutes, or dead), for LMP's status window. CheckRespawns
//   does not run while this game warps when the server has a rule (its clock is then
//   ahead of the server's, which would refuse the kerbal as early and send it back). The
//   received-status log line carries a missing kerbal's return time (UT).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - R4-232 (r4): ProcessKerbalQueue takes the queue whole and loads shorter
//   first names first (stable); LoadKerbal checks AddCrewMember's result and logs a
//   refused kerbal with the kerbals whose names hold its first name. A test game joining
//   after "Bob Kerman"'s file was rewritten (so sent after "Bobuki Kerman") had no Bob.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - R4-233: kerbals are found by name in the whole roster (FindInRoster: Crew,
//   Applicants, Tourist, Unowned) for a removal and for an update; only Crew was looked in, so a
//   server update to an existing applicant, tourist or unowned kerbal was refused as a new one and a
//   removal of one was never applied.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
