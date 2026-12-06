namespace LmpCommon.Enums
{
    public enum ServerMessageType
    {
        Handshake = 0,
        Settings = 1,
        Chat = 3,
        PlayerStatus = 4,
        PlayerColor = 5,
        Scenario = 6,
        Kerbal = 7,
        Vessel = 8,
        CraftLibrary = 9,
        Flag = 10,
        Motd = 11,
        Warp = 12,
        Lock = 13,
        Mod = 14,
        Admin = 15,
        PlayerConnection = 16,
        Groups = 17,
        Facility = 18,
        Screenshot = 19,
        ShareProgress = 20,
        Universe = 21, // FORK: lmp-cs24 -- the universe query's reply
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs24: the server's universe as a query point.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs24-universe-query.md
//   Universe = 21: the server's record, to the game that asked.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
