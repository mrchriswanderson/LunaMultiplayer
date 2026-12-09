using LmpCommon.Locks;
using LmpCommon.Message.Data.Lock;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using LmpCommon.Enums;
using Server.Settings.Structures;
using System;
using System.Collections.Concurrent;
using System.Linq;

namespace Server.System
{
    public class LockSystemSender
    {
        public static void SendAllLocks(ClientStructure client)
        {
            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<LockListReplyMsgData>();
            msgData.Locks = LockSystem.LockQuery.GetAllLocks().ToArray();
            msgData.LocksCount = msgData.Locks.Length;

            MessageQueuer.SendToClient<LockSrvMsg>(client, msgData);
        }

        public static void ReleaseAndSendLockReleaseMessage(ClientStructure client, LockDefinition lockDefinition)
        {
            var lockReleaseResult = LockSystem.ReleaseLock(lockDefinition);
            if (lockReleaseResult)
            {
                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<LockReleaseMsgData>();
                msgData.Lock = lockDefinition;
                msgData.LockResult = true;

                MessageQueuer.RelayMessage<LockSrvMsg>(client, msgData);
                LunaLog.Debug($"{lockDefinition.PlayerName} released lock {lockDefinition}");
            }
            else if (!HeldByAnyone(lockDefinition))
            {
                // FORK: R4-21 (r4) -- a release of a lock nobody holds (already released, or released by the server when
                // the same player took another Control lock) is not a failure: said as such, so "failed to release" is
                // left for a lock another player holds
                LunaLog.Debug($"{lockDefinition.PlayerName} released lock {lockDefinition} (already free)");
            }
            else
            {
                SendStoredLockData(client, lockDefinition);
                LunaLog.Debug($"{lockDefinition.PlayerName} failed to release lock {lockDefinition}");
            }
        }

        // FORK: R4-21 (r4) -- whether anyone holds this lock. FORK: R4-47 (r4) -- LockQuery.LockExists(LockDefinition) now
        // finds a kerbal's lock among the Kerbal locks, so it serves every lock type here
        private static bool HeldByAnyone(LockDefinition lockDefinition)
        {
            return LockSystem.LockQuery.LockExists(lockDefinition);
        }

        public static void SendLockAcquireMessage(ClientStructure client, LockDefinition lockDefinition, bool force)
        {
            // FORK: lmp-cs15 (3) -- with a master set, only the master holds the contract lock (D3, D9)
            //   (see the Fork Change Notes at the end of this file)
            if (ContractLockRefused(lockDefinition) || AsteroidCometLockRefused(lockDefinition)) // FORK: R4-32 (r4) -- and the AsteroidComet lock
            {
                SendStoredLockData(client, lockDefinition);
                return;
            }
            if (LockSystem.AcquireLock(lockDefinition, force, out var repeatedAcquire))
            {
                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<LockAcquireMsgData>();
                msgData.Lock = lockDefinition;
                msgData.Force = force;

                MessageQueuer.SendToAllClients<LockSrvMsg>(msgData);

                //Just log it if we actually changed the value. Users might send repeated acquire locks as they take a bit of time to reach them...
                if (!repeatedAcquire)
                    LunaLog.Debug($"{lockDefinition.PlayerName} acquired lock {lockDefinition}");
            }
            else
            {
                SendStoredLockData(client, lockDefinition);
                LunaLog.Debug($"{lockDefinition.PlayerName} failed to acquire lock {lockDefinition}");
            }
        }

        // FORK: lmp-cs15 (3)
        private static string MasterName => WarpSettings.SettingsStore.MasterPlayerName;
        private static readonly ConcurrentDictionary<string, DateTime> ContractRefusalLogged = new ConcurrentDictionary<string, DateTime>();

        /// <summary>The contract lock asked by a player other than the master, while a master is set: refused.</summary>
        private static bool ContractLockRefused(LockDefinition lockDefinition)
        {
            if (lockDefinition.Type != LockType.Contract || string.IsNullOrEmpty(MasterName) || lockDefinition.PlayerName == MasterName)
                return false;
            var now = DateTime.UtcNow;
            if (!ContractRefusalLogged.TryGetValue(lockDefinition.PlayerName, out var last) || now - last > TimeSpan.FromMinutes(1))
            {
                ContractRefusalLogged[lockDefinition.PlayerName] = now;
                LunaLog.Normal($"Contract lock: {lockDefinition.PlayerName} asked for it; only the master ({MasterName}) holds it");
            }
            return true;
        }

