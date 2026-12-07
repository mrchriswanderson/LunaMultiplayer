namespace LmpCommon.Message.Types
{
    public enum WarpMessageType
    {
        SubspacesRequest = 1,
        SubspacesReply = 2,
        NewSubspace = 3,
        ChangeSubspace = 4,
        WarpingTime = 5,
        // FORK: lmp-cs16 (1) -- the server moving a lagging client forward to the newest subspace
        ForceSync = 6,
        // FORK: lmp-cs27 (1) -- the server's warp gate: the incident hold, the no-warp windows, who is warping
        Gate = 7
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs16: the master keeps time (phase A, forced sync).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs16-master-time-authority.md
//   ForceSync = 6, a server-to-client warp message. Old clients do not know it (an unknown
//   subtype throws), so the server sends it only when WarpSettings MasterPlayerName is set.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: the warp gate (the control tower, part 1).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs27-warp-gate.md
//   Gate = 7, server to client. Sent only while WarpSettings MasterPlayerName is set (as
//   ForceSync), so every game on such a server must run an lmp-cs27 client.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
