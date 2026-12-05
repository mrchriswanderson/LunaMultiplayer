namespace LmpCommon.Enums
{
    // FORK: lmp-cs09 -- which debris /dekessler and AutoDekessler remove (a new file)
    //   (see the Fork Change Notes at the end of this file)
    public enum DekesslerMode
    {
        All = 0,
        SurfaceOnly = 1
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - lmp-cs09: /dekessler can keep the debris that is still in space. The
//              full entry is at the end of Server/Command/Command/DekesslerCommand.cs.
//              This file's part:
//   Write-up: CustomCodeDoc/change-sets/lmp-cs09-dekessler-surface.md
//   A new file: the values of the setting GeneralSettings DekesslerMode, beside the
//   other settings' enums (GameDifficulty, TerrainQuality). All = 0, so a missing
//   value means the old behaviour. Only the server reads it.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
