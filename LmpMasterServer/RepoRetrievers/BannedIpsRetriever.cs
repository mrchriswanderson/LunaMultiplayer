using LmpCommon;
using LmpCommon.Collection;
using LmpCommon.Time;
using LmpGlobal;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;

namespace LmpMasterServer.RepoRetrievers
{
    /// <summary>
    /// This class retrieves the banned ips stored in <see cref="RepoConstants.BannedIpListUrl"/>
    /// </summary>
    public static class BannedIpsRetriever
    {
        private static readonly ConcurrentHashSet<IPAddress> PrivBannedIPs = new ConcurrentHashSet<IPAddress>();
        private static readonly object RefreshLock = new object();

        private static ConcurrentHashSet<IPAddress> BannedIps
        {
            get
            {
                if (EntryPoint.Private) return PrivBannedIPs; // FORK: lmp-cs18 (4): no list from GitHub
                var now = LunaComputerTime.UtcNow;
                if (_lastRequestTime == DateTime.MinValue)
                {
                    //Run synchronously if it's the first time
                    RefreshBannedIps();
                }
                else if (now - _lastRequestTime > MaxRequestInterval)
                {
                    // Update the timestamp eagerly so concurrent callers don't schedule
                    // a flurry of background refreshes before the first one completes.
                    _lastRequestTime = now;
                    Task.Run(RefreshBannedIps);
                }

                return PrivBannedIPs;
            }
        }

        private static readonly TimeSpan MaxRequestInterval = TimeSpan.FromMinutes(10);
        private static DateTime _lastRequestTime = DateTime.MinValue;

        public static bool IsBanned(IPEndPoint endpoint)
        {
            return BannedIps.Contains(endpoint.Address);
        }

        /// <summary>
        /// Kick off an asynchronous refresh so the banned-ip cache is populated as early
        /// as possible. Safe to call before any <see cref="IsBanned"/> call; subsequent
        /// refreshes are coalesced via <see cref="MaxRequestInterval"/>.
        /// </summary>
        public static void Prewarm()
        {
            Task.Run(RefreshBannedIps);
        }

        /// <summary>
        /// Download the banned ips list from <see cref="RepoConstants.BannedIpListUrl"/>
        /// and store the correctly formed entries in <see cref="PrivBannedIPs"/>.
        /// Concurrent calls are serialized; calls that arrive while a recent refresh is
        /// still considered fresh are coalesced.
        /// </summary>
        private static void RefreshBannedIps()
        {
            lock (RefreshLock)
            {
                // Another caller already refreshed recently; skip to avoid stomping the set.
                if (_lastRequestTime != DateTime.MinValue && LunaComputerTime.UtcNow - _lastRequestTime < MaxRequestInterval)
                    return;

                try
                {
                    var handler = new HttpClientHandler();
                    handler.ServerCertificateCustomValidationCallback = (httpRequestMessage, cert, certChain, policyErrors) =>
                        GithubCertification.MyRemoteCertificateValidationCallback(null, cert, certChain, policyErrors);

                    using (var client = new HttpClient(handler))
                    using (var stream = client.GetStreamAsync(RepoConstants.BannedIpListUrl).Result)
                    using (var reader = new StreamReader(stream))
                    {
                        var content = reader.ReadToEnd();
                        var ips = content
                            .Split('\n')
                            .Select(s => s.Trim()) // Trim whitespace and \r in case of Windows line breaks
                            .Where(s => !s.StartsWith("#") && !string.IsNullOrWhiteSpace(s))
                            .ToArray();

                        PrivBannedIPs.Clear();

                        foreach (var ip in ips)
                        {
                            if (IPAddress.TryParse(ip, out var ipAddr))
                            {
                                PrivBannedIPs.Add(ipAddr);
                            }
                        }
                    }
                }
                catch (Exception)
                {
                    //Ignored
                }

                // Always update so failures fall back to the normal periodic cadence
                // rather than retrying synchronously on every IsBanned call.
                _lastRequestTime = LunaComputerTime.UtcNow;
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
//   (4) Private: the banned list is never fetched from GitHub (empty).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
