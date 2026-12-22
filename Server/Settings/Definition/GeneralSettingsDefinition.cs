using LmpCommon.Enums;
using LmpCommon.Xml;
using System;

namespace Server.Settings.Definition
{
    [Serializable]
    public class GeneralSettingsDefinition
    {
        [XmlComment(Value = "Name of the server. Max 30 char")]
        public string ServerName { get; set; } = "Luna Server";

        [XmlComment(Value = "Description of the server. Max 200 char")]
        public string Description { get; set; } = "Luna Server Description";

        [XmlComment(Value = "By default this will be given by the masterserver but you can override it here if you want. Max 2 char")]
        public string CountryCode { get; set; } = "";

        [XmlComment(Value = "Website text to display (discord, website, forum, etc). Can be left empty. Max 15 char")]
        public string WebsiteText { get; set; } = "LMP";

        [XmlComment(Value = "Actual website URL. Can be left empty. Max 60 char")]
        public string Website { get; set; } = "lunamultiplayer.com";

        [XmlComment(Value = "Password for the server. Leave it empty if you want to make a public server. Max 30 chars")]
        public string Password { get; set; } = "";

        [XmlComment(Value = "Admin password for the server. Leave it empty if you don't want to allow server administration from KSP. Max 30 chars")]
        public string AdminPassword { get; set; } = "";

        [XmlComment(Value = "Specify the server's MOTD (message of the day). 255 chars max")]
        public string ServerMotd { get; set; } = "Hi %Name%!\nWelcome to %ServerName%.\nOnline players: %PlayerCount%";

        [XmlComment(Value = "Writes the server's MOTD (message of the day) in the chat of the user who joins")]
        public bool PrintMotdInChat { get; set; } = false;

        [XmlComment(Value = "Maximum amount of players that can join the server.")]
        public int MaxPlayers { get; set; } = 20;

        // FORK: lmp-cs20 (5) -- whether a game may join as a spectator ("Join as spectator" in the connect window)
        [XmlComment(Value = "Allow players to join as spectators (the connect window's \"Join as spectator\"): a spectator watches any craft " +
                            "and never changes the universe (no craft, locks, warps, scenarios, kerbals or career changes). " +
                            "False: a spectator's join is refused with that reason")]
        public bool AllowSpectators { get; set; } = true;

        // FORK: R4-30 (r4) -- the oldest fork release a game may join with
        [XmlComment(Value = "The oldest LMP fork release a game may join with, such as r4 (r4-pre comes before r4). Empty: any. " +
                            "An older game is refused with the reason; a game that does not say its release (older than r4, or " +
                            "upstream LMP) counts as older than r4-pre. A game on another release or build than the server's " +
                            "joins with a warning in its LMP window and the server's log")]
        public string MinimumGameRelease { get; set; } = "";

        // FORK: lmp-cs41 (4) -- the oldest warp protocol a game may join with
        [XmlComment(Value = "The oldest warp protocol a game's LMP client may join with; 0: any. A game whose client is older " +
                            "is refused at the join with the reason. 41 = warp turns and the queue (lmp-cs41): one player " +
                            "warps at a time in turns, and the warp gate is told to every game even without a master " +
                            "(WarpSettings MasterPlayerName)")]
        public int MinimumWarpProtocol { get; set; } = 0;

        [XmlComment(Value = "Maximum length of a username.")]
        public int MaxUsernameLength { get; set; } = 15;

        [XmlComment(Value = "Specify in minutes how often /dekessler automatically runs. 0 = Disabled")]
        public float AutoDekessler { get; set; } = 0.5f;

        // FORK: lmp-cs09 -- which debris /dekessler and AutoDekessler remove
        //   (see the Fork Change Notes at the end of this file)
        [XmlComment(Value = "Which debris /dekessler and AutoDekessler remove. Values: All (every debris vessel, wherever it is), " +
                            "SurfaceOnly (only debris that is landed or splashed: debris in orbit or still coming down is kept. " +
                            "Stock KSP has no orbital decay, so debris in a stable orbit stays until removed with /dekessler <id>; " +
                            "/dekessler list shows the debris)")]
        public DekesslerMode DekesslerMode { get; set; } = DekesslerMode.All;

