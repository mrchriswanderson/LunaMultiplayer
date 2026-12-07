using FinePrint.Utilities;
using LmpClient.Base;
using LmpClient.Events;
using LmpClient.Localization;
using LmpClient.Network;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.TimeSync;
using LmpClient.VesselUtilities;
using LmpCommon.Enums;
using LmpCommon.Time;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using UniLinq;

namespace LmpClient.Systems.Warp
{
    public class WarpSystem : MessageSystem<WarpSystem, WarpMessageSender, WarpMessageHandler>
    {
        #region Fields & properties

        private static DateTime _stoppedWarpingTimeStamp;

        public bool CurrentlyWarping => CurrentSubspace == -1;

        //public bool AloneInCurrentSubspace => !ClientSubspaceList.Any() || ClientSubspaceList.Count(p => p.Value == CurrentSubspace && p.Key != SettingsSystem.CurrentSettings.PlayerName) > 0;

        public WarpEntryDisplay WarpEntryDisplay { get; } = new WarpEntryDisplay();

        private int _currentSubspace = int.MinValue;
        public int CurrentSubspace
        {
            get => _currentSubspace;
            set
            {
                if (_currentSubspace != value)
                {
                    _currentSubspace = value;

                    if (!ClientSubspaceList.ContainsKey(SettingsSystem.CurrentSettings.PlayerName))
                        ClientSubspaceList.TryAdd(SettingsSystem.CurrentSettings.PlayerName, _currentSubspace);
                    else
                        ClientSubspaceList[SettingsSystem.CurrentSettings.PlayerName] = _currentSubspace;

                    MessageSender.SendChangeSubspaceMsg(_currentSubspace);

                    if (_currentSubspace > 0 && !SkipSubspaceProcess)
                    {
                        ProcessNewSubspace();
                        // FORK: lmp-cs27 (E1) -- time jumped: KSP's respawn check now, not at the next scene load
                        KerbalSys.KerbalSystem.Singleton.CheckRespawns();
                    }

                    SkipSubspaceProcess = false;

                    LunaLog.Log($"[LMP]: Locked to subspace {_currentSubspace}, time: {CurrentSubspaceTime}");
                }
            }
        }

        public ConcurrentDictionary<string, int> ClientSubspaceList { get; } = new ConcurrentDictionary<string, int>();
        public ConcurrentDictionary<int, double> Subspaces { get; } = new ConcurrentDictionary<int, double>();
        public double WarpingSubspaceTime { get; set; }
        public int LatestSubspace => Subspaces.Any() ? Subspaces.OrderByDescending(s => s.Value).First().Key : 0;
        private ScreenMessage WarpMessage { get; set; }
        private WarpEvents WarpEvents { get; } = new WarpEvents();
        public bool SkipSubspaceProcess { get; set; }
        public bool WaitingSubspaceIdFromServer { get; set; }
        public bool SyncedToLastSubspace { get; set; }

        public List<SubspaceDisplayEntry> SubspaceEntries { get; set; } = new List<SubspaceDisplayEntry>();

        #endregion

        #region Base overrides

        public override string SystemName { get; } = nameof(WarpSystem);

        protected override bool ProcessMessagesInUnityThread => false;

        protected override void OnDisabled()
        {
            base.OnDisabled();
            GameEvents.onTimeWarpRateChanged.Remove(WarpEvents.OnTimeWarpChanged);
            GameEvents.onLevelWasLoadedGUIReady.Remove(WarpEvents.OnSceneChanged);
            ClientSubspaceList.Clear();
            Subspaces.Clear();
            WarpingSubspaceTime = 0;
            SubspaceEntries.Clear();
            _currentSubspace = int.MinValue;
            SkipSubspaceProcess = false;
            WaitingSubspaceIdFromServer = false;
            SyncedToLastSubspace = false;
            ForcedSync.Clear(); // FORK: lmp-cs16 (13)
            WarpGate.Clear(); // FORK: lmp-cs27 (17)
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            GameEvents.onTimeWarpRateChanged.Add(WarpEvents.OnTimeWarpChanged);
            GameEvents.onLevelWasLoadedGUIReady.Add(WarpEvents.OnSceneChanged);
            if (SettingsSystem.ServerSettings.WarpMode != WarpMode.None)
            {
                SetupRoutine(new RoutineDefinition(100, RoutineExecution.Update, CheckWarpStopped));
                SetupRoutine(new RoutineDefinition(1000, RoutineExecution.Update, WarpIfSpectatingToController));
                SetupRoutine(new RoutineDefinition(5000, RoutineExecution.Update, CheckStuckAtWarp));
                SetupRoutine(new RoutineDefinition(1000, RoutineExecution.Update, SendWarpingTime));
                // FORK: lmp-cs16 (12) -- the server's order to move forward, applied at a safe moment
                SetupRoutine(new RoutineDefinition(1000, RoutineExecution.Update, ApplyForcedSync));
                // FORK: lmp-cs27 (17) -- a warp under way stops when the gate shuts (the hold, a window, another's warp first)
                SetupRoutine(new RoutineDefinition(250, RoutineExecution.Update, EnforceWarpGate));
            }
        }

