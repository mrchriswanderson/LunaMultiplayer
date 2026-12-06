using LmpCommon.Xml;
using System;

namespace Server.Settings.Definition
{
    [Serializable]
    public class MasterServerSettingsDefinition
    {
        [XmlComment(Value = "Set to false if you don't want to appear on the server list")]
        public bool RegisterWithMasterServer { get; set; } = true;

        [XmlComment(Value = "Specify in miliseconds how often we will update the info with masterserver. Min value = 5000")]
        public int MasterServerRegistrationMsInterval { get; set; } = 5000;

        // FORK: lmp-cs14 (2) -- a switch for the server's version check against GitHub
        //   (see the Fork Change Notes at the end of this file)
        [XmlComment(Value = "Set to false if you don't want the server to ask GitHub for the latest LMP release (at start and every 30 minutes)")]
        public bool CheckForUpdates { get; set; } = true;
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
//   (2) The setting CheckForUpdates (true, the default, as before), read by
//   VersionChecker. Here, beside RegisterWithMasterServer, because both are about
//   the server reaching LMP's services, and MasterServerSettings.xml holds no
//   password (GeneralSettings.xml does). The server writes it into the file at its
//   next start, as it does every new setting (SettingsBase.Load saves the file); to
//   keep even that first start from asking GitHub, add the line before it.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