        // FORK: lmp-cs09 -- the most debris DekesslerMode SurfaceOnly keeps away from the surface
        //   (see the Fork Change Notes at the end of this file)
        [XmlComment(Value = "With DekesslerMode SurfaceOnly: the most debris kept away from the surface. 0 = no limit. Above it, each sweep " +
                            "removes debris that is coming down first, then the one with the fewest parts, then the oldest; never debris " +
                            "on the keep list (/dekessler keep <id>), loaded in a game, or with a docking port, stored charge or Vessel Naming. " +
                            "Each game's own Max Persistent Debris (250 by default) counts all its craft: keep this well below it")]
        public int MaxDebris { get; set; } = 0;

        // FORK: lmp-cs09 -- debris near a station goes last under MaxDebris; the farthest goes first
        //   (see the Fork Change Notes at the end of this file)
        [XmlComment(Value = "With MaxDebris: debris whose orbit is near a station (a vessel of type Station around the same body: " +
                            "its periapsis-to-apoapsis range within this many km of the station's, its plane within 10 degrees) " +
                            "is removed last, and debris far from every station first, the costliest for a tug to fetch first. " +
                            "0 = off: the fewest parts go first")]
        public int DebrisNearKm { get; set; } = 0;

        [XmlComment(Value = "Specify in minutes how often /nukeksc automatically runs. 0 = Disabled")]
        public float AutoNuke { get; set; } = 0.0f;

        [XmlComment(Value = "Enable use of Cheats in-game.")]
        public bool Cheats { get; set; } = true;

        [XmlComment(Value = "Allow players to sack kerbals")]
        public bool AllowSackKerbals { get; set; } = false;

        [XmlComment(Value = "Specify the Name that will appear when you send a message using the server's console.")]
        public string ConsoleIdentifier { get; set; } = "Server";

        [XmlComment(Value = "Specify the gameplay difficulty of the server. Values: Easy, Normal, Moderate, Hard, Custom")]
        public GameDifficulty GameDifficulty { get; set; } = GameDifficulty.Normal;

        [XmlComment(Value = "Specify the game Type. Values: Sandbox, Career, Science")]
        public GameMode GameMode { get; set; } = GameMode.Sandbox;

        [XmlComment(Value = "Enable mod control. WARNING: Only consider turning off mod control for private servers. " +
                            "The game will constantly complain about missing parts if there are missing mods. " +
                            "Read this wiki page: https://github.com/LunaMultiplayer/LunaMultiplayer/wiki/Mod-file to understand how it works")]
        public bool ModControl { get; set; } = true;

        [XmlComment(Value = "How many untracked asteroids to spawn into the universe. 0 = Disabled")]
        public int NumberOfAsteroids { get; set; } = 5;

        [XmlComment(Value = "How many untracked comets to spawn into the universe. 0 = Disabled")]
        public int NumberOfComets { get; set; } = 5;

        [XmlComment(Value = "Terrain quality. All clients will need to have this setting in their KSP to avoid terrain differences. Values: Low, Default, High, Ignore. Using 'Ignore' might create bugs")]
        public TerrainQuality TerrainQuality { get; set; } = TerrainQuality.High;

        [XmlComment(Value = "Specify the minimum distance in which vessels can interact with eachother at the launch pad and runway")]
        public float SafetyBubbleDistance { get; set; } = 100.0f;

        [XmlComment(Value = "Max number of parts that a vessel can have when spawning")]
        public int MaxVesselParts { get; set; } = 200;
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - lmp-cs09: /dekessler can keep the debris that is still in space. The
//              full entry is at the end of Server/Command/Command/DekesslerCommand.cs.
//              This file's part:
//   Change set lmp-cs09
//   The settings DekesslerMode (All, the default, as before; or SurfaceOnly),
//   MaxDebris (0, the default, no limit) and DebrisNearKm (0, the default, off), read
//   by DekesslerCommand at each sweep. The server writes them into GeneralSettings.xml
//   at its next start, as it does every new setting (SettingsBase.Load saves the
//   file).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs20 (5): AllowSpectators (default true).
//   Change set lmp-cs20
//   False: a spectator's handshake is refused with a reason (HandshakeSystemValidator).
//   Written into GeneralSettings.xml at the server's next start, as every new setting.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (4) MinimumWarpProtocol (default 0: any game). 41: a game whose LMP client does not
//   speak the warp turns of lmp-cs41 is refused at the join with the reason
//   (HandshakeSystemValidator), and with WarpMode Subspace the warp gate and its turns
//   work even without a master (WarpGateSystem.Active).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
