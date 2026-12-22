using LmpCommon.Enums;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;

namespace Server.System
{
    // FORK: lmp-cs16 (6) -- the server keeping every client at the newest subspace (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// With WarpSettings MasterPlayerName set, every authenticated client that is behind the newest subspace (and not
    /// warping) is told to move forward to it: at once when a newer subspace appears or a client lands behind, and again
    /// every ForceSyncRepeatSeconds while it stays behind. The client moves at its next safe moment (its own rules); the
    /// master's client, which never flies, moves at once, so the master is never behind.
    /// </summary>
    public static class ForcedSyncSystem
    {
        /// <summary>Within this many seconds of the newest subspace a client counts as in step.</summary>
        private const double InStepSeconds = 1.0;

        private static readonly ConcurrentDictionary<string, Tuple<int, DateTime>> LastSent = new ConcurrentDictionary<string, Tuple<int, DateTime>>();
        private static readonly object SendLock = new object();

        public static bool Active => !string.IsNullOrEmpty(WarpSettings.SettingsStore.MasterPlayerName) && WarpSettings.SettingsStore.WarpMode == WarpMode.Subspace;

        /// <summary>Tell every client behind the newest subspace to move to it. reminder: only those not told in the last ForceSyncRepeatSeconds.</summary>
        public static void PushLagging(string reason, bool reminder = false)
        {
            if (!Active || WarpContext.Subspaces.IsEmpty) return;
            // FORK: lmp-cs27 (7) -- nobody is moved under the incident hold
            if (HoldSystem.On) return;
            lock (SendLock)
            {
                var latest = WarpContext.LatestSubspace;
                var repeat = TimeSpan.FromSeconds(Math.Max(5, WarpSettings.SettingsStore.ForceSyncRepeatSeconds));
                foreach (var client in ClientRetriever.GetAuthenticatedClients())
                {
                    // Not placed yet (just connected: the client moves to the newest itself) or warping (its warp ends in a new subspace).
                    if (client.Subspace < 0) continue;
                    // FORK: lmp-cs27 (7) -- a player in its own no-warp window is not moved (a forced-sync rule of lmp-cs16)
                    if (WarpGateSystem.OwnsWindow(client.PlayerName)) continue;
                    // FORK: lmp-cs27 (22) -- the player warping, or the one that made the newest subspace, is not told to move
                    //   (client.Subspace keeps its old subspace while it warps, so the "< 0" test above never sees a warp)
                    if (client.PlayerName == WarpGateSystem.WarpingPlayer || client.PlayerName == latest.Creator) continue;
                    if (client.Subspace == latest.Id) { LastSent.TryRemove(client.PlayerName, out _); continue; }
                    if (!WarpContext.Subspaces.TryGetValue(client.Subspace, out var own)) continue;
                    var behind = latest.Time - own.Time;
                    if (behind < InStepSeconds) { LastSent.TryRemove(client.PlayerName, out _); continue; }

                    // Told already about this subspace: a reminder waits ForceSyncRepeatSeconds, an event 5 s (no bursts).
                    if (LastSent.TryGetValue(client.PlayerName, out var sent) && sent.Item1 == latest.Id && DateTime.UtcNow - sent.Item2 < (reminder ? repeat : TimeSpan.FromSeconds(5)))
                        continue;

                    var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<WarpForceSyncMsgData>();
                    msgData.Subspace = latest.Id;
                    msgData.ServerTimeDifference = latest.Time;
                    msgData.Reason = reason;
                    MessageQueuer.SendToClient<WarpSrvMsg>(client, msgData);
                    LastSent[client.PlayerName] = Tuple.Create(latest.Id, DateTime.UtcNow);

                    LunaLog.Normal($"Forced sync: {client.PlayerName} told to move from subspace {client.Subspace} to {latest.Id} " +
                                   $"({behind.ToString("F1", CultureInfo.InvariantCulture)} s forward; {reason})");
                }
            }
        }

        public static void Forget(string playerName) => LastSent.TryRemove(playerName, out _);

        // FORK: lmp-cs41 (34) -- R11: a checkpoint ends once nobody is behind
        /// <summary>The games behind the newest subspace that PushLagging would tell to move (the same rules); 0 when inactive or held.</summary>
        public static int CountLagging()
        {
            if (!Active || WarpContext.Subspaces.IsEmpty || HoldSystem.On) return 0;
            var latest = WarpContext.LatestSubspace;
            var n = 0;
            foreach (var client in ClientRetriever.GetAuthenticatedClients())
            {
                if (client.Subspace < 0 || WarpGateSystem.OwnsWindow(client.PlayerName)) continue;
                if (client.PlayerName == WarpGateSystem.WarpingPlayer || client.PlayerName == latest.Creator || client.Subspace == latest.Id) continue;
                if (!WarpContext.Subspaces.TryGetValue(client.Subspace, out var own)) continue;
                if (latest.Time - own.Time >= InStepSeconds) n++;
            }
            return n;
        }

        /// <summary>The reminders, every 15 s (each client at most every ForceSyncRepeatSeconds).</summary>
        public static async Task RemindAsync(CancellationToken token)
        {
            if (Active)
                LunaLog.Normal($"Forced sync on: the master is '{WarpSettings.SettingsStore.MasterPlayerName}'; clients behind the newest subspace are moved forward when safe");
            while (ServerContext.ServerRunning)
            {
                try
                {
                    PushLagging("still behind the newest time", true);
                }
                catch (Exception e)
                {
                    LunaLog.Error($"Forced sync: {e.Message}");
                }

                try
                {
                    await Task.Delay(15000, token);
                }
                catch (TaskCanceledException)
                {
                    break;
                }
            }
        }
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
//   A new file. Upstream LMP moves a player forward only when that player presses
//   Sync. Now the LMP server forces every sync and keeps the players in sync with the
//   master. PushLagging is called when a new subspace is made and when a client
//   changes subspace; RemindAsync repeats it for clients still
//   behind. Each order is logged ("Forced sync: ..."). Nothing happens while
//   MasterPlayerName is empty.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: the warp gate.
//   Change set lmp-cs27
//   (7) No order under the incident hold; none to a player in its own no-warp window
//   (a forced-sync rule of lmp-cs16). Others are still moved: a window forbids warps,
//   not a sync to the newest time.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27 (22): the player warping, or the creator of the newest subspace,
//   is no longer sent a forced-sync order (in a test a player was told to move from
//   subspace 116 to 117, its own subspace). The server keeps a client's last subspace
//   while it warps (it stores only subspaces >= 0), so the test for a warping client never
//   matched; the gate's warping player and the subspace's creator are skipped instead.
//   Change set lmp-cs27
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
