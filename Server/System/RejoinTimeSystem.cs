using LmpCommon.Enums;
using LmpCommon.Message.Data.Warp;
using LmpCommon.Message.Server;
using LmpCommon.Time;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Server;
using Server.Settings.Structures;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Server.System
{
    // FORK: R4-235 (r4) -- a player who left while flying a crewed craft through the air rejoins at the time it left (a new file)
    //   (see the Fork Change Notes at the end of this file)
    /// <summary>
    /// A join goes to the newest time, and the server drops a leaver's empty subspace: a player whose game ended (a crash, a
    /// lost connection, a quit) while it flew a crewed craft in the air or on a suborbital path came back to a clock that had
    /// jumped on, and the craft was carried along its path on rails, past its periapsis or into the ground. The server now
    /// notes, when such a player leaves, the game time it left at and the craft; at its next join it makes a subspace at that
    /// time and lists the player in it (the subspace list it is sent anyway), and the client starts there
    /// (WarpEvents.OnSceneChanged). From there the forced sync moves it forward at the client's first safe moment, which
    /// waits while a crewed craft would be carried into the air or the ground (ForcedSync.OtherCraftReason).
    /// Kept in memory only: a server restart forgets it (the join then goes to the newest time, as before).
    /// </summary>
    public static class RejoinTimeSystem
    {
        private class Left
        {
            public double Ut;
            public string Craft;
            public DateTime At;
        }

        private static readonly ConcurrentDictionary<string, Left> LeftAt = new ConcurrentDictionary<string, Left>();
        private static readonly ConcurrentDictionary<string, double> WarpingDifference = new ConcurrentDictionary<string, double>();

        private static bool Active => WarpSettings.SettingsStore.WarpMode == WarpMode.Subspace;

        private static double ServerClock => TimeUtil.TicksToSeconds(LunaNetworkTime.UtcNow.Ticks - TimeContext.StartTime.Ticks);

        /// <summary>A warping game's time, as it reports it (the server keeps its last subspace >= 0 meanwhile).</summary>
        public static void Warping(string player, double serverTimeDifference) => WarpingDifference[player] = serverTimeDifference;

        /// <summary>A game in a subspace again: no longer warping.</summary>
        public static void InSubspace(string player) => WarpingDifference.TryRemove(player, out _);

        /// <summary>
        /// At a disconnect, before the player's locks are released: the crewed craft it controls in the air or on a suborbital
        /// path (the server's stored craft), and if there is one, the game time it left at.
        /// </summary>
        public static void NoteLeave(ClientStructure client)
        {
            try
            {
                if (!Active || client == null || string.IsNullOrEmpty(client.PlayerName)) return;
                var player = client.PlayerName;
                var isWarping = WarpingDifference.TryRemove(player, out var warping);
                var craft = new List<string>();
                foreach (var lockDef in LockSystem.LockQuery.GetAllControlLocks(player).ToArray())
                {
                    if (!VesselStoreSystem.CurrentVessels.TryGetValue(lockDef.VesselId, out var vessel)) continue;
                    var sit = vessel.Fields.GetSingle("sit")?.Value ?? string.Empty;
                    // FORK: R4-235 (r4) test fix -- also a closed orbit whose periapsis lies in a stock body's air (ORBITING: a planned
                    // test with a crewed craft at 45 x 124 km would have rejoined at the newest time and been carried through the air)
                    var air = sit == "ORBITING" ? PeriapsisInAir(vessel) : null;
                    if (sit != "FLYING" && sit != "SUB_ORBITAL" && air == null) continue;
                    var crew = vessel.Parts.GetAllValues().Sum(p => p.Fields.GetAll().Count(f => f.Key == "crew"));
                    if (crew == 0) continue;
                    craft.Add($"{vessel.Fields.GetSingle("name")?.Value ?? lockDef.VesselId.ToString()} ({crew} crew, {sit}{(air != null ? ", " + air : string.Empty)})");
                }
                if (craft.Count == 0) return;

                double difference;
                if (isWarping) difference = warping;
                else if (client.Subspace >= 0 && WarpContext.Subspaces.TryGetValue(client.Subspace, out var subspace)) difference = subspace.Time;
                else
                {
                    LunaLog.Warning($"Rejoin time: {player} left with {string.Join(", ", craft)} in flight, but its time is not known (subspace {client.Subspace}): its next join goes to the newest time");
                    return;
                }

                var left = new Left { Ut = ServerClock + difference, Craft = string.Join(", ", craft), At = DateTime.UtcNow };
                LeftAt[player] = left;
                LunaLog.Normal($"Rejoin time: {player} left with {left.Craft} in flight at UT {Fmt(left.Ut)}: its next join starts at that time");
                WarpTurnSystem.Log("rejoin", player, "left with " + left.Craft + " in flight at UT " + Fmt(left.Ut) + ": its next join starts there");
            }
            catch (Exception e)
            {
                LunaLog.Error($"Rejoin time: noting {client?.PlayerName}'s leave failed: {e.Message}");
            }
        }

        /// <summary>
        /// At a join (the subspace list, under the subspace lock): a subspace at the time this player left at, made now, or
        /// int.MinValue for none (it left nothing in flight, or that time is not behind the newest).
        /// </summary>
        public static int RejoinSubspace(ClientStructure client)
        {
            try
            {
                if (!Active || client == null || !LeftAt.TryRemove(client.PlayerName, out var left)) return int.MinValue;
                var difference = left.Ut - ServerClock;
                var latest = WarpContext.Subspaces.Values.Select(s => s.Time).DefaultIfEmpty(0).Max();
                if (difference > latest - 1)
                {
                    LunaLog.Normal($"Rejoin time: {client.PlayerName} left at UT {Fmt(left.Ut)}, not behind the newest time: it joins at the newest time");
                    return int.MinValue;
                }

                var id = WarpContext.NextSubspaceId;
                WarpContext.Subspaces.TryAdd(id, new Subspace(id, difference, client.PlayerName));
                WarpContext.NextSubspaceId++;

                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<WarpNewSubspaceMsgData>();
                msgData.ServerTimeDifference = difference;
                msgData.PlayerCreator = client.PlayerName;
                msgData.SubspaceKey = id;
                MessageQueuer.RelayMessage<WarpSrvMsg>(client, msgData);

                LunaLog.Normal($"Rejoin time: {client.PlayerName} rejoins at UT {Fmt(left.Ut)} (subspace {id}, {Fmt(latest - difference)} s behind the newest time), " +
                               $"where it left {left.Craft} in flight {Fmt((DateTime.UtcNow - left.At).TotalSeconds)} s ago");
                WarpTurnSystem.Log("rejoin", client.PlayerName, "rejoins at UT " + Fmt(left.Ut) + " (subspace " + id + "), where it left " + left.Craft + " in flight");
                return id;
            }
            catch (Exception e)
            {
                LunaLog.Error($"Rejoin time: {client?.PlayerName}'s rejoin subspace failed: {e.Message}");
                return int.MinValue;
            }
        }

        // FORK: R4-235 (r4) test fix -- the stock bodies with air, by their index (the stored orbit's REF): name, radius and top of
        // the air in metres (a server does not load KSP's bodies; other bodies are not judged)
        private static readonly Dictionary<int, Tuple<string, double, double>> StockAir = new Dictionary<int, Tuple<string, double, double>>
        {
            { 1, Tuple.Create("Kerbin", 600000d, 70000d) },
            { 5, Tuple.Create("Eve", 700000d, 90000d) },
            { 6, Tuple.Create("Duna", 320000d, 50000d) },
            { 8, Tuple.Create("Jool", 6000000d, 200000d) },
            { 9, Tuple.Create("Laythe", 500000d, 50000d) },
        };

        /// <summary>FORK: R4-235 (r4) test fix -- "periapsis in Kerbin's air (45 km)" when the stored closed orbit's periapsis lies inside
        /// a stock body's air, else null.</summary>
        private static string PeriapsisInAir(Vessel.Classes.Vessel vessel)
        {
            try
            {
                if (!int.TryParse(vessel.Orbit.GetSingle("REF")?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var index) ||
                    !StockAir.TryGetValue(index, out var body)) return null;
                if (!double.TryParse(vessel.Orbit.GetSingle("SMA")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var sma) ||
                    !double.TryParse(vessel.Orbit.GetSingle("ECC")?.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var ecc)) return null;
                if (ecc >= 1 || sma <= 0) return null;
                var pe = sma * (1 - ecc) - body.Item2;
                return pe < body.Item3 ? $"periapsis in {body.Item1}'s air ({pe / 1000:0.0} km)" : null;
            }
            catch (Exception) { return null; }
        }

        private static string Fmt(double v) => v.ToString("0.0", CultureInfo.InvariantCulture);
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-13 - R4-235: a player who left while flying a crewed craft through the air
//   rejoins at the time it left. A crewed capsule was suborbital 164,859 s behind the
//   newest time; had its game ended, the join would have gone to the newest time and the
//   capsule been carried along its path on rails. A new file: NoteLeave (at a disconnect,
//   before the locks are released: a crewed craft under this player's control lock that
//   the server's store has FLYING or SUB_ORBITAL, and the game time then, a warping game's
//   from its last warping-time report) and RejoinSubspace (at the next join, a subspace at
//   that time, told to the others; the subspace list lists the player in it). In memory
//   only; the forced sync then waits for the client's safe moment.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - R4-235 test fix: a crewed craft in a closed orbit whose periapsis lies inside a
//   stock body's air (ORBITING, from the stored orbit's REF, SMA and ECC: Kerbin, Eve, Duna,
//   Jool, Laythe) counts too; a planned test with a crewed craft at 45 x 124 km found it.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