        #endregion

        #region Update methods

        /// <summary>
        /// If we are spectating this routine checks if the controller has a different subspace and they are more advanced then we warp to it
        /// </summary>
        private void WarpIfSpectatingToController()
        {
            if (VesselCommon.IsSpectating)
            {
                var owner = LockSystem.LockQuery.GetControlLockOwner(FlightGlobals.ActiveVessel.id);
                if (!string.IsNullOrEmpty(owner))
                {
                    var targetPlayerSubspace = GetPlayerSubspace(owner);
                    WarpIfSubspaceIsMoreAdvanced(targetPlayerSubspace);
                }
            }
        }

        /// <summary>
        /// This routine checks if we are stuck at warping and if that's the case it request a new subspace again
        /// </summary>
        private void CheckStuckAtWarp()
        {
            if (CurrentSubspace == -1 && WaitingSubspaceIdFromServer && TimeUtil.IsInInterval(ref _stoppedWarpingTimeStamp, 15000))
            {
                //We've waited for 15 seconds to get a subspace Id and the server didn't assigned one to us so send our subspace again...
                LunaLog.LogError("Detected stuck at warping! Requesting subspace ID again!");
                RequestNewSubspace();
            }
        }

        /// <summary>
        /// This routine checks if we stopped warping.
        /// </summary>
        private void CheckWarpStopped()
        {
            //Caution! When you use the "Warp to next morning" button and the warping is about to finish, 
            //the TimeWarp.CurrentRateIndex will be 0 but you will still be warping!! 
            //That's the reason why we check the TimeWarp.CurrentRate aswell!
            if (TimeWarp.CurrentRateIndex == 0 && Math.Abs(TimeWarp.CurrentRate - 1) < 0.1f && CurrentSubspace == -1 && !WaitingSubspaceIdFromServer)
            {
                WarpEvent.onTimeWarpStopped.Fire();
                RequestNewSubspace();
            }
        }

        /// <summary>
        /// While warping, keep the warping subspace time updated with our own time and broadcast it
        /// so other players can see our relative time in the status window
        /// </summary>
        private void SendWarpingTime()
        {
            if (!CurrentlyWarping) return;

            WarpingSubspaceTime = TimeSyncSystem.UniversalTime - TimeSyncSystem.ServerClockSec;
            MessageSender.SendWarpingTimeMsg(WarpingSubspaceTime);
        }

        // FORK: lmp-cs16 (14) -- the server's order (ForcedSync) applied at the first safe moment; never in an unsafe one
        private DateTime _forcedSyncToldAt;
        private string _forcedSyncToldWhy = string.Empty;

