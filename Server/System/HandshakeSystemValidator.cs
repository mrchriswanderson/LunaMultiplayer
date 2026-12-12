using LmpCommon;
using LmpCommon.Enums;
using LmpCommon.Message.Data.Handshake; // FORK: R4-30 (r4)
using Server.Client;
using Server.Command.Command;
using Server.Log; // FORK: R4-30 (r4)
using Server.Settings.Structures;
using System.Linq;
using System.Text.RegularExpressions;

namespace Server.System
{
    public partial class HandshakeSystem
    {
        public static bool PlayerNameIsValid(string playerName, out string reason)
        {
            reason = string.Empty;
            if (string.IsNullOrEmpty(playerName))
            {
                reason = "Username too short. Min chars: 1";
                return false;
            }

            if (playerName.Length > GeneralSettings.SettingsStore.MaxUsernameLength)
            {
                reason = $"Username too long. Max chars: {GeneralSettings.SettingsStore.MaxUsernameLength}";
                return false;
            }

            var regex = new Regex(@"^[-_a-zA-Z0-9]+$"); // Regex to only allow alphanumeric, dashes and underscore
            if (!regex.IsMatch(playerName))
            {
                reason = "Invalid username characters (only A-Z, a-z, numbers, - and _)";
                return false;
            }

            return true;
        }

        private bool CheckUsernameLength(ClientStructure client, string username, out string reason)
        {
            reason = string.Empty;
            if (!PlayerNameIsValid(username, out var validationReason))
            {
                if (validationReason.Contains("long") || validationReason.Contains("short"))
                {
                    reason = validationReason;
                    HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.InvalidPlayername, reason);
                    return false;
                }
            }

            return true;
        }

