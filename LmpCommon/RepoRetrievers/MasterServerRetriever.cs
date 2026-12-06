using LmpCommon.Collection;
using LmpCommon.Time;
using LmpGlobal;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;

#pragma warning disable SYSLIB0014

namespace LmpCommon.RepoRetrievers
{
    /// <summary>
    /// This class retrieves the ips of master servers that are stored in:
    /// <see cref="RepoConstants.MasterServersListUrl"/>
    /// </summary>
    public static class MasterServerRetriever
    {
        private static readonly ConcurrentHashSet<IPEndPoint> MasterServersEndpoints = new ConcurrentHashSet<IPEndPoint>();
        public static ConcurrentHashSet<IPEndPoint> MasterServers
        {
            get
            {
                // FORK: lmp-cs18 (1) -- our own master servers: the list given, never fetched
                if (Own) return MasterServersEndpoints;

                if (_lastRequestTime == DateTime.MinValue)
                {
                    //Run syncronously if it's the first time
                    RefreshMasterServersList();
                    _lastRequestTime = LunaComputerTime.UtcNow;
                }
                else if (LunaComputerTime.UtcNow - _lastRequestTime > MaxRequestInterval)
                {
                    _ = Task.Run(RefreshMasterServersList);
                    _lastRequestTime = LunaComputerTime.UtcNow;
                }

                return MasterServersEndpoints;
            }
        }

        private static readonly TimeSpan MaxRequestInterval = TimeSpan.FromMinutes(15);
        private static DateTime _lastRequestTime = DateTime.MinValue;

        // FORK: lmp-cs18 (1) -- our own master servers in place of upstream's list on GitHub
        /// <summary>
        /// True once <see cref="UseOwn"/> was given at least one master server: the list is never fetched from GitHub,
        /// and the lookups of this machine's public address (<see cref="LunaNetUtils.GetOwnExternalIpAddress"/>) are
        /// not made. A private network of our own servers and games, nothing asked of the internet.
        /// </summary>
        public static bool Own { get; private set; }

        /// <summary>The list given to <see cref="UseOwn"/>, as written ("host:port, host:port"), or empty.</summary>
        public static string OwnList { get; private set; } = string.Empty;

        /// <summary>
        /// Use these master servers ("host:port", separated by commas, semicolons or spaces; a host name is resolved
        /// here) and never upstream's list. An empty list, or one with no usable entry, changes nothing (upstream's
        /// behaviour).
        /// </summary>
        public static void UseOwn(string list)
        {
            if (string.IsNullOrWhiteSpace(list)) return;
            var found = new List<IPEndPoint>();
            foreach (var item in list.Split(new[] { ',', ';', ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                try
                {
                    var endpoint = LunaNetUtils.CreateEndpointFromString(item.Trim());
                    if (endpoint != null) found.Add(endpoint);
                }
                catch (Exception)
                {
                    //Ignore the bad entry
                }
            }
            if (found.Count == 0) return;

            MasterServersEndpoints.Clear();
            foreach (var endpoint in found)
                MasterServersEndpoints.Add(endpoint);
            OwnList = list.Trim();
            Own = true;
        }

        private static void RefreshMasterServersList()
        {
            if (Own) return; // FORK: lmp-cs18 (1)
            try
            {
                ServicePointManager.ServerCertificateValidationCallback = GithubCertification.MyRemoteCertificateValidationCallback;
                using (var client = new WebClient())
                using (var stream = client.OpenRead(RepoConstants.MasterServersListUrl))
                {
                    using (var reader = new StreamReader(stream))
                    {
                        var content = reader.ReadToEnd();
                        var servers = content
                            .Trim()
                            .Split('\n')
                            .Where(s => !s.StartsWith("#") && s.Contains(":") && !string.IsNullOrEmpty(s))
                            .ToArray();

                        MasterServersEndpoints.Clear();

                        foreach (var server in servers)
                        {
                            try
                            {
                                var endpoint = LunaNetUtils.CreateEndpointFromString(server);
                                if (endpoint != null)
                                    MasterServersEndpoints.Add(endpoint);
                            }
                            catch (Exception)
                            {
                                //Ignore the bad server
                            }
                        }
                    }
                }
            }
            catch (Exception)
            {
                //Ignored
            }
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
// 2026-12-06 - lmp-cs18: our own master server, nothing asked of the internet.
//   Write-up: CustomCodeDoc/change-sets/lmp-cs18-own-master-server.md
//   MasterServerRetriever.UseOwn: a list of our own master servers, used in place of
//   upstream's list on GitHub, which is then never fetched (Own).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
