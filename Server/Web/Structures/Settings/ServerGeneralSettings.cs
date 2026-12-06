using Server.Settings.Structures;

namespace Server.Web.Structures.Settings
{
    public class ServerGeneralSettings
    {
        public string ServerName => GeneralSettings.SettingsStore.ServerName;
        public string Description => GeneralSettings.SettingsStore.Description;
        public string CountryCode => GeneralSettings.SettingsStore.CountryCode;
        public string WebsiteText => GeneralSettings.SettingsStore.WebsiteText;
        public string Website => GeneralSettings.SettingsStore.Website;
        public bool HasPassword => !string.IsNullOrEmpty(GeneralSettings.SettingsStore.Password);
        public bool HasAdminPassword => !string.IsNullOrEmpty(GeneralSettings.SettingsStore.AdminPassword);
        public string Motd => GeneralSettings.SettingsStore.ServerMotd;
        public int MaxPlayers => GeneralSettings.SettingsStore.MaxPlayers;
        public int MaxUsernameLength => GeneralSettings.SettingsStore.MaxUsernameLength;
        public float AutoDekessler => GeneralSettings.SettingsStore.AutoDekessler;
        // FORK: lmp-cs10 -- AutoNuke reports the AutoNuke setting, not AutoDekessler
        //   (see the Fork Change Notes at the end of this file)
        public float AutoNuke => GeneralSettings.SettingsStore.AutoNuke;
        public bool Cheats => GeneralSettings.SettingsStore.Cheats;
        public bool AllowSackKerbals => GeneralSettings.SettingsStore.AllowSackKerbals;
        public string ConsoleIdentifier => GeneralSettings.SettingsStore.ConsoleIdentifier;
        public string GameDifficulty => GeneralSettings.SettingsStore.GameDifficulty.ToString();
        public string GameMode => GeneralSettings.SettingsStore.GameMode.ToString();
        public bool ModControl => GeneralSettings.SettingsStore.ModControl;
        public int NumberOfAsteroids => GeneralSettings.SettingsStore.NumberOfAsteroids;
        public int NumberOfComets => GeneralSettings.SettingsStore.NumberOfComets;
        public string TerrainQuality => GeneralSettings.SettingsStore.TerrainQuality.ToString();
        public float SafetyBubbleDistance => GeneralSettings.SettingsStore.SafetyBubbleDistance;
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - lmp-cs10: the web page's settings report AutoNuke from AutoDekessler
//              (finding lmp-F08).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs10-web-autonuke.md
//   Seen:    reading DekesslerCommand's settings for lmp-cs09: AutoNuke here returned
//            GeneralSettings.SettingsStore.AutoDekessler, so the web page's settings
//            showed the debris sweep's minutes as the KSC clean-up's (0, off, by
//            default, while AutoDekessler is 0.5).
//   Change:  AutoNuke returns GeneralSettings.SettingsStore.AutoNuke, the setting
//            NukeCommand.CheckTimer reads.
//   Tested:  the server built. The web page is off on our test server; not seen.
//   Upstream: not offered yet. A one-line pull request.
//   By:      Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
