using LmpClient.Network;
using LmpClient.Systems.Chat;
using LmpClient.Systems.CraftLibrary;
using LmpClient.Systems.KerbalSys;
using LmpClient.Systems.PlayerColorSys;
using LmpClient.Systems.Screenshot;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Status;
using LmpClient.Systems.VesselSwitcherSys;
using LmpClient.Systems.Warp;
using LmpClient.Windows.Admin;
using LmpClient.Windows.Chat;
using LmpClient.Windows.CraftLibrary;
using LmpClient.Windows.Debug;
using LmpClient.Windows.Options;
using LmpClient.Windows.Screenshots;
using LmpClient.Windows.Systems;
using LmpClient.Windows.Vessels;
using LmpCommon;
using UnityEngine;

namespace LmpClient.Windows.Status
{
    public partial class StatusWindow
    {
        private static readonly WarpSystem WarpSystem = WarpSystem.Singleton;

        protected override void DrawWindowContent(int windowId)
        {
            GUILayout.BeginVertical();
            GUI.DragWindow(MoveRect);

            DrawTopButtons();
            DrawServerInfo(); // FORK: lmp-cs17 (4)
            DrawBackButton(); // FORK: lmp-cs42 (2)
            DrawSubspaces();
#if DEBUG
            DrawDebugSection();
#endif
            DrawBottomButtons();
            GUILayout.EndVertical();
        }

        // FORK: lmp-cs17 (4) -- which server, where, and which builds, above the player list
        private static GUIStyle _serverNameStyle;
        private static GUIStyle _serverInfoStyle;
        private static GUIStyle _versionNoteStyle; // FORK: R4-30 (r4)

        private static void DrawServerInfo()
        {
            if (_serverNameStyle == null)
            {
                _serverNameStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, wordWrap = true };
                _serverInfoStyle = new GUIStyle(GUI.skin.label) { fontSize = 11, wordWrap = true, normal = { textColor = XKCDColors.KSPNeutralUIGrey } };
            }
            GUILayout.Label($"Server: {ConnectedServer.NameShown}", _serverNameStyle);
            GUILayout.Label($"{ConnectedServer.Address}\nServer build: {ConnectedServer.BuildShown}\nThis game: {ConnectedServer.ClientBuild}" +
                            $"\n{CrewText()}", _serverInfoStyle); // FORK: R4-43 (r4) -- the crew respawn rule and each lost kerbal
            // FORK: R4-30 (r4) -- the version warning, in the warning colour, when this game's release or build is not the server's
            if (!string.IsNullOrEmpty(ConnectedServer.VersionNote))
            {
                if (_versionNoteStyle == null)
                    _versionNoteStyle = new GUIStyle(_serverInfoStyle) { normal = { textColor = XKCDColors.KSPNotSoGoodOrange } };
                GUILayout.Label($"Version: {ConnectedServer.VersionNote}", _versionNoteStyle);
            }
        }

        // FORK: R4-43 (r4) -- the crew lines, made in the Layout pass at most once a second and kept for Repaint
        private static string _crewText = string.Empty;
        private static float _crewTextAt = -1f;

        private static string CrewText()
        {
            if (Event.current.type == EventType.Layout && (Time.realtimeSinceStartup - _crewTextAt >= 1f || _crewTextAt < 0f))
            {
                _crewTextAt = Time.realtimeSinceStartup;
                _crewText = KerbalSystem.Singleton.CrewRespawnText();
            }
            return _crewText;
        }