        private void ApplyForcedSync()
        {
            if (!ForcedSync.HasPending) return;
            var target = ForcedSync.PendingSubspace;
            if (!Subspaces.ContainsKey(target)) Subspaces.TryAdd(target, ForcedSync.PendingTimeDifference);
            // Our own warp, or a subspace still being made for us, comes first: it ends in the newest subspace or is pushed again.
            if (CurrentlyWarping || WaitingSubspaceIdFromServer || CurrentSubspace == int.MinValue) return;
            var gap = Subspaces[target] - CurrentSubspaceTimeDifference;
            if (CurrentSubspace == target || gap < 0.5)
            {
                ForcedSync.Clear();
                return;
            }

            // FORK: lmp-cs27 (17) -- no move under the incident hold, nor inside this player's own no-warp window
            var why = WarpGate.HoldOn ? "the server's incident hold is on" : WarpGate.OwnWindow() ? "your own no-warp window is open (/stay off ends it)" : ForcedSync.UnsafeReason(gap);
            if (why != null)
            {
                ForcedSync.DeferredBecause = why;
                if (why != _forcedSyncToldWhy || (LunaComputerTime.UtcNow - _forcedSyncToldAt).TotalSeconds > 60)
                {
                    _forcedSyncToldWhy = why;
                    _forcedSyncToldAt = LunaComputerTime.UtcNow;
                    DisplayMessage($"The newest time is {gap:F0} s ahead: moving forward at the next safe moment (now: {why})", 6f);
                    LunaLog.Log($"[LMP]: Forced sync to subspace {target} ({gap:F1} s) waits: {why}");
                }
                return;
            }

            var reason = ForcedSync.PendingReason;
            ForcedSync.Clear();
            _forcedSyncToldWhy = string.Empty;
            CurrentSubspace = target;
            ForcedSync.LastAppliedSeconds = gap;
            ForcedSync.LastAppliedReason = reason;
            ForcedSync.LastAppliedAt = DateTime.UtcNow;
            ForcedSync.AppliedCount++;
            DisplayMessage($"Moved forward {gap:F0} s to the newest time ({reason})", 8f);
            LunaLog.Log($"[LMP]: Forced sync applied: subspace {target}, {gap:F1} s forward ({reason})");
        }

        // FORK: lmp-cs27 (17) -- stop a warp under way when the gate shuts; tell the player why
        private string _gateToldWhy = string.Empty;
        private DateTime _gateToldAt;

        private bool _gateWasShut;

        private void EnforceWarpGate()
        {
            // FORK: lmp-cs27 (20) -- a window that runs out by this game's clock opens the gate here, before the server's
            // update arrives (which then changes nothing): log it, as for a gate opened by the server
            var shutNow = WarpGate.Shut() != null;
            if (_gateWasShut && !shutNow) LunaLog.Log("[LMP]: Warp gate open");
            _gateWasShut = shutNow;

            if (TimeWarp.fetch == null || TimeWarp.CurrentRateIndex == 0) return;
            var why = SpectatorRole.Active ? SpectatorNoWarp : WarpGate.Shut(); // FORK: lmp-cs20 (15) -- a warp under way stops
            if (why == null)
            {
                var warping = WarpGate.WarpingPlayer;
                // Two warps started at once: the server kept the first; the other stops.
                if (!string.IsNullOrEmpty(warping) && warping != SettingsSystem.CurrentSettings.PlayerName)
                    why = warping + " started warping first: one warp at a time";
            }
            if (why == null) return;
            TimeWarp.SetRate(0, true);
            TellGate("Warp stopped: " + why);
        }

        /// <summary>For the SetRate patch: may a warp start now? Tells the player why not.</summary>
        public bool GateAllowsWarp()
        {
            // FORK: lmp-cs20 (15) -- a spectator never warps on its own (the SetRate patch and the game's warp keys
            // both ask here, before the game is marked as warping); it follows the newest time by the forced sync
            var why = SpectatorRole.Active ? SpectatorNoWarp : WarpGate.WhyNoWarp();
            if (why == null) return true;
            TellGate("No warp: " + why);
            return false;
        }

        // FORK: lmp-cs20 (15)
        private const string SpectatorNoWarp = "you joined as a spectator: you follow the newest time";

        private void TellGate(string text)
        {
            if (text == _gateToldWhy && (LunaComputerTime.UtcNow - _gateToldAt).TotalSeconds < 5) return;
            _gateToldWhy = text;
            _gateToldAt = LunaComputerTime.UtcNow;
            DisplayMessage(text, 6f);
            LunaLog.Log("[LMP]: " + text);
        }

        #endregion

        #region Public methods

