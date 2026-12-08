using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Utilities;
using LmpCommon.Enums;
using System;
using System.Collections.Concurrent;
using System.Threading;

namespace LmpClient.Systems.KerbalSys
{
    // FORK: lmp-cs21 (e) -- R4-16: a kerbal going out on EVA or boarding a craft is moved by stock KSP with
    // Part.RemoveCrewmember (status Available, with the event) and then Part.AddCrewmember (Assigned, with the
    // event). LMP sent both, each on its own task, so the two could reach the server in either order: a crewed
    // kerbal was left Available in every other game until the next send (3 s at Master in r3 test-10). During
    // such a swap the kerbal's status changes are kept in this game and not sent; when the swap ends (the EVA
    // craft or the boarded craft sent) the kerbal is sent once, a few frames after the craft, as Assigned.
    /// <summary>
    /// The EVA swaps (going out, boarding) under way in this game, by kerbal name
    /// </summary>
    public static class KerbalSwapWindow
    {
        /// <summary>The longest a swap holds a kerbal's status; after it the kerbal is sent as it stands</summary>
        public const float MaxSeconds = 5f;

        /// <summary>Frames between the craft's send and the kerbal's, so the craft goes first</summary>
        public const int FramesAfterCraft = 5;

        public const string Eva = "EVA";
        public const string Boarding = "boarding";

        private class Swap
        {
            public int Id;
            public string Kind;
            public Guid EvaVesselId;
            public bool Ending;
        }

        private static readonly ConcurrentDictionary<string, Swap> Swaps = new ConcurrentDictionary<string, Swap>();
        private static int _lastId;

        /// <summary>
        /// A kerbal's swap begins (Harmony prefixes of FlightEVA.spawnEVA and KerbalEVA.proceedAndBoard, before
        /// stock moves the kerbal). <paramref name="evaVesselId"/> is the EVA craft that dies at a boarding.
        /// </summary>
        public static void Begin(string kerbalName, string kind, Guid evaVesselId)
        {
            if (string.IsNullOrEmpty(kerbalName) || MainSystem.NetworkState < ClientState.Running) return;

            var swap = new Swap { Id = Interlocked.Increment(ref _lastId), Kind = kind, EvaVesselId = evaVesselId };
            Swaps[kerbalName] = swap;
            LunaLog.Log($"[LMP]: Kerbal {kerbalName}: {kind} begun; its status is kept here, not sent, until the {kind} ends (lmp-cs21 e)");

            var id = swap.Id;
            CoroutineUtil.StartDelayedRoutine("lmp-cs21 swap timeout", () =>
            {
                if (Swaps.TryGetValue(kerbalName, out var s) && s.Id == id && !s.Ending)
                    End(kerbalName, $"not ended after {MaxSeconds:0} s", 0);
            }, MaxSeconds);
        }

        /// <summary>True while the kerbal's swap is under way (its status changes are not sent)</summary>
        public static bool IsHeld(string kerbalName, out string kind)
        {
            kind = null;
            if (string.IsNullOrEmpty(kerbalName) || !Swaps.TryGetValue(kerbalName, out var swap)) return false;
            kind = swap.Kind;
            return true;
        }

        /// <summary>True for an EVA craft that is dying because its kerbal boards (removed as "Boarded" by the crew system)</summary>
        public static bool IsBoardingEvaVessel(Guid vesselId)
        {
            if (vesselId == Guid.Empty) return false;
            foreach (var swap in Swaps.Values)
            {
                if (swap.Kind == Boarding && swap.EvaVesselId == vesselId) return true;
            }
            return false;
        }

        /// <summary>The swap ends: <paramref name="framesDelay"/> frames later the kerbal is sent once, then the hold is lifted</summary>
        public static void End(string kerbalName, string how, int framesDelay)
        {
            if (string.IsNullOrEmpty(kerbalName) || !Swaps.TryGetValue(kerbalName, out var swap) || swap.Ending) return;
            swap.Ending = true;

            var id = swap.Id;
            CoroutineUtil.StartFrameDelayedRoutine("lmp-cs21 swap end", () =>
            {
                if (!Swaps.TryGetValue(kerbalName, out var s) || s.Id != id) return;
                Swaps.TryRemove(kerbalName, out _);
                SendOnce(kerbalName, s.Kind, how);
            }, Math.Max(0, framesDelay));
        }

        /// <summary>The swap did not happen (stock refused the EVA): lift the hold, send nothing</summary>
        public static void Cancel(string kerbalName)
        {
            if (!string.IsNullOrEmpty(kerbalName) && Swaps.TryRemove(kerbalName, out var swap))
                LunaLog.Log($"[LMP]: Kerbal {kerbalName}: {swap.Kind} did not start; nothing sent (lmp-cs21 e)");
        }

        /// <summary>Forget every swap (the system is disabled)</summary>
        public static void Clear() => Swaps.Clear();

        private static void SendOnce(string kerbalName, string kind, string how)
        {
            try
            {
                var kerbal = HighLogic.CurrentGame?.CrewRoster?[kerbalName];
                if (kerbal == null || KerbalSystem.Singleton == null || !KerbalSystem.Singleton.Enabled) return;

                // A kerbal aboard a craft in this game is Assigned: stock may have left the interim Available (or a
                // Missing) of the swap in place
                if (kerbal.rosterStatus != ProtoCrewMember.RosterStatus.Assigned && IsAboardAVessel(kerbal, out var vesselName))
                {
                    LunaLog.Log($"[LMP]: Kerbal {kerbalName} was {kerbal.rosterStatus} aboard {vesselName} after the {kind}: set to Assigned (lmp-cs21 e)");
                    KerbalSystem.Singleton.SetKerbalStatusWithoutTriggeringEvent(kerbal, ProtoCrewMember.RosterStatus.Assigned);
                }

                if (LockSystem.LockQuery.KerbalLockExists(kerbalName) && !LockSystem.LockQuery.KerbalLockBelongsToPlayer(kerbalName, SettingsSystem.CurrentSettings.PlayerName))
                {
                    LunaLog.Log($"[LMP]: Kerbal {kerbalName}: {kind} {how}; another player holds the kerbal, nothing sent (lmp-cs21 e)");
                    return;
                }

                KerbalSystem.Singleton.MessageSender.SendKerbal(kerbal);
                LunaLog.Log($"[LMP]: Kerbal {kerbalName}: {kind} {how}; sent once as {kerbal.rosterStatus} (lmp-cs21 e)");
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Kerbal {kerbalName}: sending after the {kind} failed: {e}");
            }
        }

        private static bool IsAboardAVessel(ProtoCrewMember kerbal, out string vesselName)
        {
            vesselName = null;
            foreach (var vessel in FlightGlobals.Vessels)
            {
                if (vessel == null || vessel.state == Vessel.State.DEAD) continue;
                if (vessel.GetVesselCrew().Contains(kerbal))
                {
                    vesselName = vessel.vesselName;
                    return true;
                }
            }
            return false;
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
// 2026-12-08 - lmp-cs21 (e): EVA swaps send the kerbal once (R4-16, r4).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs21-kerbal-status.md sec. 5
//   A new file. From the Harmony prefixes of FlightEVA.spawnEVA and
//   KerbalEVA.proceedAndBoard until the EVA craft or the boarded craft is sent,
//   KerbalEvents.StatusChange sends nothing for the kerbal; then the kerbal is sent
//   once, FramesAfterCraft frames after the craft, as Assigned when it is aboard.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
