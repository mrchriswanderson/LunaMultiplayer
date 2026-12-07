using LmpCommon;
using LmpCommon.Message.Interface;
using System;
using System.Collections.Generic;

namespace LmpClient.Network
{
    // FORK: lmp-cs20 (9) -- this game's role (full or spectator), and its one check of what a spectator may not send (a new file)
    /// <summary>
    /// This game's role on the server: a full player (today's LMP) or a spectator ("Join as spectator" in the connect
    /// window). Set before each connection, sent in the handshake request (HandshakeRequestMsgData.Role) and kept
    /// until the next connection. A spectator's game never changes the universe: NetworkSender drops every message
    /// PlayerRoles.RefusedForSpectator names, LockSystem takes no lock but the Spectator lock, WarpSystem refuses
    /// every warp, and VesselCommon.IsSpectating holds in flight, whoever controls the craft (or nobody).
    /// Other mods (the AI Bridge) read Role and Active by reflection.
    /// </summary>
    public static class SpectatorRole
    {
        /// <summary>True when this game joined (or is joining) as a spectator.</summary>
        public static volatile bool Active;

        /// <summary>"spectator" or "full" (PlayerRoles).</summary>
        public static string Role => Active ? PlayerRoles.Spectator : PlayerRoles.Full;

        private static readonly object LogGate = new object();
        private static readonly Dictionary<string, DateTime> LastLogged = new Dictionary<string, DateTime>();

        /// <summary>
        /// True when this game is a spectator and may not send the message (it is then not sent). Logged once a
        /// minute per family. Called from any thread.
        /// </summary>
        public static bool Refuses(IMessageBase message)
        {
            if (!Active || !(message is IClientMessageBase clientMessage)) return false;
            var family = PlayerRoles.RefusedForSpectator(clientMessage);
            if (family == null) return false;

            lock (LogGate)
            {
                var now = DateTime.UtcNow;
                if (!LastLogged.TryGetValue(family, out var last) || (now - last).TotalSeconds >= 60)
                {
                    LastLogged[family] = now;
                    LunaLog.Log($"[LMP]: Spectator: not sent: {family}{Detail(clientMessage)} (a spectator never changes the universe; logged once a minute)");
                }
            }
            return true;
        }

        // FORK: lmp-cs20 (10) -- which scenarios a held-back scenario upload carried (the game's periodic save of its
        //   career state, sent with no action by the player): N24
        private static string Detail(IClientMessageBase message)
        {
            try
            {
                if (message.Data is LmpCommon.Message.Data.Scenario.ScenarioDataMsgData d && d.ScenarioCount > 0)
                {
                    var names = new List<string>();
                    for (var i = 0; i < d.ScenarioCount && i < d.ScenariosData.Length; i++) names.Add(d.ScenariosData[i]?.Module);
                    return " [" + string.Join(", ", names) + "; the game's periodic upload]";
                }
            }
            catch (Exception) { }
            return string.Empty;
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-07 - lmp-cs20 (9): this game's role (a new file).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs20-spectator.md
//   SpectatorRole.Active, set by the connect window before connecting, sent in the
//   handshake; Refuses, the game's one check of what a spectator may not send (the
//   list in PlayerRoles, shared with the server), logged once a minute per family.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs20 (10): the spectator's "not sent" line names the scenarios of a
//   held-back scenario upload, the game's periodic save sent with no action by the player
//   (N24, r3 Test 2 C10: "not sent: Scenario ScenarioDataMsgData" named none).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