        private bool CheckServerFull(ClientStructure client, out string reason)
        {
            reason = string.Empty;
            if (ClientRetriever.GetActiveClientCount() >= GeneralSettings.SettingsStore.MaxPlayers)
            {
                reason = "Server full";
                HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.ServerFull, reason);
                return false;
            }
            return true;
        }

        private bool CheckPlayerIsBanned(ClientStructure client, string uniqueId, out string reason)
        {
            reason = string.Empty;
            if (BanPlayerCommand.GetBannedPlayers().Contains(uniqueId))
            {
                reason = "Banned";
                HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.PlayerBanned, reason);
                return false;
            }
            return true;
        }

        private bool CheckUsernameIsReserved(ClientStructure client, string playerName, out string reason)
        {
            reason = string.Empty;
            if (playerName == "Initial" || playerName == GeneralSettings.SettingsStore.ConsoleIdentifier)
            {
                reason = "Using reserved name";
                HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.InvalidPlayername, reason);
                return false;
            }
            return true;
        }

        // FORK: lmp-cs15 (2) -- S11: a player's join refused while the master is not connected
        //   (see the Fork Change Notes at the end of this file)
        private bool CheckMasterIsOnline(ClientStructure client, string playerName, out string reason)
        {
            reason = string.Empty;
            var master = WarpSettings.SettingsStore.MasterPlayerName;
            // FORK: lmp-cs15 (11) -- "/master hold": the master itself kept out for a test (notes in MasterHoldSystem.cs)
            if (!string.IsNullOrEmpty(master) && playerName == master && MasterHoldSystem.On)
            {
                reason = "the master is held off by the server console (/master hold off lets it in)";
                HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.ServerFull, reason);
                return false;
            }
            if (string.IsNullOrEmpty(master) || !WarpSettings.SettingsStore.RefuseJoinWithoutMaster || playerName == master)
                return true;
            if (ClientRetriever.GetAuthenticatedClients().Any(c => c.PlayerName == master))
                return true;
            reason = "the master is not online; try again shortly";
            // (ServerFull: a "not now" every client build knows; the client shows the reason)
            HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.ServerFull, reason);
            return false;
        }

        // FORK: lmp-cs20 (6) -- GeneralSettings AllowSpectators false: a spectator's join refused, with the reason
        private bool CheckSpectatorAllowed(ClientStructure client, string role, out string reason)
        {
            reason = string.Empty;
            if (!PlayerRoles.IsSpectator(role) || GeneralSettings.SettingsStore.AllowSpectators)
                return true;
            reason = "this server does not allow spectators (AllowSpectators is off); join as a player";
            // (ServerFull, as lmp-cs15's refusal: a code every client build knows; the client shows the reason)
            HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.ServerFull, reason);
            return false;
        }

        // FORK: R4-30 (r4) -- GeneralSettings MinimumGameRelease: a game older than it is refused, with both versions
        private bool CheckGameRelease(ClientStructure client, HandshakeRequestMsgData data, out string reason)
        {
            reason = string.Empty;
            var minimum = GeneralSettings.SettingsStore.MinimumGameRelease?.Trim();
            if (string.IsNullOrEmpty(minimum)) return true;
            if (ForkInfo.CompareReleases(minimum, minimum) == null)
            {
                LunaLog.Warning($"MinimumGameRelease '{minimum}' is not a release (such as r4 or r4-pre): no minimum applied");
                return true;
            }
            // a game that does not say its release is older than r4-pre, the first release that says it
            var older = ForkInfo.CompareReleases(data.ForkRelease, data.ForkRelease) != null
                ? ForkInfo.CompareReleases(data.ForkRelease, minimum) < 0
                : ForkInfo.CompareReleases(minimum, "r4-pre") >= 0;
            if (!older) return true;
            reason = $"this server needs LMP {LmpVersioning.CurrentVersion.ToString(3)}{minimum} or newer and this game is {GameVersion(data)}: " +
                     $"install the server's release, {ForkInfo.Version}";
            // (ServerFull, as lmp-cs15's refusal: a code every client build knows; the client shows the reason)
            HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.ServerFull, reason);
            return false;
        }

        // FORK: lmp-cs41 (4) -- GeneralSettings MinimumWarpProtocol: a game whose LMP client is older is refused, with the reason
        private bool CheckWarpProtocol(ClientStructure client, HandshakeRequestMsgData data, out string reason)
        {
            reason = string.Empty;
            var minimum = GeneralSettings.SettingsStore.MinimumWarpProtocol;
            if (minimum <= 0 || data.WarpProtocol >= minimum) return true;
            reason = "This server shares warp turns (LMP fork lmp-cs41): update your LMP client";
            // (ServerFull, as lmp-cs15's refusal: a code every client build knows; the client shows the reason)
            HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.ServerFull, reason);
            return false;
        }

        // FORK: R4-30 (r4) -- the warning for a game on another release or build than the server's; empty when they match
        private static string GameVersionNote(HandshakeRequestMsgData data)
        {
            if (string.IsNullOrEmpty(data.ForkRelease))
                return $"this game does not say its LMP release (older than r4, or upstream LMP) and the server is {ForkInfo.Version}: " +
                       "fork features may not work alike; install the server's release";
            if (!string.Equals(data.ForkRelease, ForkInfo.Release, global::System.StringComparison.OrdinalIgnoreCase))
            {
                var order = ForkInfo.CompareReleases(data.ForkRelease, ForkInfo.Release);
                var which = order == null ? "another release than" : order < 0 ? "older than" : "newer than";
                return $"this game ({GameVersion(data)}) is {which} the server ({ForkInfo.Version}): " +
                       "fork features may not work alike; install the server's release";
            }
            // the same release: another build when both commits are known and neither is a prefix of the other
            // (a short hash can be 7 or more characters)
            var gameCommit = ForkInfo.CommitBase(data.ForkCommit);
            var serverCommit = ForkInfo.CommitBase(ForkInfo.Commit);
            if (gameCommit.Length > 0 && serverCommit.Length > 0 && !gameCommit.StartsWith(serverCommit, global::System.StringComparison.Ordinal) && !serverCommit.StartsWith(gameCommit, global::System.StringComparison.Ordinal))
                return $"the same release ({ForkInfo.Version}) but another build: this game's commit {data.ForkCommit}, the server's {ForkInfo.Commit}";
            return string.Empty;
        }

        private static string GameVersion(HandshakeRequestMsgData data) =>
            $"{data.MajorVersion}.{data.MinorVersion}.{data.BuildVersion}" +
            (string.IsNullOrEmpty(data.ForkRelease) ? " without a fork release (older than r4, or upstream LMP)" : data.ForkRelease);

        private bool CheckPlayerIsAlreadyConnected(ClientStructure client, string playerName, out string reason)
        {
            reason = string.Empty;
            var existingClient = ClientRetriever.GetClientByName(playerName);
            if (existingClient != null)
            {
                reason = "Username already taken";
                HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.InvalidPlayername, reason);
                return false;
            }
            return true;
        }

        private bool CheckUsernameCharacters(ClientStructure client, string playerName, out string reason)
        {
            reason = string.Empty;
            if (!PlayerNameIsValid(playerName, out var validationReason))
            {
                if (validationReason.Contains("characters"))
                {
                    reason = validationReason;
                    HandshakeSystemSender.SendHandshakeReply(client, HandshakeReply.InvalidPlayername, reason);
                    return false;
                }
            }
            return true;
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-07 - lmp-cs15 (2): S11, no join while the master is away.
//   Change set lmp-cs15
//   With WarpSettings MasterPlayerName set and RefuseJoinWithoutMaster on (default), a
//   player other than the master is refused at the handshake while the master is not
//   connected: "the master is not online; try again shortly". The
//   master verifies every career change, so a game joined without it would play
//   unverified. A player already on when the master drops stays on.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-07 - lmp-cs20 (6): CheckSpectatorAllowed.
//   Change set lmp-cs20
//   With GeneralSettings AllowSpectators false, a spectator's join is refused:
//   "this server does not allow spectators ..." (reply ServerFull, as lmp-cs15's
//   refusal: every client build shows the reason).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (4) CheckWarpProtocol: with GeneralSettings MinimumWarpProtocol above the game's warp
//   protocol (0 from a game older than lmp-cs41), the join is refused: "This server
//   shares warp turns (LMP fork lmp-cs41): update your LMP client" (reply ServerFull, as
//   the other refusals: every client build shows the reason).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
