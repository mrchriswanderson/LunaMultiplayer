using LmpCommon;

namespace LmpClient.Network
{
    // FORK: lmp-cs17 (4) -- the server this game is on: its name, its address, its build (a new file)
    /// <summary>
    /// The server this game connected to, for the status window (and the AI Bridge, which reads it by reflection).
    /// Address is set when the connection is made; Name and Build come in the handshake reply (empty from a server
    /// older than lmp-cs17).
    /// </summary>
    public static class ConnectedServer
    {
        /// <summary>"host:port" as connected to, or empty.</summary>
        public static string Address { get; set; } = string.Empty;

        /// <summary>The server's own name (its GeneralSettings ServerName), or empty.</summary>
        public static string Name { get; set; } = string.Empty;

        /// <summary>The server's fork build ("lmp-cs17, built 26-12-06 07:05 PT, commit 1a2b3c4"), or empty.</summary>
        public static string Build { get; set; } = string.Empty;

        /// <summary>The name to show: the server's own, or "(the server did not say)" from an older server.</summary>
        public static string NameShown => string.IsNullOrEmpty(Name) ? "(the server did not say: older LMP)" : Name;

        /// <summary>The build to show, or a plain reason when the server did not send it.</summary>
        public static string BuildShown => string.IsNullOrEmpty(Build) ? "not reported (older than lmp-cs17)" : Build;

        /// <summary>This game's own fork build.</summary>
        public static string ClientBuild => ForkInfo.Text;

        public static void Clear()
        {
            Address = string.Empty;
            Name = string.Empty;
            Build = string.Empty;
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
// 2026-12-06 - lmp-cs17: which server, which build (a new file).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs17-server-and-build-info.md
//   The server's name, address and build kept for the status window (Chris: "I'm not
//   sure what KSP are connected to right now").
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