        // FORK: R4-32 (r4) -- the AsteroidComet lock (the game holding it spawns asteroids and comets) is the master's
        //   while the master is connected; while it is away any game may take it, and it comes back when the master joins.
        /// <summary>The AsteroidComet lock asked by a player other than the master while the master is connected: refused.</summary>
        private static bool AsteroidCometLockRefused(LockDefinition lockDefinition)
        {
            if (lockDefinition.Type != LockType.AsteroidComet || string.IsNullOrEmpty(MasterName) || lockDefinition.PlayerName == MasterName)
                return false;
            return ClientRetriever.GetAuthenticatedClients().Any(c => c.PlayerName == MasterName);
        }

        /// <summary>
        /// The master has joined: a contract lock another player holds (taken while the master was away, before this
        /// server ran lmp-cs15) is released to every game, so each asks again and only the master's ask is granted.
        /// The AsteroidComet lock likewise (R4-32): another game may hold it while the master is away.
        /// </summary>
        public static void MasterJoined(ClientStructure master)
        {
            if (string.IsNullOrEmpty(MasterName) || master.PlayerName != MasterName) return;
            foreach (var type in new[] { LockType.Contract, LockType.AsteroidComet })
            {
                var held = LockSystem.LockQuery.GetAllLocks().FirstOrDefault(l => l.Type == type);
                if (held == null || held.PlayerName == MasterName) continue;
                if (!LockSystem.ReleaseLock(held)) continue;
                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<LockReleaseMsgData>();
                msgData.Lock = held;
                msgData.LockResult = true;
                MessageQueuer.SendToAllClients<LockSrvMsg>(msgData);
                LunaLog.Normal($"{type} lock: taken from {held.PlayerName} for the master ({MasterName})");
            }
        }

        /// <summary>
        /// Whenever a release/acquire lock fails, call this method to relay the correct lock definition to the player
        /// </summary>
        private static void SendStoredLockData(ClientStructure client, LockDefinition lockDefinition)
        {
            var storedLockDef = LockSystem.LockQuery.GetLock(lockDefinition.Type, lockDefinition.PlayerName, lockDefinition.VesselId, lockDefinition.KerbalName);
            if (storedLockDef != null)
            {
                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<LockAcquireMsgData>();
                msgData.Lock = storedLockDef;
                MessageQueuer.SendToClient<LockSrvMsg>(client, msgData);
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
// 2026-12-07 - lmp-cs15 (3): the contract lock is the master's (S10, first part).
//   Write-up: CustomCodeDoc/change-sets/lmp-cs15-coop-career-contracts-science.md
//   With WarpSettings MasterPlayerName set, a contract lock asked by any other player is
//   refused (its game is sent the lock as stored), and when the master joins, a contract
//   lock another player holds is released to every game; each game asks again (upstream's
//   ShareContractsEvents.LockReleased) and only the master is granted it. Upstream gives
//   the lock to the first game in, whose clock then makes the offers and ends them.
//   Chris: the master holds the contract lock, its clock deciding offers and deadlines
//   (form a44b, D3); "the master needs to be the one controlling the contract" (D9).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-08 - R4-32 (r4): the AsteroidComet lock comes back to the master too.
//   When the master returned, the server gave the contract lock back but the AsteroidComet
//   lock stayed with the game that took it while the master was away. Now, while the master
//   is connected, another player's ask for it is refused (its game is sent the lock as
//   stored), and when the master joins, the lock another player holds is released to every
//   game; each asks again (AsteroidCometEvents.LockReleased) and only the master is granted
//   it. While the master is away any game may take it, so asteroids and comets still come.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-08 - R4-47 (r4): a kerbal's lock is held on the server.
//   LockQuery.LockExists(LockDefinition) looked a Kerbal lock up among the Spectator locks,
//   so the server never found a kerbal's lock held. HeldByAnyone, which went around that,
//   now calls LockExists(LockDefinition) for every lock type.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