        /// <summary>
        /// Perform sync validations and sync to given subspace
        /// </summary>
        public void SyncToSubspace(int subspaceId)
        {
            if (!SafeToSync(subspaceId) && subspaceId > 0)
            {
                DisplayMessage(LocalizationContainer.ScreenText.UnsafeToSync, 5f);
            }
            else
            {
                CurrentSubspace = subspaceId;
            }
        }

        /// <summary>
        /// Perform warp validations
        /// </summary>
        public bool WarpValidation()
        {
            if (SettingsSystem.ServerSettings.WarpMode == WarpMode.None)
            {
                DisplayMessage(LocalizationContainer.ScreenText.WarpDisabled, 5f);
                return false;
            }

            if (WaitingSubspaceIdFromServer && TimeWarp.CurrentRateIndex > 0)
            {
                DisplayMessage(LocalizationContainer.ScreenText.WaitingSubspace, 5f);
                return false;
            }

            if (VesselCommon.IsSpectating && TimeWarp.CurrentRateIndex > 0)
            {
                DisplayMessage(LocalizationContainer.ScreenText.CannotWarpWhileSpectating, 5f);
                return false;
            }

            return true;
        }

        /// <summary>
        /// Changes subspace if the given subspace is more advanced in time
        /// </summary>
        public void WarpIfSubspaceIsMoreAdvanced(int newSubspace)
        {
            if (newSubspace <= 0) return;
            if (Subspaces.TryGetValue(newSubspace, out var newSubspaceTime))
            {
                if (CurrentSubspaceTimeDifference < newSubspaceTime && CurrentSubspace != newSubspace)
                {
                    CurrentSubspace = newSubspace;
                }
            }
        }

        public bool PlayerIsInPastSubspace(string player)
        {
            if (ClientSubspaceList.ContainsKey(player) && CurrentSubspace >= 0)
            {
                var playerSubspace = ClientSubspaceList[player];
                if (playerSubspace == -1)
                    return false;

                return playerSubspace != CurrentSubspace && Subspaces[playerSubspace] < Subspaces[CurrentSubspace];
            }
            return false;
        }

        /// <summary>
        /// Gets the current time on the subspace that we are located
        /// </summary>
        /// <returns></returns>
        public double CurrentSubspaceTime => GetSubspaceTime(CurrentSubspace);

        /// <summary>
        /// Gets the current time difference against the server time on the subspace that we are located
        /// </summary>
        /// <returns></returns>
        public double CurrentSubspaceTimeDifference
        {
            get
            {
                if (CurrentlyWarping)
                    return TimeSyncSystem.UniversalTime - TimeSyncSystem.ServerClockSec;

                return Subspaces.TryGetValue(CurrentSubspace, out var time) ? time : 0;
            }
        }

        /// <summary>
        /// Returns the subspace time sent as parameter.
        /// </summary>
        public double GetSubspaceTime(int subspace)
        {
            if (subspace == -1)
            {
                var warpingResult = TimeSyncSystem.ServerClockSec + WarpingSubspaceTime;
                if (double.IsNaN(warpingResult) || double.IsInfinity(warpingResult) || warpingResult < 0)
                    return 0d;

                return warpingResult;
            }

            if (!Subspaces.ContainsKey(subspace)) return 0d;

            var result = TimeSyncSystem.ServerClockSec + Subspaces[subspace];
            if (double.IsNaN(result) || double.IsInfinity(result) || result < 0)
            {
                LunaLog.LogWarning($"[LMP]: GetSubspaceTime({subspace}) produced invalid result {result} " +
                                   $"(ServerClockSec={TimeSyncSystem.ServerClockSec}, offset={Subspaces[subspace]}). Returning 0.");
                return 0d;
            }

            return result;
        }

        public int GetPlayerSubspace(string playerName)
        {
            return ClientSubspaceList.ContainsKey(playerName) ? ClientSubspaceList[playerName] : 0;
        }

        public void DisplayMessage(string messageText, float messageDuration)
        {
            if (WarpMessage != null)
                WarpMessage.duration = 0f;
            WarpMessage = LunaScreenMsg.PostScreenMessage(messageText, messageDuration, ScreenMessageStyle.UPPER_CENTER);
        }

        public void RemovePlayer(string playerName)
        {
            if (ClientSubspaceList.ContainsKey(playerName))
                ClientSubspaceList.TryRemove(playerName, out _);
        }

