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
        Gate = 7,
        // FORK: lmp-cs41 (1) -- a game's own warp state for the server's warp turns: busy (a program or flight plan runs),
        // and (a later phase) its flight hold; client to server only
        State = 8
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs16: the master keeps time (phase A, forced sync).
//   Change set lmp-cs16
//   ForceSync = 6, a server-to-client warp message. Old clients do not know it (an unknown
//   subtype throws), so the server sends it only when WarpSettings MasterPlayerName is set.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: the warp gate (the control tower, part 1).
//   Change set lmp-cs27
//   Gate = 7, server to client. Sent only while WarpSettings MasterPlayerName is set (as
//   ForceSync), so every game on such a server must run an lmp-cs27 client.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (1) State = 8, client to server: a game says it is busy (an autopilot program or a
//   flight plan runs), so the server does not end its warp turn for 3 minutes without a
//   warp. Sent only to a server that has told the game its warp turns (an older server
//   does not know the subtype).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
