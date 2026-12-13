using LmpClient.Base;
using LmpClient.VesselUtilities;
using UnityEngine;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;

namespace LmpClient.Systems.Warp
{
    public class WarpEvents : SubSystem<WarpSystem>
    {
        /// <summary>
        /// Event triggered when time warp is changed
        /// </summary>
        public void OnTimeWarpChanged()
        {
            if (TimeWarp.CurrentRateIndex > 0)
            {
                // FORK: lmp-cs42 (4) -- a follower's own rate change (WarpFollow): allowed, and no warping subspace (nothing on the wire)
                if (WarpFollow.Following) return;

                // FORK: lmp-cs27 (18) -- the game's warp keys call TimeWarp's private setRate, not the public SetRate
                // that the SetRate patch guards: refuse here, under a shut warp gate, before this game is marked as
                // warping (subspace -1), so no subspace is made (seen in a test, 2026-12-06: 17 subspaces from key presses)
                if (!System.GateAllowsWarp())
                {
                    TimeWarp.SetRate(0, true);
                    return;
                }

                if (!System.WarpValidation() || VesselCommon.IsSpectating)
                    TimeWarp.SetRate(0, true);

                if (System.CurrentSubspace != -1)
                {
                    //We are warping so set the subspace to -1
                    System.CurrentSubspace = -1;
                }
            }
            //Detecting here if warp has stopped (TimeWarp.CurrentRateIndex == 0 && System.CurrentSubspace == -1) is not reliable so we use a routine to check it
        }

        /// <summary>
        /// Event triggered when scene has changed. We force the player when loading the game to go to the latest subspace
        /// </summary>
        public void OnSceneChanged(GameScenes data)
        {
            if (System.Enabled && !System.SyncedToLastSubspace && HighLogic.LoadedSceneIsGame)
            {
                System.CurrentSubspace = System.LatestSubspace;
                System.SyncedToLastSubspace = true;
                System.ProcessNewSubspace();
            }

            if (SettingsSystem.ServerSettings.WarpMode == WarpMode.None)
            {
                TimeWarp.fetch.physicsWarpRates = new float[] { 1f };
                TimeWarp.fetch.warpRates = new float[] { 1f };
            }
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs27 (18): the warp gate refused in OnTimeWarpChanged, before the subspace
//   goes to -1. KSP's warp keys reach TimeWarp.setRate (private) from TimeWarp.Update and never
//   the public SetRate that the Harmony prefix guards (in a test each key press made a
//   new subspace before EnforceWarpGate stopped the warp).
//   Change set lmp-cs27
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs42 (4): B1, a spectator following a pilot's warp (WarpFollow).
//   Change set lmp-cs42
//   OnTimeWarpChanged: a follower's rate change passes and keeps its subspace (no -1).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
