using LmpCommon.Enums;
using LmpCommon.Locks;
using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Data.Lock;
using LmpCommon.Message.Data.Scenario;
using LmpCommon.Message.Data.Vessel;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Interface;
using System;

namespace LmpCommon
{
    // FORK: lmp-cs20 (1) -- a player's role (full or spectator) and the one rule of what a spectator may not send,
    // shared by the game (which never sends them) and the server (which drops them if a game sends them anyway)
    /// <summary>
    /// A player's role, sent by the game at the end of its handshake request (HandshakeRequestMsgData.Role) and kept
    /// by the server (ClientStructure.Role). Empty (an older game) or "full": today's player. "spectator": watches,
    /// never changes the universe (CustomCodeDoc/change-sets/lmp-cs20-spectator.md).
    /// </summary>
    public static class PlayerRoles
    {
        public const string Full = "full";
        public const string Spectator = "spectator";

        /// <summary>What the status window's player list shows in front of a spectator's status.</summary>
        public const string SpectatorStatusPrefix = "Spectator - ";

        public static bool IsSpectator(string role) => string.Equals(role, Spectator, StringComparison.OrdinalIgnoreCase);

        /// <summary>The role as written in logs: "full" for an empty role (an older game).</summary>
        public static string Name(string role) => string.IsNullOrEmpty(role) ? Full : role.ToLowerInvariant();

        /// <summary>A spectator's status text, marked once (calling it again on a marked text changes nothing).</summary>
        public static string SpectatorStatus(string statusText)
        {
            statusText = statusText ?? string.Empty;
            return statusText.StartsWith(SpectatorStatusPrefix, StringComparison.Ordinal) ? statusText : SpectatorStatusPrefix + statusText;
        }

        /// <summary>
        /// Null when a spectator may send this message; otherwise the family it belongs to ("Vessel VesselPositionMsgData",
        /// "Lock LockAcquireMsgData Control" ...), for the one log line per family. A spectator may ask (lists, the universe,
        /// the vessels it lacks), chat, show its status, move to another subspace (the forced sync to the newest time),
        /// release locks and take the Spectator lock; it may not send what changes the universe: vessels (all but
        /// Sync, which only asks for the vessels it lacks), lock acquires (all but Spectator), a new subspace or a
        /// warping time, scenarios, kerbals, facilities, and every career share (funds, science, reputation,
        /// contracts, technology, parts, strategies, achievements, upgrades).
        /// </summary>
        public static string RefusedForSpectator(IClientMessageBase message)
        {
            if (message?.Data == null) return null;
            switch (message.MessageType)
            {
                case ClientMessageType.Vessel:
                    return message.Data is VesselSyncMsgData ? null : Family(message);
                case ClientMessageType.Lock:
                    return message.Data is LockAcquireMsgData acquire && acquire.Lock?.Type != LockType.Spectator
                        ? Family(message) + " " + acquire.Lock?.Type
                        : null;
                case ClientMessageType.Warp:
                    return message.Data is WarpSubspacesRequestMsgData || message.Data is WarpChangeSubspaceMsgData ? null : Family(message);
                case ClientMessageType.Scenario:
                    return message.Data is ScenarioRequestMsgData ? null : Family(message);
                case ClientMessageType.Kerbal:
                    return message.Data is KerbalsRequestMsgData ? null : Family(message);
                case ClientMessageType.Facility:
                case ClientMessageType.ShareProgress:
                    return Family(message);
                default:
                    return null;
            }
        }

        private static string Family(IClientMessageBase message) => message.MessageType + " " + message.Data.ClassName;
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-07 - lmp-cs20 (1): the spectator role (a new file).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs20-spectator.md
//   The roles (full, spectator), the spectator's status mark for the status window,
//   and RefusedForSpectator: the one list of message families a spectator may not
//   send, used by the game's NetworkSender and the server's MessageReceiver alike.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
