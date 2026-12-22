using System;
using HarmonyLib;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpCommon.Enums;
using UnityEngine;

// ReSharper disable All

namespace LmpClient.Harmony
{
    /// <summary>
    /// FORK: R4-365 (r4) -- a launch refused while another player flies a craft on that launch site. LMP's patches let every launch through
    /// (LaunchSiteClear_Test) and take every craft someone controls out of the game's list of craft on the site
    /// (ShipConstruction_FindVesselsLandedAt), so a player's Launch from the editor or the space centre set the new craft down on top of a
    /// craft another player was flying there. The editor's and the space centre's launches both start here; the launch is refused with a
    /// screen message before any scene change (the funds are taken later, in the flight scene).
    /// </summary>
    [HarmonyPatch(typeof(FlightDriver))]
    [HarmonyPatch("StartWithNewLaunch")]
    [HarmonyPatch(new[] { typeof(string), typeof(string), typeof(string), typeof(VesselCrewManifest) })]
    public class FlightDriver_StartWithNewLaunch
    {
        [HarmonyPrefix]
        private static bool PrefixStartWithNewLaunch(object[] __args)
        {
            if (MainSystem.NetworkState < ClientState.Connected) return true;

            try
            {
                // the launch site is the third argument (by position: the parameter's name is the game's own)
                var launchSiteName = __args != null && __args.Length > 2 ? __args[2] as string : null;
                var flown = FlownOnSite(launchSiteName, out var pilot);
                if (flown == null) return true;

                var text = $"{launchSiteName} holds {flown.GetDisplayName()}, which {pilot} flies now: use another site or ask them to move it";
                LunaLog.LogWarning($"[LMP]: Launch refused: {text}");
                LunaScreenMsg.PostScreenMessage(text, 10f, ScreenMessageStyle.UPPER_CENTER, Color.yellow);
                return false;
            }
            catch (Exception e)
            {
                LunaLog.LogError($"[LMP]: Launch site check failed, launch let through: {e}");
                return true;
            }
        }

        /// <summary>
        /// A craft on the pad before launch, landed or splashed on the launch site, whose Control lock another player holds; null if none.
        /// Its landedAt is matched as the game names the site ("LaunchPad", or a longer name holding it such as "KSC_LaunchPad_Platform").
        /// </summary>
        private static ProtoVessel FlownOnSite(string site, out string pilot)
        {
            pilot = null;
            var state = HighLogic.CurrentGame?.flightState;
            if (state?.protoVessels == null || string.IsNullOrEmpty(site)) return null;

            foreach (var pv in state.protoVessels)
            {
                if (pv == null) continue;
                if (pv.situation != Vessel.Situations.PRELAUNCH && pv.situation != Vessel.Situations.LANDED && pv.situation != Vessel.Situations.SPLASHED) continue;
                if (!LockSystem.LockQuery.ControlLockExists(pv.vesselID)) continue;
                var owner = LockSystem.LockQuery.GetControlLockOwner(pv.vesselID);
                if (string.IsNullOrEmpty(owner) || owner == SettingsSystem.CurrentSettings.PlayerName) continue;

                var at = pv.landedAt ?? string.Empty;
                var here = at.Length > 0 && at.IndexOf(site, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!here && at.Length > 0)
                {
                    try { here = string.Equals(Vessel.GetLandedAtString(at), site, StringComparison.OrdinalIgnoreCase); }
                    catch (Exception) { }
                }
                if (!here) continue;

                pilot = owner;
                return pv;
            }
            return null;
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: R4-NNN" comment;
//   what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-16 - R4-365 (r4): a launch refused while another player flies a craft on that
//   launch site, with a screen message ("LaunchPad holds <craft>, which <player> flies
//   now: use another site or ask them to move it"). The editor's Launch and the space
//   centre's launch both reach FlightDriver.StartWithNewLaunch; the prefix stops it
//   before the flight scene loads. Craft are matched by landedAt (the site's name in it)
//   and a Control lock held by another player; one's own craft and unflown craft are
//   left to the game and LMP as before.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
