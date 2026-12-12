using System;
using System.Collections;
using LmpClient.Network;
using LmpClient.Systems.Lock;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Warp;
using LmpClient.VesselUtilities;
using UnityEngine;

namespace LmpClient.Systems.VesselSwitcherSys
{
    // FORK: lmp-cs42 (1) -- "Go to" a player's craft from the player list, and back (a new file)
    /// <summary>
    /// The craft another player flies (the one their control lock is on), and the switch to it from a flight, the Space
    /// Center or the Tracking Station, for every player and for spectators. A full player leaving a craft that is not
    /// landed, splashed or in a steady orbit is asked first; a switch the game refuses (under acceleration, about to crash)
    /// is not tried. "Back" returns to the craft this game flew before its first Go.
    /// </summary>
    public static class PlayerCraft
    {
        /// <summary>The craft this game flew when it first went to another player's craft (Back returns to it).</summary>
        public static Guid MyCraft { get; private set; } = Guid.Empty;

        private static bool _switching;

        /// <summary>The craft the player controls (the first of their control locks whose craft this game has), or null.</summary>
        public static Vessel Of(string playerName)
        {
            if (string.IsNullOrEmpty(playerName) || FlightGlobals.Vessels == null) return null;
            foreach (var controlLock in LockSystem.LockQuery.GetAllControlLocks(playerName))
            {
                var vessel = FlightGlobals.FindVessel(controlLock.VesselId);
                if (vessel != null && vessel.state != Vessel.State.DEAD) return vessel;
            }
            return null;
        }

