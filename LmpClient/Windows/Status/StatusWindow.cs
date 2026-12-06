using LmpClient.Base;
using LmpClient.Systems.SettingsSys;
using LmpClient.Systems.Warp;
using LmpClient.Utilities;
using LmpCommon;
using LmpCommon.Enums;
using System.Collections.Generic;
using UnityEngine;

namespace LmpClient.Windows.Status
{
    public partial class StatusWindow : Window<StatusWindow>
    {
        #region Fields

        #region Public

        public override bool Display => SettingsSystem.CurrentSettings.DisclaimerAccepted && MainSystem.ToolbarShowGui &&
                                        MainSystem.NetworkState >= ClientState.Running && HighLogic.LoadedScene >= GameScenes.SPACECENTER;

        public bool ColorEventHandled { get; set; } = true;

        #endregion

        private static Vector2 _scrollPosition;
        private static GUIStyle _subspaceStyle;
        private static GUIStyle _subspaceListStyle;

        private static Dictionary<string, GUIStyle> _playerNameStyle;
        private static GUIStyle _stateTextStyle;

        private static GUIStyle _highlightStyle;

        private const float WindowHeight = 400;
        private const float WindowWidth = 300;
        private const float UpdateStatusInterval = 1f;

        private static double _lastStatusUpdate;

        private static readonly List<SubspaceDisplayEntry> SubspaceDisplay = new List<SubspaceDisplayEntry>();

#if DEBUG
        private static readonly string Title = $"LMP - PID: {CommonUtil.ProcessId}";
#else
        private static readonly string Title = $"Luna Multiplayer {ForkInfo.Version}"; // FORK: lmp-cs17 (4), lmp-cs19 (2): the release in the title
#endif

        #endregion

        protected override void OnCloseButton()
        {
            base.OnCloseButton();
            RemoveWindowLock();
            MainSystem.ToolbarShowGui = false;
        }

        protected override void DrawGui()
        {
            if (!ColorEventHandled)
            {
                _playerNameStyle = new Dictionary<string, GUIStyle>();
                ColorEventHandled = true;
            }

            //Calculate the minimum size of the minimize window by drawing it off the screen
            WindowRect = FixWindowPos(GUILayout.Window(6703 + MainSystem.WindowOffset,
                WindowRect, DrawContent, Title, LayoutOptions));
        }

        public override void SetStyles()
        {
            WindowRect = new Rect(Screen.width * 0.9f - WindowWidth, Screen.height / 2f - WindowHeight / 2f, WindowWidth, WindowHeight);
            MoveRect = new Rect(0, 0, int.MaxValue, TitleHeight);

            _highlightStyle = new GUIStyle(GUI.skin.button)
            {
                normal = { textColor = XKCDColors.Red },
                active = { textColor = XKCDColors.Red },
                hover = { textColor = XKCDColors.KSPNotSoGoodOrange }
            };

            _subspaceStyle = new GUIStyle(Skin.box)
            {
                padding = new RectOffset(2, 2, 0, 0),
                margin = new RectOffset(0, 0, 0, 0)
            };

            _subspaceListStyle = new GUIStyle(Skin.scrollView)
            {
                padding = new RectOffset(0, 0, 0, 0),
                margin = new RectOffset(0, 0, 0, 0)
            };

            LayoutOptions = new GUILayoutOption[4];
            LayoutOptions[0] = GUILayout.MinWidth(WindowWidth);
            LayoutOptions[1] = GUILayout.MaxWidth(WindowWidth);
            LayoutOptions[2] = GUILayout.MinHeight(WindowHeight);
            LayoutOptions[3] = GUILayout.MaxHeight(WindowHeight);

            _playerNameStyle = new Dictionary<string, GUIStyle>();

            _stateTextStyle = new GUIStyle(GUI.skin.label) { normal = { textColor = XKCDColors.KSPNeutralUIGrey } };
            _stateTextStyle.hover.textColor = _stateTextStyle.normal.textColor;
            _stateTextStyle.active.textColor = _stateTextStyle.normal.textColor;
            _stateTextStyle.fontStyle = FontStyle.Normal;
            _stateTextStyle.fontSize = 12;
            _stateTextStyle.stretchWidth = true;
        }

        public override void Update()
        {
            base.Update();
            if (!Display) return;

            if (Time.realtimeSinceStartup - _lastStatusUpdate > UpdateStatusInterval)
            {
                _lastStatusUpdate = Time.realtimeSinceStartup;
                SubspaceDisplay.Clear();
                SubspaceDisplay.AddRange(WarpSystem.Singleton.WarpEntryDisplay.GetSubspaceDisplayEntries());
            }
        }

        public override void RemoveWindowLock()
        {
            if (IsWindowLocked)
            {
                IsWindowLocked = false;
                InputLockManager.RemoveControlLock("LMP_PlayerStatusLock");
            }
        }

        public override void CheckWindowLock()
        {
            if (Display)
            {
                if (MainSystem.NetworkState < ClientState.Running || HighLogic.LoadedSceneIsFlight)
                {
                    RemoveWindowLock();
                    return;
                }

                Vector2 mousePos = Input.mousePosition;
                mousePos.y = Screen.height - mousePos.y;

                var shouldLock = WindowRect.Contains(mousePos);
                if (shouldLock && !IsWindowLocked)
                {
                    InputLockManager.SetControlLock(ControlTypes.ALLBUTCAMERAS, "LMP_PlayerStatusLock");
                    IsWindowLocked = true;
                }
                if (!shouldLock && IsWindowLocked)
                    RemoveWindowLock();
            }

            if (!Display && IsWindowLocked)
                RemoveWindowLock();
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
// 2026-12-06 - lmp-cs17: which server, which build.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs17-server-and-build-info.md
//   The title names the fork's change set beside upstream's version.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs19: the fork's releases (r1, r2 ...).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs19-fork-releases.md
//   The release shown as "0.30.0r1" (ForkInfo.Version) where people read the version:
//   the status window, the start lines, the console titles, the master server's page
//   (Chris: "making sure all of the releases for this fork (as R1) are seen clearly").
//   Upstream's 0.30.0 stays the version games and servers compare.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