        /// <summary>
        /// Returns true if given subspace is equal or earlier in time than our subspace
        /// </summary>
        public bool SubspaceIsEqualOrInThePast(int subspaceId)
        {
            if (!CurrentlyWarping && CurrentSubspace == subspaceId)
                return true;

            if (subspaceId != -1 && Subspaces.TryGetValue(subspaceId, out var subspaceTime))
                return CurrentSubspaceTimeDifference > subspaceTime;

            return false;
        }

        /// <summary>
        /// Returns true if given subspace is earlier in time than our subspace
        /// </summary>
        public bool SubspaceIsInThePast(int subspaceId)
        {
            if (CurrentlyWarping || CurrentSubspace == subspaceId || subspaceId == -1)
                return false;

            if (Subspaces.TryGetValue(subspaceId, out var subspaceTime))
                return CurrentSubspaceTimeDifference > subspaceTime;

            return false;
        }

        public double GetTimeDifferenceWithGivenSubspace(int subspaceId)
        {
            if (subspaceId != -1)
            {
                if (subspaceId == CurrentSubspace)
                    return 0;

                if (Subspaces.TryGetValue(subspaceId, out var subspaceTime))
                    return subspaceTime - CurrentSubspaceTimeDifference;
            }

            return double.MaxValue;
        }

        /// <summary>
        /// Here we warp and we set the time to the current subspace
        /// </summary>
        public void ProcessNewSubspace()
        {
            TimeSyncSystem.Singleton.SetGameTime(CurrentSubspaceTime);
            WarpEvent.onTimeWarpStopped.Fire();
        }

        #endregion

        #region Private methods

        /// <summary>
        /// Checks if it's safe to sync to another subspace
        /// </summary>
        private static bool SafeToSync(int subspaceId)
        {
            if (SettingsSystem.CurrentSettings.IgnoreSyncChecks) return true;

            if (HighLogic.LoadedScene != GameScenes.FLIGHT || FlightGlobals.ActiveVessel == null) return true;
            if (VesselCommon.IsSpectating) return false;
            if (FlightGlobals.ActiveVessel.situation <= Vessel.Situations.FLYING) return true;

            if (FlightGlobals.ActiveVessel.orbit.eccentricity < 1)
            {
                return CelestialUtilities.GetMinimumOrbitalDistance(FlightGlobals.ActiveVessel.mainBody, 1f) < FlightGlobals.ActiveVessel.orbit.PeR;
            }

            return false;
        }

        /// <summary>
        /// Task that requests a new subspace to the server.
        /// </summary>
        private void RequestNewSubspace()
        {
            WaitingSubspaceIdFromServer = true;
            MessageSender.SendNewSubspace();
            _stoppedWarpingTimeStamp = LunaComputerTime.UtcNow;
        }

        #endregion
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs16: the master keeps time (phase A, forced sync).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs16-master-time-authority.md
//   (12) to (14) ApplyForcedSync, every second: the server's order applied at the first
//   safe moment (ForcedSync.UnsafeReason), with a screen message and a log line; while
//   unsafe, a message when the reason changes and once a minute. Not during our own warp.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: the warp gate.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs27-warp-gate.md
//   (17) The warp gate: EnforceWarpGate (every 250 ms) stops a warp under way when the
//   hold or a window shuts the gate, or when another player's warp started first;
//   GateAllowsWarp for the SetRate patch; ApplyForcedSync waits under the hold and inside
//   the player's own window. Each refusal on screen and in the log, at most every 5 s.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: respawns follow time (time-keeping part E).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs27-warp-gate.md
// 2026-12-06 - lmp-cs27 (E1): KerbalSystem.CheckRespawns after a sync, when time jumps.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27 (20): "Warp gate open" logged when a window runs out by this game's
//   clock (8801: no line at a window's expiry, only at /stay off).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs20 (15): a spectator never warps on its own.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs20-spectator.md
//   GateAllowsWarp (the SetRate patch, the game's warp keys) refuses with "No warp: you
//   joined as a spectator: you follow the newest time"; EnforceWarpGate stops a warp
//   under way. The forced sync (lmp-cs16) moves it to the newest time.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
