using FinePrint.Utilities;
using LmpClient.Base;
using LmpClient.Events;
using LmpClient.Localization;
using LmpClient.Network;
using LmpClient.Systems.Chat;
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
            WarpFollow.Clear(); // FORK: lmp-cs42 (4)
            // FORK: lmp-cs41 (19) -- a new connection reports busy afresh; a turn may be asked again at once
            _busySent = string.Empty;
            _busySentAt = DateTime.MinValue;
            _turnAskedAt = DateTime.MinValue;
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
                // FORK: R4-347 (r4) -- every frame while warping: never past the stop before a shared alarm
                SetupRoutine(new RoutineDefinition(0, RoutineExecution.Update, HoldAlarmStopEveryFrame));
                // FORK: lmp-cs41 (19) -- this game's busy state (WarpGate.WarpTurnBusy) told to the server's warp turns
                SetupRoutine(new RoutineDefinition(1000, RoutineExecution.Update, ReportWarpTurnBusy));
                // FORK: lmp-cs42 (4) -- B1: a spectator warps along with the pilot it watches
                SetupRoutine(new RoutineDefinition(250, RoutineExecution.Update, WarpFollow.Step));
            }
        }

        #endregion

        #region Update methods

        /// <summary>
        /// If we are spectating this routine checks if the controller has a different subspace and they are more advanced then we warp to it
        /// </summary>
        private void WarpIfSpectatingToController()
        {
            if (VesselCommon.IsSpectating && !WarpFollow.Following) // FORK: lmp-cs42 (4) -- a follower joins the pilot's subspace itself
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
                // FORK: R4-237 (r4) -- this game's own warp ended here: the moment it was warped to is the player's to use
                _ownWarpEndedAt = LunaComputerTime.UtcNow;
                _ownWarpEndedUt = TimeSyncSystem.UniversalTime;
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

        // FORK: R4-237 (r4) -- a game that warps itself to a moment (30 s before a Mun pass, to take a reading there) was jumped
        //   239,876 s on by a waiting forced sync one second after its warp ended. The jump now waits this long after this game's
        //   own warp ends (an AI takes 30-90 s a call; a warp under way again ends the wait the same way).
        private const double OwnWarpGraceSeconds = 180;
        private DateTime _ownWarpEndedAt = DateTime.MinValue;
        private double _ownWarpEndedUt;

        /// <summary>FORK: R4-237 (r4) -- why the forced sync waits for this game's own warp's end moment, or null.</summary>
        private string OwnWarpGrace()
        {
            var since = (LunaComputerTime.UtcNow - _ownWarpEndedAt).TotalSeconds;
            if (since < 0 || since >= OwnWarpGraceSeconds) return null;
            return $"your own warp ended at UT {_ownWarpEndedUt:F0}: {OwnWarpGraceSeconds:F0} s to act there first (until {_ownWarpEndedAt.AddSeconds(OwnWarpGraceSeconds):HH:mm:ss} UTC)";
        }

        /// <summary>FORK: R4-235 (r4) -- when this connection's first game scene set the subspace (a join), UTC.</summary>
        public DateTime FirstSceneAt { get; set; } = DateTime.MinValue;
        private const double JoinLoadSeconds = 60;

        /// <summary>
        /// FORK: R4-235 (r4) -- in the first JoinLoadSeconds after a join: a craft from the server still queued to load at this
        /// game's time (protos from later times wait for the clock and do not count), or null.
        /// </summary>
        private string ServerCraftLoading()
        {
            var since = (LunaComputerTime.UtcNow - FirstSceneAt).TotalSeconds;
            if (since < 0 || since >= JoinLoadSeconds) return null;
            var ut = TimeSyncSystem.UniversalTime;
            foreach (var queue in VesselProtoSys.VesselProtoSystem.Singleton.VesselProtos.Values)
                if (queue.TryPeek(out var proto) && proto.GameTime <= ut) return "craft from the server are still loading after the join";
            return null;
        }

        // FORK: lmp-cs16 (14) -- the server's order (ForcedSync) applied at the first safe moment; never in an unsafe one
        private DateTime _forcedSyncToldAt;
        private string _forcedSyncToldWhy = string.Empty;
        private static readonly global::System.Text.RegularExpressions.Regex DigitsOut = new global::System.Text.RegularExpressions.Regex("[0-9]+([.,][0-9]+)?"); // FORK: R4-241 (r4)

        private void ApplyForcedSync()
        {
            if (!ForcedSync.HasPending) return;
            var target = ForcedSync.PendingSubspace;
            if (!Subspaces.ContainsKey(target)) Subspaces.TryAdd(target, ForcedSync.PendingTimeDifference);
            // Our own warp, or a subspace still being made for us, comes first: it ends in the newest subspace or is pushed again.
            if (CurrentlyWarping || WaitingSubspaceIdFromServer || CurrentSubspace == int.MinValue) return;
            if (WarpFollow.Following) return; // FORK: lmp-cs42 (4) -- a follower's warp ends in the pilot's subspace first
            var gap = Subspaces[target] - CurrentSubspaceTimeDifference;
            if (CurrentSubspace == target || gap < 0.5)
            {
                ForcedSync.Clear();
                return;
            }

            // FORK: lmp-cs27 (17) -- no move under the incident hold, nor inside this player's own no-warp window
            // FORK: R4-237 (r4) -- nor in the first OwnWarpGraceSeconds after this game's own warp ended
            // FORK: R4-235 (r4) -- nor while the server's craft are still being loaded after a join (a crewed craft not yet in the
            // game would not be seen by the safe test)
            var why = WarpGate.HoldOn ? "the server's incident hold is on" : WarpGate.OwnWindow() ? "your own no-warp window is open (/stay off ends it)" : OwnWarpGrace() ?? ServerCraftLoading() ?? ForcedSync.UnsafeReason(gap);
            if (why != null)
            {
                ForcedSync.DeferredBecause = why;
                // FORK: R4-241 (r4) -- told once per reason, its numbers left out of the comparison: a reason with a countdown ("into
                // Kerbin's air in 511 s", "into the sphere of Mun in N s", "N m away") was logged and shown every second
                var whyKey = DigitsOut.Replace(why, "#");
                if (whyKey != _forcedSyncToldWhy || (LunaComputerTime.UtcNow - _forcedSyncToldAt).TotalSeconds > 60)
                {
                    _forcedSyncToldWhy = whyKey;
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
            ResumeAfterPause(); // FORK: lmp-cs41 (34) -- R11

            if (TimeWarp.fetch == null || TimeWarp.CurrentRateIndex == 0) return;
            if (WarpFollow.Following) return; // FORK: lmp-cs42 (4) -- a follower's rate is the pilot's: the pilot's warp obeys the gate
            var me = SettingsSystem.CurrentSettings.PlayerName;
            // FORK: lmp-cs41 (18) -- R4-126: this player's own window does not stop its warp (ShutFor, was Shut)
            var why = SpectatorRole.Active ? SpectatorNoWarp : WarpGate.ShutFor(me); // FORK: lmp-cs20 (15) -- a warp under way stops
            if (why == null)
            {
                // FORK: lmp-cs41 (18) -- another player holds the warp turn (it was given while this warp ran, or this
                // warp began before this game heard of the turn)
                var owner = WarpGate.TurnOwner;
                // FORK: lmp-cs41 (30); lmp-cs41 (36) -- R4-234: TurnRefusal (spent turn, own flight hold) decides
                if (!string.IsNullOrEmpty(owner) && WarpGate.TurnRefusal(me) != null)
                    why = owner + " has the warp turn";
            }
            if (why == null)
            {
                var warping = WarpGate.WarpingPlayer;
                // Two warps started at once: the server kept the first; the other stops.
                if (!string.IsNullOrEmpty(warping) && warping != me)
                    why = warping + " started warping first: one warp at a time";
            }
            if (why == null)
            {
                EaseForAlarm(); // FORK: lmp-cs41 (29) -- phase 2
                return;
            }
            RememberForResume(); // FORK: lmp-cs41 (34) -- R11
            StopWarp(); // FORK: R4-347 (r4) -- KSP's warp-to cancelled too (it raised the rate again)
            TellGate("Warp stopped: " + why);
        }

        /// <summary>
        /// FORK: R4-347 (r4) -- stops a warp: KSP's warp-to (the game's "warp to", the AI Bridge's warps) cancelled first, then
        /// the rate set to 0. A rate set alone lost to a warp-to, which raises the rate again every frame.
        /// </summary>
        private static void StopWarp()
        {
            try { TimeWarp.fetch.CancelAutoWarp(); } catch (Exception) { }
            TimeWarp.SetRate(0, true);
        }

        private string _alarmHeldFor = string.Empty;

        /// <summary>
        /// FORK: R4-347 (r4) -- every frame while warping: a warp never runs past the stop 60 s before the next shared alarm. The
        /// 250 ms ease below lost to KSP's warp-to, which raises the rate again every frame: a warp-to started 16 s before a stop ran
        /// 50,888 s past it in 2 s, across a sphere change, and the server set the clock back (the craft came out on a wrong path,
        /// R4-348). When the next two frames at this rate could reach the stop, the warp-to is cancelled and the rate stepped
        /// down (to 0 at the stop). A warp-to whose own end comes before the stop slows down by itself and never meets this.
        /// </summary>
        private void HoldAlarmStopEveryFrame()
        {
            if (TimeWarp.fetch == null || TimeWarp.CurrentRateIndex == 0 || WarpFollow.Following || SpectatorRole.Active) return;
            if (Planetarium.fetch == null) return;
            var now = Planetarium.GetUniversalTime();
            var alarm = WarpGate.NextAlarm(now);
            if (alarm == null) return;
            var left = alarm.Ut - WarpGate.AlarmLead - now;
            var rates = TimeWarp.WarpMode == TimeWarp.Modes.HIGH ? TimeWarp.fetch.warpRates : TimeWarp.fetch.physicsWarpRates;
            var index = TimeWarp.CurrentRateIndex;
            // (game time per frame is the rate times the frame's time, up to Unity's longest frame)
            var frame = Math.Max(UnityEngine.Time.unscaledDeltaTime, UnityEngine.Time.maximumDeltaTime);
            var to = index;
            while (to > 0 && (left <= 0 || rates[to] * frame * 2.0 > left)) to--;
            if (to == index) return;
            try { TimeWarp.fetch.CancelAutoWarp(); } catch (Exception) { }
            TimeWarp.SetRate(to, true);
            var said = alarm.Owner + "|" + alarm.Name + "|" + alarm.Ut.ToString("F0") + "|" + (to == 0 ? "0" : "down");
            if (said == _alarmHeldFor) return;
            _alarmHeldFor = said;
            if (to == 0) TellGate("Warp stopped " + WarpGate.AlarmLead.ToString("F0") + " s before " + WarpGate.DescribeAlarm(alarm));
            else LunaLog.Log("[LMP]: Warp held down to " + rates[to] + "x for " + WarpGate.DescribeAlarm(alarm) + " (" + left.ToString("F0") + " s to the stop; a warp-to was cancelled)");
        }

        // FORK: lmp-cs41 (34) -- R11: a warp stopped by a pause (the server's checkpoint in a long warp, or a player's /warp pause) goes on
        // by itself at the rate it had, once the gate opens for this game again, within the pause's time and 30 s: a player need not press
        // warp again after each checkpoint. Not in a game the AI Bridge drives (it hooks WarpTurnBusy): the bridge resumes its own
        // programs' warps to their ends, and a warp with no end of its own must not go on there unasked. A warp the player starts or stops
        // by hand meanwhile, a change of warp mode, or the time running out forgets it.
        private int _resumeIndex = -1;
        private TimeWarp.Modes _resumeMode;
        private DateTime _resumeUntil;

        private void RememberForResume()
        {
            _resumeIndex = -1;
            if (WarpGate.Paused() == null || WarpGate.WarpTurnBusy != null || TimeWarp.CurrentRateIndex <= 0) return;
            _resumeIndex = TimeWarp.CurrentRateIndex;
            _resumeMode = TimeWarp.WarpMode;
            _resumeUntil = DateTime.UtcNow.AddSeconds(Math.Max(30, WarpGate.PauseSecondsLeft) + 30);
        }

        private void ResumeAfterPause()
        {
            if (_resumeIndex <= 0 || TimeWarp.fetch == null) return;
            if (DateTime.UtcNow > _resumeUntil || TimeWarp.WarpMode != _resumeMode || TimeWarp.CurrentRateIndex != 0 || SpectatorRole.Active)
            {
                _resumeIndex = -1;
                return;
            }
            // (still paused, or another reason holds this game's warp: wait, without telling the player each time)
            if (WarpGate.Paused() != null || WarpGate.WhyNoWarp() != null) return;
            var index = _resumeIndex;
            _resumeIndex = -1;
            var rates = TimeWarp.WarpMode == TimeWarp.Modes.HIGH ? TimeWarp.fetch.warpRates : TimeWarp.fetch.physicsWarpRates;
            if (index >= rates.Length) return;
            // (through the SetRate patch, as a key press: the gate is asked again and the server hears of the warp)
            TimeWarp.SetRate(index, false);
            if (TimeWarp.CurrentRateIndex == 0)
            {
                // (the gate or the game refused it: the patch has told the player why)
                LunaLog.Log("[LMP]: Warp not resumed after the pause: refused");
                return;
            }
            DisplayMessage("Warp goes on after the pause (" + rates[index] + "x)", 6f);
            LunaLog.Log("[LMP]: Warp resumed after the pause at " + rates[index] + "x");
        }

        // FORK: lmp-cs41 (29) -- phase 2: a warp eases down so that it ends 60 s of game time before the next shared alarm, whoever
        // warps (R8), the keys and other mods included: each check (every 250 ms) the rate steps down while two real seconds at it
        // would pass the stop; at the stop it ends, and the game says for which alarm (the server's guard holds the time there too)
        private void EaseForAlarm()
        {
            var now = Planetarium.GetUniversalTime();
            var alarm = WarpGate.NextAlarm(now);
            if (alarm == null) return;
            var left = alarm.Ut - WarpGate.AlarmLead - now;
            if (left <= 0)
            {
                StopWarp(); // FORK: R4-347 (r4) -- KSP's warp-to cancelled too
                TellGate("Warp stopped " + WarpGate.AlarmLead.ToString("F0") + " s before " + WarpGate.DescribeAlarm(alarm));
                return;
            }
            var rates = TimeWarp.WarpMode == TimeWarp.Modes.HIGH ? TimeWarp.fetch.warpRates : TimeWarp.fetch.physicsWarpRates;
            var index = TimeWarp.CurrentRateIndex;
            var to = index;
            // (test-14: smooth steps at two seconds' lead stopped a warp 38 s before the alarm instead of 60: a smooth change lags behind the
            // 250 ms checks; the steps are instant now, with three seconds' lead, so the last rate before the stop is a slow one)
            while (to > 0 && rates[to] * 3.0 > left) to--;
            if (to == index) return;
            TimeWarp.SetRate(to, true);
            LunaLog.Log("[LMP]: Warp eases down to " + rates[to] + "x for " + WarpGate.DescribeAlarm(alarm) + " (" + left.ToString("F0") + " s to the stop)");
        }

        /// <summary>For the SetRate patch: may a warp start now? Tells the player why not.</summary>
        public bool GateAllowsWarp()
        {
            // FORK: lmp-cs20 (15) -- a spectator never warps on its own (the SetRate patch and the game's warp keys
            // both ask here, before the game is marked as warping); it follows the newest time by the forced sync
            var why = SpectatorRole.Active ? SpectatorNoWarp : WarpGate.WhyNoWarp();
            if (why == null) return true;
            if (!SpectatorRole.Active) AskWarpTurn(); // FORK: lmp-cs41 (18)
            TellGate("No warp: " + why);
            return false;
        }

        // FORK: lmp-cs41 (18) -- pressing warp during another player's turn asks the server for one ("/warp turn" in the chat,
        // which the server answers with the place in the queue), at most every 30 s and only when not queued yet
        private DateTime _turnAskedAt = DateTime.MinValue;

        private void AskWarpTurn()
        {
            var me = SettingsSystem.CurrentSettings.PlayerName;
            if (!WarpGate.ServerKeepsTurns || WarpGate.TurnRefusal(me) == null || WarpGate.QueuePlace > 0 || WarpGate.ShutFor(me) != null) return;
            if ((LunaComputerTime.UtcNow - _turnAskedAt).TotalSeconds < 30) return;
            _turnAskedAt = LunaComputerTime.UtcNow;
            ChatSystem.Singleton.MessageSender.SendChatMsg("/warp turn", false);
            LunaLog.Log("[LMP]: Warp turn asked (" + WarpGate.TurnOwner + " has it)");
        }

        // FORK: lmp-cs41 (19) -- this game's busy state for the server's warp turns: sent when it changes, and every 60 s while
        // busy (the server drops a report not renewed); only to a server that keeps turns, never from a spectator
        private string _busySent = string.Empty;
        private DateTime _busySentAt = DateTime.MinValue;
        private bool _busyFailed;
        private string _holdSent = string.Empty; // FORK: lmp-cs41 (26) -- phase 3

        private void ReportWarpTurnBusy()
        {
            if (SpectatorRole.Active || !WarpGate.ServerKeepsTurns) return;
            var busy = string.Empty;
            var ask = WarpGate.WarpTurnBusy;
            if (ask != null)
            {
                try
                {
                    busy = (ask() ?? string.Empty).Trim();
                    _busyFailed = false;
                }
                catch (Exception e)
                {
                    if (!_busyFailed) LunaLog.LogWarning("[LMP]: WarpGate.WarpTurnBusy threw (counted as not busy): " + e.Message);
                    _busyFailed = true;
                    busy = string.Empty;
                }
            }
            if (busy.Length > 200) busy = busy.Substring(0, 200);
            // FORK: lmp-cs41 (26) -- phase 3: the flight hold of the craft flown, sent with the busy state: on a change of either,
            // and every 60 s while either stands
            var hold = WarpFlightHold.Step();
            var same = busy == _busySent && hold == _holdSent;
            if (same && ((busy.Length == 0 && hold.Length == 0) || (LunaComputerTime.UtcNow - _busySentAt).TotalSeconds < 60)) return;
            if (busy != _busySent) LunaLog.Log("[LMP]: Warp turn: " + (busy.Length == 0 ? "no longer busy" : "busy (" + busy + ")"));
            if (hold != _holdSent) LunaLog.Log("[LMP]: Flight hold: " + (hold.Length == 0 ? "off" : "on (" + hold + ")"));
            _busySent = busy;
            _holdSent = hold;
            _busySentAt = LunaComputerTime.UtcNow;
            MessageSender.SendWarpStateMsg(busy, hold);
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
                // FORK: R4-235 (r4) -- not forward past the moment another craft (crewed, or this game's) would go into the air
                // or down to the ground on rails: the active craft is SafeToSync's to judge
                if (subspaceId > 0 && !SettingsSystem.CurrentSettings.IgnoreSyncChecks && Subspaces.TryGetValue(subspaceId, out var targetDifference))
                {
                    var forward = targetDifference - CurrentSubspaceTimeDifference;
                    if (forward > 0.5)
                    {
                        var active = HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ActiveVessel != null ? FlightGlobals.ActiveVessel.id : Guid.Empty;
                        var trap = ForcedSync.OtherCraftReason(forward, active);
                        if (trap != null)
                        {
                            DisplayMessage($"Not synced ({forward:F0} s forward): {trap}", 8f);
                            LunaLog.Log($"[LMP]: Sync to subspace {subspaceId} ({forward:F1} s) refused: {trap}");
                            return;
                        }
                    }
                }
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
            WarpFollow.Forget(playerName); // FORK: lmp-cs42 (4)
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
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs16: the master keeps time (phase A, forced sync).
//   Change set lmp-cs16
//   (12) to (14) ApplyForcedSync, every second: the server's order applied at the first
//   safe moment (ForcedSync.UnsafeReason), with a screen message and a log line; while
//   unsafe, a message when the reason changes and once a minute. Not during our own warp.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: the warp gate.
//   Change set lmp-cs27
//   (17) The warp gate: EnforceWarpGate (every 250 ms) stops a warp under way when the
//   hold or a window shuts the gate, or when another player's warp started first;
//   GateAllowsWarp for the SetRate patch; ApplyForcedSync waits under the hold and inside
//   the player's own window. Each refusal on screen and in the log, at most every 5 s.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: respawns follow time (time-keeping part E).
//   Change set lmp-cs27
// 2026-12-06 - lmp-cs27 (E1): KerbalSystem.CheckRespawns after a sync, when time jumps.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27 (20): "Warp gate open" logged when a window runs out by this game's
//   clock (seen in a test: no line at a window's expiry, only at /stay off).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs20 (15): a spectator never warps on its own.
//   Change set lmp-cs20
//   GateAllowsWarp (the SetRate patch, the game's warp keys) refuses with "No warp: you
//   joined as a spectator: you follow the newest time"; EnforceWarpGate stops a warp
//   under way. The forced sync (lmp-cs16) moves it to the newest time.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (18) EnforceWarpGate stops a warp under way for the hold or another player's window
//   (WarpGate.ShutFor: this player's own window no longer stops it, R4-126) and when
//   another player holds the warp turn ("Warp stopped: <owner> has the warp turn").
//   GateAllowsWarp: a warp refused for another's turn while this player is not queued
//   sends "/warp turn" to the server (not relayed; at most every 30 s), which queues it
//   and answers with its place.
//   (19) ReportWarpTurnBusy, every second: WarpGate.WarpTurnBusy (set by another mod)
//   asked safely; the State message sent when it changes and every 60 s while busy, only
//   to a server that keeps turns and never from a spectator.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 3): ReportWarpTurnBusy also sends the flight hold
//   (WarpFlightHold.Step), on a change of busy or hold and every 60 s while either stands.
//   Change set lmp-cs41 (26).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 2): EaseForAlarm, from EnforceWarpGate: the rate steps down
//   while two real seconds at it would pass the stop 60 s before the next shared alarm,
//   and the warp ends there with a line on screen. Change set lmp-cs41 (29).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (34): R11, a warp stopped by a pause (the server's checkpoint, or
//   a player's /warp pause) goes on by itself at its rate once the gate opens for this
//   game again (RememberForResume at the stop, ResumeAfterPause every check), through the
//   SetRate patch; not where the AI Bridge hooks WarpTurnBusy (it resumes its programs'
//   warps itself). Change set lmp-cs41 (34).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs42 (4): B1, a spectator following a pilot's warp (WarpFollow).
//   Change set lmp-cs42
//   WarpFollow.Step every 250 ms; cleared on disable, a player forgotten when it leaves;
//   while following: WarpIfSpectatingToController, ApplyForcedSync and EnforceWarpGate
//   leave the follower alone (its warp ends in the pilot's subspace).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (36): R4-234, a flight warps inside its own hold past another
//   player's turn. EnforceWarpGate stops a warp for another's turn only when TurnRefusal says so.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - R4-235: the manual Sync button does not move forward past the moment another
//   craft (crewed, or this game's) would go into the air or down to the ground on rails
//   (ForcedSync.OtherCraftReason, the active craft left to SafeToSync); IgnoreSyncChecks skips it.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - R4-237: a game's own warp's end moment is the player's. A game warped itself to
//   30 s before its first Mun pass to take a reading there; its forced sync, waiting through the
//   burn and the sphere entry, was applied one second after that warp ended and carried it
//   239,876 s past the pass. CheckWarpStopped notes when this game's own warp ends (a follower's
//   never passes there); ApplyForcedSync waits OwnWarpGraceSeconds (180) after it, saying so on
//   screen and in the log with the time it waits until.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - R4-241: a waiting forced sync is told once per reason again. Reasons with a
//   countdown (R4-235's "into Kerbin's air in 511 s", R4-120's sphere change "in N s", a craft
//   "N m away") differed every second, so the log line and the screen message came every second
//   (a test log: 60 lines a minute). The comparison leaves the numbers out; a reason is still
//   told again after 60 s, with its numbers then.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - R4-235: after a join the forced sync waits while a craft from the server is
//   still queued to load at this game's time (ServerCraftLoading, the first 60 s after the
//   first scene): a crewed craft not yet in the game would not be seen by the safe test.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-15 - R4-347 (r4): a warp never runs past the stop before a shared alarm. KSP's
//   warp-to raises the rate again every frame, so the 250 ms ease lost to it: a warp-to
//   started 16 s before a stop ran 50,888 s past it in 2 s, across a sphere change, and the
//   server set the clock back. HoldAlarmStopEveryFrame steps the rate down every frame once
//   two frames could reach the stop, cancelling the warp-to; every stop of a warp here
//   (StopWarp) cancels KSP's warp-to before setting the rate to 0.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