        /// <summary>Why this game cannot go to the player's craft now (a tooltip), or null when it can.</summary>
        public static string WhyNot(string playerName)
        {
            if (_switching) return "a switch is under way";
            if (!HighLogic.LoadedSceneIsGame || FlightGlobals.Vessels == null) return "no game is loaded";
            if (HighLogic.LoadedScene == GameScenes.EDITOR) return "leave the VAB or SPH first";
            var vessel = Of(playerName);
            if (vessel == null) return playerName + " flies no craft now (at the Space Center, in the VAB or SPH, or in the Tracking Station)";
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ActiveVessel == vessel) return "you are watching " + vessel.vesselName + " already";
            // (a craft near enough to be loaded is switched to by the game's own switch, which needs no save)
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && vessel.loaded) return null;
            return LeaveRefusal();
        }

        private static string _leaveRefusal;
        private static float _leaveRefusalAt = -1f;

        /// <summary>Why the game will not leave the craft flown now (a far switch saves and reloads the flight), or null. Read at
        /// most twice a second: the window asks for every row in every pass, and the game's check can write to its log.</summary>
        private static string LeaveRefusal()
        {
            if (HighLogic.LoadedScene != GameScenes.FLIGHT || FlightGlobals.ActiveVessel == null) return null;
            if (_leaveRefusalAt >= 0f && Time.realtimeSinceStartup - _leaveRefusalAt < 0.5f) return _leaveRefusal;
            _leaveRefusalAt = Time.realtimeSinceStartup;
            return _leaveRefusal = ReadLeaveRefusal();
        }

        private static string ReadLeaveRefusal()
        {
            var status = FlightGlobals.ClearToSave();
            if (status == ClearToSaveStatus.CLEAR) return null;
            // a watcher leaves nothing of its own behind: the save is its own local copy (a spectator could not leave a moving rover)
            if (VesselCommon.IsSpectating) return null;
            switch (status)
            {
                case ClearToSaveStatus.NOT_WHILE_ABOUT_TO_CRASH: return "your craft is about to hit the ground";
                case ClearToSaveStatus.NOT_UNDER_ACCELERATION: return "your craft is under thrust";
                case ClearToSaveStatus.NOT_WHILE_THROTTLED_UP: return "your throttle is up";
                case ClearToSaveStatus.NOT_WHILE_MOVING_OVER_SURFACE: return "your craft is moving over the ground (stop it first)";
                case ClearToSaveStatus.NOT_IN_ATMOSPHERE: return "your craft is in the air";
                case ClearToSaveStatus.NOT_WHILE_ON_A_LADDER: return "a kerbal is on a ladder";
                case ClearToSaveStatus.ORBIT_EVENT_IMMINENT: return "a sphere change is moments away";
                default: return "the game will not leave your craft now (" + status + ")";
            }
        }

        /// <summary>The craft this game flies itself (a full player, not watching), or null.</summary>
        private static Vessel Flown()
        {
            if (SpectatorRole.Active || HighLogic.LoadedScene != GameScenes.FLIGHT || VesselCommon.IsSpectating) return null;
            return FlightGlobals.ActiveVessel;
        }

        /// <summary>Go to the player's craft: asked first when a full player would leave a craft flying on its own.</summary>
        public static void GoTo(string playerName)
        {
            if (WhyNot(playerName) != null) return;
            var target = Of(playerName);
            var flown = Flown();
            var theirs = WarpSystem.Singleton.GetPlayerSubspace(playerName);
            var later = theirs > 0 && WarpSystem.Singleton.Subspaces.ContainsKey(theirs) && !WarpSystem.Singleton.SubspaceIsEqualOrInThePast(theirs);
            if (flown != null && !Steady(flown))
            {
                Ask("Leave " + flown.vesselName + "?",
                    flown.vesselName + " is " + Situation(flown) + ". It goes on as it is, with nobody flying it, while you watch " + target.vesselName + " (" + playerName + ")." +
                    (later ? " " + playerName + " is ahead in time: your game moves forward to their time." : ""),
                    () => Start(target, flown));
                return;
            }
            if (flown != null && later)
            {
                Ask("Move forward in time?", playerName + " is ahead in time: going to " + target.vesselName + " moves your game forward to their time, as Sync does. " + flown.vesselName + " stays where it is.",
                    () => Start(target, flown));
                return;
            }
            Start(target, flown);
        }

        /// <summary>Back to the craft this game flew before its first Go, when it still exists.</summary>
        public static string WhyNoBack()
        {
            if (MyCraft == Guid.Empty) return "you have not gone to another player's craft";
            var mine = FlightGlobals.Vessels != null ? FlightGlobals.FindVessel(MyCraft) : null;
            if (mine == null) return "your craft no longer exists";
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && FlightGlobals.ActiveVessel == mine) return "you are on it";
            if (_switching) return "a switch is under way";
            var controller = LockSystem.LockQuery.GetControlLockOwner(MyCraft);
            if (!string.IsNullOrEmpty(controller) && controller != SettingsSystem.CurrentSettings.PlayerName) return controller + " flies it now";
            if (HighLogic.LoadedScene == GameScenes.FLIGHT && mine.loaded) return null;
            return LeaveRefusal();
        }

        public static string MyCraftName()
        {
            var mine = MyCraft != Guid.Empty && FlightGlobals.Vessels != null ? FlightGlobals.FindVessel(MyCraft) : null;
            return mine != null ? mine.vesselName : null;
        }

        public static void Back()
        {
            if (WhyNoBack() != null) return;
            var mine = FlightGlobals.FindVessel(MyCraft);
            MyCraft = Guid.Empty;
            MainSystem.Singleton.StartCoroutine(Switch(mine));
        }

        private static void Start(Vessel target, Vessel flown)
        {
            if (flown != null && MyCraft == Guid.Empty) MyCraft = flown.id;
            MainSystem.Singleton.StartCoroutine(Switch(target));
        }

        /// <summary>Near: the game's own switch at once. Far, or from the Space Center or Tracking Station: saved, then the flight
        /// opened on the craft (as the Tracking Station's Fly and the map's Switch To do).</summary>
        private static IEnumerator Switch(Vessel target)
        {
            if (target == null) yield break;
            _switching = true;
            try
            {
                LunaLog.Log($"[LMP]: Go to {target.vesselName} ({target.id})");
                if (HighLogic.LoadedScene == GameScenes.FLIGHT && target.loaded)
                {
                    FlightGlobals.ForceSetActiveVessel(target);
                    yield break;
                }
                var index = FlightGlobals.Vessels.IndexOf(target);
                if (index < 0) yield break;
                GamePersistence.SaveGame("persistent", HighLogic.SaveFolder, SaveMode.OVERWRITE);
                FlightDriver.StartAndFocusVessel("persistent", index);
            }
            finally
            {
                _switching = false;
            }
        }

        /// <summary>Landed, splashed, in a steady orbit, or not yet launched: left as it is, nothing happens to it.</summary>
        private static bool Steady(Vessel v)
        {
            switch (v.situation)
            {
                case Vessel.Situations.LANDED:
                case Vessel.Situations.SPLASHED:
                case Vessel.Situations.PRELAUNCH:
                    return true;
                case Vessel.Situations.ORBITING:
                    return v.orbit != null && v.orbit.PeA > (v.mainBody.atmosphere ? v.mainBody.atmosphereDepth : 0);
                default:
                    return false;
            }
        }

        private static string Situation(Vessel v)
        {
            switch (v.situation)
            {
                case Vessel.Situations.FLYING: return "flying";
                case Vessel.Situations.SUB_ORBITAL: return "on a path that comes down";
                case Vessel.Situations.ESCAPING: return "leaving " + v.mainBody.bodyName + "'s sphere";
                case Vessel.Situations.ORBITING: return "in an orbit that dips into the air";
                default: return v.situation.ToString().ToLowerInvariant();
            }
        }

        private static void Ask(string title, string text, Action yes)
        {
            PopupDialog.SpawnPopupDialog(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new MultiOptionDialog("LmpGoToPlayer", text, title, HighLogic.UISkin,
                    new DialogGUIButton("Go", () => yes()),
                    new DialogGUIButton("Stay", () => { })),
                false, HighLogic.UISkin);
        }
    }
}