        private static void DrawBottomButtons()
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(DisconnectIcon))
                MainSystem.Singleton.DisconnectFromGame();
            OptionsWindow.Singleton.Display = GUILayout.Toggle(OptionsWindow.Singleton.Display, SettingsIcon, ToggleButtonStyle);
            GUILayout.EndHorizontal();
        }

        private void DrawTopButtons()
        {
            GUILayout.BeginHorizontal();

            ChatWindow.Singleton.Display = GUILayout.Toggle(ChatWindow.Singleton.Display,
                ChatSystem.Singleton.NewMessageReceived && Flash ? ChatRedIcon : ChatIcon, ToggleButtonStyle);
            CraftLibraryWindow.Singleton.Display = GUILayout.Toggle(CraftLibraryWindow.Singleton.Display,
                CraftLibrarySystem.Singleton.NewContent && Flash ? RocketRedIcon : RocketIcon, ToggleButtonStyle);
            ScreenshotsWindow.Singleton.Display = GUILayout.Toggle(ScreenshotsWindow.Singleton.Display,
                ScreenshotSystem.Singleton.NewContent && Flash ? CameraRedIcon : CameraIcon, ToggleButtonStyle);

            if (SettingsSystem.ServerSettings.AllowAdmin)
            {
                AdminWindow.Singleton.Display = GUILayout.Toggle(AdminWindow.Singleton.Display, AdminIcon, ToggleButtonStyle);
            }

            GUILayout.EndHorizontal();
        }

        #region Subspace drawing 

        // FORK: lmp-cs27 (21) -- what the list draws is decided in the Layout pass and kept for the Repaint pass
        //   (a Sync button or a player row that came or went between them threw ArgumentException in IMGUI)
        private static bool[] _showSync = new bool[0];
        private static readonly System.Collections.Generic.List<PlayerStatus>[] NoRows = new System.Collections.Generic.List<PlayerStatus>[0];
        private static System.Collections.Generic.List<PlayerStatus>[] _rows = NoRows;

        private static void DrawSubspaces()
        {
            if (Event.current.type == EventType.Layout || _showSync.Length != SubspaceDisplay.Count)
            {
                _showSync = new bool[SubspaceDisplay.Count];
                _rows = new System.Collections.Generic.List<PlayerStatus>[SubspaceDisplay.Count];
                for (var i = 0; i < SubspaceDisplay.Count; i++)
                {
                    _showSync[i] = SubspaceDisplay[i].SubspaceId != -1 && NotWarpingAndIsFutureSubspace(SubspaceDisplay[i].SubspaceId);
                    _rows[i] = new System.Collections.Generic.List<PlayerStatus>();
                    for (var j = 0; j < SubspaceDisplay[i].Players.Count; j++)
                    {
                        var status = StatusSystem.Singleton.GetPlayerStatus(SubspaceDisplay[i].Players[j]);
                        if (status != null) _rows[i].Add(status);
                    }
                }
            }

            _scrollPosition =
                GUILayout.BeginScrollView(_scrollPosition, _subspaceListStyle, GUILayout.ExpandHeight(true));

            for (var i = 0; i < SubspaceDisplay.Count; i++)
            {
                GUILayout.BeginVertical(_subspaceStyle, GUILayout.ExpandWidth(true));
                GUILayout.BeginHorizontal(GUILayout.ExpandWidth(true));
                if (SubspaceDisplay[i].SubspaceId == -1)
                {
                    GUILayout.Label(StatusTexts.GetTimeLabel(SubspaceDisplay[i]));
                    GUILayout.FlexibleSpace();
                    GUILayout.Label(StatusTexts.WarpingLabelTxt, BoldRedLabelStyle);
                }
                else
                {
                    GUILayout.Label(StatusTexts.GetTimeLabel(SubspaceDisplay[i]));
                    GUILayout.FlexibleSpace();
                    if (_showSync[i] && GUILayout.Button(SyncIcon))
                        WarpSystem.Singleton.SyncToSubspace(SubspaceDisplay[i].SubspaceId);
                }

                GUILayout.EndHorizontal();

                for (var j = 0; j < _rows[i].Count; j++)
                {
                    DrawPlayerEntry(_rows[i][j]);
                }

                GUILayout.EndVertical();
            }

            GUILayout.EndScrollView();

            //Our scroll list will capture the scrollwheel.
            if (Event.current.type == EventType.ScrollWheel) Event.current.Use();
        }

        private static bool NotWarpingAndIsFutureSubspace(int subspaceId)
        {
            return !WarpSystem.CurrentlyWarping && WarpSystem.CurrentSubspace != subspaceId &&
                   WarpSystem.Subspaces.ContainsKey(WarpSystem.CurrentSubspace) && WarpSystem.Subspaces.ContainsKey(subspaceId) &&
                   WarpSystem.Subspaces[WarpSystem.CurrentSubspace] < WarpSystem.Subspaces[subspaceId];
        }

        private static void DrawPlayerEntry(PlayerStatus playerStatus)
        {
            if (playerStatus == null)
                return;
            GUILayout.BeginHorizontal();
            if (!_playerNameStyle.ContainsKey(playerStatus.PlayerName))
            {
                _playerNameStyle[playerStatus.PlayerName] = new GUIStyle(GUI.skin.label)
                {
                    normal = { textColor = PlayerColorSystem.Singleton.GetPlayerColor(playerStatus.PlayerName) },
                    hover = { textColor = PlayerColorSystem.Singleton.GetPlayerColor(playerStatus.PlayerName) },
                    active = { textColor = PlayerColorSystem.Singleton.GetPlayerColor(playerStatus.PlayerName) },
                    fontStyle = FontStyle.Bold,
                    stretchWidth = true,
                    wordWrap = false
                };
            }
            GUILayout.Label(playerStatus.PlayerName, _playerNameStyle[playerStatus.PlayerName]);
            GUILayout.FlexibleSpace();
            GUILayout.Label(playerStatus.DisplayText, _stateTextStyle);
            DrawGoButton(playerStatus.PlayerName); // FORK: lmp-cs42 (2)
            GUILayout.EndHorizontal();
        }

        // FORK: lmp-cs42 (2) -- a Go button on each other player's row (to the craft they fly), and Back to this game's own craft.
        // The same controls in the Layout and Repaint passes (lmp-cs27): the buttons are always drawn on others' rows and only
        // greyed out, the reason as the tooltip; Back's row is decided in the Layout pass and kept for Repaint.
        private static bool _showBack;
        private static string _backText = string.Empty;

        private static void DrawGoButton(string playerName)
        {
            if (playerName == SettingsSystem.CurrentSettings.PlayerName) return;
            var why = PlayerCraft.WhyNot(playerName);
            var wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && why == null;
            var craft = why == null ? PlayerCraft.Of(playerName) : null;
            if (GUILayout.Button(new GUIContent("Go", why ?? "Go to " + (craft != null ? craft.vesselName : "their craft")), GUILayout.ExpandWidth(false)) && why == null)
                PlayerCraft.GoTo(playerName);
            GUI.enabled = wasEnabled;
        }

        private static void DrawBackButton()
        {
            if (Event.current.type == EventType.Layout)
            {
                _showBack = PlayerCraft.MyCraft != System.Guid.Empty;
                _backText = _showBack ? "Back to " + (PlayerCraft.MyCraftName() ?? "my craft") : string.Empty;
            }
            if (!_showBack) return;
            var why = PlayerCraft.WhyNoBack();
            var wasEnabled = GUI.enabled;
            GUI.enabled = wasEnabled && why == null;
            if (GUILayout.Button(new GUIContent(_backText, why ?? string.Empty)) && why == null)
                PlayerCraft.Back();
            GUI.enabled = wasEnabled;
        }

        #endregion

        #region Debug Section

        private static void DrawDebugSection()
        {
            GUILayout.BeginVertical();
            GUILayout.BeginHorizontal();
            DebugWindow.Singleton.Display = GUILayout.Toggle(DebugWindow.Singleton.Display, StatusTexts.DebugBtnTxt, ToggleButtonStyle);
            SystemsWindow.Singleton.Display = GUILayout.Toggle(SystemsWindow.Singleton.Display, StatusTexts.SystemsBtnTxt, ToggleButtonStyle);
            VesselsWindow.Singleton.Display = GUILayout.Toggle(VesselsWindow.Singleton.Display, StatusTexts.VesselsBtnTxt, ToggleButtonStyle);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            DrawDebugSwitches();
            GUILayout.EndHorizontal();
            GUILayout.EndVertical();
        }

        private static void DrawDebugSwitches()
        {
            var d1 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug1, StatusTexts.Debug1BtnTxt, ToggleButtonStyle);
            if (d1 != SettingsSystem.CurrentSettings.Debug1)
            {
                SettingsSystem.CurrentSettings.Debug1 = d1;
                SettingsSystem.SaveSettings();
            }
            var d2 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug2, StatusTexts.Debug2BtnTxt, ToggleButtonStyle);
            if (d2 != SettingsSystem.CurrentSettings.Debug2)
            {
                SettingsSystem.CurrentSettings.Debug2 = d2;
                SettingsSystem.SaveSettings();
            }
            var d3 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug3, StatusTexts.Debug3BtnTxt, ToggleButtonStyle);
            if (d3 != SettingsSystem.CurrentSettings.Debug3)
            {
                SettingsSystem.CurrentSettings.Debug3 = d3;
                SettingsSystem.SaveSettings();
            }
            var d4 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug4, StatusTexts.Debug4BtnTxt, ToggleButtonStyle);
            if (d4 != SettingsSystem.CurrentSettings.Debug4)
            {
                SettingsSystem.CurrentSettings.Debug4 = d4;
                SettingsSystem.SaveSettings();
            }
            var d5 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug5, StatusTexts.Debug5BtnTxt, ToggleButtonStyle);
            if (d5 != SettingsSystem.CurrentSettings.Debug5)
            {
                SettingsSystem.CurrentSettings.Debug5 = d5;
                SettingsSystem.SaveSettings();
            }
            var d6 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug6, StatusTexts.Debug6BtnTxt, ToggleButtonStyle);
            if (d6 != SettingsSystem.CurrentSettings.Debug6)
            {
                SettingsSystem.CurrentSettings.Debug6 = d6;
                SettingsSystem.SaveSettings();
            }
            var d7 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug7, StatusTexts.Debug7BtnTxt, ToggleButtonStyle);
            if (d7 != SettingsSystem.CurrentSettings.Debug7)
            {
                SettingsSystem.CurrentSettings.Debug7 = d7;
                SettingsSystem.SaveSettings();
            }
            var d8 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug8, StatusTexts.Debug8BtnTxt, ToggleButtonStyle);
            if (d8 != SettingsSystem.CurrentSettings.Debug8)
            {
                SettingsSystem.CurrentSettings.Debug8 = d8;
                SettingsSystem.SaveSettings();
            }
            var d9 = GUILayout.Toggle(SettingsSystem.CurrentSettings.Debug9, StatusTexts.Debug9BtnTxt, ToggleButtonStyle);
            if (d9 != SettingsSystem.CurrentSettings.Debug9)
            {
                SettingsSystem.CurrentSettings.Debug9 = d9;
                SettingsSystem.SaveSettings();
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
// 2026-12-06 - lmp-cs17: which server, which build.
//   Change set lmp-cs17
//   A server line above the player list: the server's name in bold, then its
//   address, its build and this game's build, small and grey.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
// 2026-12-06 - lmp-cs27 (21): the status window's subspace list no longer throws
//   ArgumentException while subspaces churn (in a test, in warps and forced syncs).
//   Change set lmp-cs27
//   Unity draws a window twice per event pair (Layout, then Repaint) and the two must
//   make the same controls. The Sync button's condition reads live warp state, and a
//   player's status can vanish, between the two; both are now decided in the Layout
//   pass and kept for Repaint.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
// 2026-12-08 - R4-43 (r4): crew respawn decided by the server.
//   Under the builds in the server lines: the server's crew respawn rule and one line per
//   lost crew member, missing with its return time or dead (KerbalSystem.CrewRespawnText),
//   made in the Layout pass at most once a second and kept for Repaint.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
// 2026-12-12 - lmp-cs42 (2): Go to a player's craft, and Back.
//   Change set lmp-cs42 (part A; the owner's request, design follow-a-player.md)
//   A Go button on each other player's row: to the craft that player flies (their control
//   lock), from a flight, the Space Center or the Tracking Station (PlayerCraft). Greyed
//   out, with the reason as its tooltip, when they fly no craft or the game would not
//   leave this craft now. A "Back to <craft>" button above the list once this game has
//   gone to another player's craft.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
