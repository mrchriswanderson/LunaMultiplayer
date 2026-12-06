using Server.Settings.Structures;

namespace Server.Web.Structures.Settings
{
    public class ServerMasterServerSettings
    {
        public bool RegisterWithMasterServer => MasterServerSettings.SettingsStore.RegisterWithMasterServer;
        public int MasterServerRegistrationMsInterval => MasterServerSettings.SettingsStore.MasterServerRegistrationMsInterval;

        // FORK: lmp-cs14 (5) -- the new setting on the web page, beside the others
        //   (see the Fork Change Notes at the end of this file)
        public bool CheckForUpdates => MasterServerSettings.SettingsStore.CheckForUpdates;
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
//   (5) CheckForUpdates in the web page's settings, as the other two are.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
