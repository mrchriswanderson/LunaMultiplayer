using LmpCommon.Enums;
using LmpCommon.Xml;
using System;

namespace Server.Settings.Definition
{
    [Serializable]
    public class WarpSettingsDefinition
    {
        [XmlComment(Value = "Specify the warp Type. Values: None, Subspace")]
        public WarpMode WarpMode { get; set; } = WarpMode.Subspace;

        // FORK: lmp-cs16 (4) -- the master player, and with it the forced sync
        //   (see the Fork Change Notes at the end of this file)
        [XmlComment(Value = "The player name of the Main Server (the headless KSP that keeps time). Set, every client that " +
                            "is behind the newest subspace is told to move forward to it, and moves at its next safe moment. " +
                            "Every client on this server must then run a LunaMultiplayer build with lmp-cs16 (an older client " +
                            "does not know the message). Empty = upstream's behaviour: each player syncs only when it chooses")]
        public string MasterPlayerName { get; set; } = string.Empty;

        // FORK: lmp-cs16 (5) -- how often the server tells a client that is still behind again
        [XmlComment(Value = "With MasterPlayerName set: seconds between two reminders to a client that is still behind the newest subspace")]
        public int ForceSyncRepeatSeconds { get; set; } = 60;

        // FORK: lmp-cs15 (1) -- S11: no player joins while the master is away
        [XmlComment(Value = "With MasterPlayerName set: a player's join is refused while the master is not connected " +
                            "(\"the master is not online; try again shortly\"), since the master keeps time and verifies the career. " +
                            "false = players may join without it (for repairs)")]
        public bool RefuseJoinWithoutMaster { get; set; } = true;

        // FORK: lmp-cs41 (34) -- R11: checkpoints in a long warp
        [XmlComment(Value = "With MasterPlayerName set: while another player or a spectator is online, a warp under way stops at a " +
                            "checkpoint after this many minutes of real time; every game behind moves forward to the warper's time, then " +
                            "the warp may go on (an AI Bridge program resumes its own warp). 0 = no checkpoints by real time")]
        public int WarpCheckpointMinutes { get; set; } = 60;

        // FORK: lmp-cs41 (34) -- R11b: and a ceiling in game time, whichever comes first
        [XmlComment(Value = "With MasterPlayerName set: a checkpoint also comes after this many Kerbin days (6 hours each) of game time " +
                            "gained in one warp, whichever comes first with WarpCheckpointMinutes. 0 = no ceiling in game time")]
        public double WarpCheckpointGameDays { get; set; } = 30;

        // FORK: lmp-cs41 (35) -- R11b's guard: its slack
        [XmlComment(Value = "With WarpCheckpointGameDays set and another game online: the game time (seconds) a warp may gain past its " +
                            "checkpoint's game-time limit before the server refuses the rest (a checkpoint can come about 3 s late at " +
                            "100,000x). Default 500000 (5 s at 100,000x); lower it only to test the guard")]
        public double WarpCheckpointSlackSeconds { get; set; } = 500000;
    }
}// 2026-12-06 - lmp-cs16: the master keeps time (phase A, forced sync).
//   Change set lmp-cs16
//   MasterPlayerName (default empty: nothing of lmp-cs16 active) and ForceSyncRepeatSeconds
//   (60): the settings of the forced sync.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs15 (1): RefuseJoinWithoutMaster (default true), S11.
//   Change set lmp-cs15
//   The master should never be offline when a client connects: the join is refused,
//   saying why.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (34): WarpCheckpointMinutes (60) and WarpCheckpointGameDays (30),
//   R11 and R11b: checkpoints in a long warp (Server/System/WarpCheckpointSystem.cs).
//   Change set lmp-cs41
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (35): WarpCheckpointSlackSeconds (500000), R11b's guard's slack.
//   Change set lmp-cs41
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
