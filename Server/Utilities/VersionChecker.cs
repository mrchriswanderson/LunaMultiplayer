using LmpCommon;
using LmpUpdater.Github;
using Server.Context;
using Server.Log;
using Server.Settings.Structures;
using System;
using System.Threading.Tasks;

namespace Server.Utilities
{
    public class VersionChecker
    {
        private static Version LatestVersion { get; set; }

        public static async Task RefreshLatestVersionAsync()
        {
            // FORK: lmp-cs14 (3) -- no version check when CheckForUpdates is off
            //   (see the Fork Change Notes at the end of this file)
            if (!MasterServerSettings.SettingsStore.CheckForUpdates)
            {
                LunaLog.Normal("Version check is off (CheckForUpdates)");
                return;
            }

            while (ServerContext.ServerRunning)
            {
                LatestVersion = GithubUpdateChecker.GetLatestVersion();

                //Sleep for 30 minutes...
                await Task.Delay(30 * 60 * 1000);
            }
        }

        public static async Task DisplayNewVersionMsgAsync()
        {
            // FORK: lmp-cs14 (4) -- nothing to display when CheckForUpdates is off
            //   (see the Fork Change Notes at the end of this file)
            if (!MasterServerSettings.SettingsStore.CheckForUpdates) return;

            while (ServerContext.ServerRunning)
            {
                // LatestVersion is invalid, skip the warning message and wait a few minutes first
                if (LatestVersion == null)
                {
                    await Task.Delay(TimeSpan.FromMinutes(5));
                    continue;
                }

                // Repeat again in an hour if it's non-essential, or in a minute if it is essential.
                var delay = LmpVersioning.IsCompatible(LatestVersion)
                    ? TimeSpan.FromHours(1)
                    : TimeSpan.FromMinutes(1);

                if (LatestVersion > LmpVersioning.CurrentVersion)
                {
                    LunaLog.Info($"There is an update available for LMP, please download it when you're able to: {LmpVersioning.CurrentVersion} -> {LatestVersion}");
                    if (LmpVersioning.IsCompatible(LatestVersion))
                    {
                        LunaLog.Info("This update is not required to stay compatible with updated master servers and clients.");
                    }
                    else
                    {
                        LunaLog.Warning("This update is required in order to be shown on the server list and to connect with clients running the new version.\n"
                        + "You should update the server ASAP.");
                    }
                }

                await Task.Delay(delay);
            }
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
// 2026-12-05 - lmp-cs14: no call to LMP's master servers or GitHub that the settings
//              did not ask for. The full entry is at the end of
//              Server/Server/LidgrenMasterServer.cs. This file's part:
//   Write-up: CustomCodeDoc/change-sets/lmp-cs14-no-call-home.md
//   (3) RefreshLatestVersionAsync returns at once, with one log line, when the
//   setting CheckForUpdates is false: no request to GitHub's API. (4)
//   DisplayNewVersionMsgAsync returns too, rather than waiting five minutes at a
//   time for a version that never comes.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
