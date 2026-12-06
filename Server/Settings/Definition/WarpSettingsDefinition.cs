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
    }
}// 2026-12-06 - lmp-cs16: the master keeps time (phase A, forced sync).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs16-master-time-authority.md
//   MasterPlayerName (default empty: nothing of lmp-cs16 active) and ForceSyncRepeatSeconds
//   (60): the settings of the forced sync.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.

