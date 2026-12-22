using LmpCommon.Message.Data.Kerbal;
using LmpCommon.Message.Server;
using Server.Client;
using Server.Context;
using Server.Log;
using Server.Properties;
using Server.Server;
using System.IO;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace Server.System
{
    public class KerbalSystem
    {
        public static readonly string KerbalsPath = Path.Combine(ServerContext.UniverseDirectory, "Kerbals");

        public static void GenerateDefaultKerbals()
        {
            FileHandler.CreateFile(Path.Combine(KerbalsPath, "Jebediah Kerman.txt"), Resources.Jebediah_Kerman);
            FileHandler.CreateFile(Path.Combine(KerbalsPath, "Bill Kerman.txt"), Resources.Bill_Kerman);
            FileHandler.CreateFile(Path.Combine(KerbalsPath, "Bob Kerman.txt"), Resources.Bob_Kerman);
            FileHandler.CreateFile(Path.Combine(KerbalsPath, "Valentina Kerman.txt"), Resources.Valentina_Kerman);
        }

        public static void HandleKerbalProto(ClientStructure client, KerbalProtoMsgData data)
        {
            // FORK: R4-341 (r4) -- the kerbal's name becomes its file's name: a plain file name only
            if (!Utilities.PlainFileName.Is(data.Kerbal.KerbalName))
            {
                LunaLog.Warning($"A kerbal from {client.PlayerName} refused: its name is not a plain file name");
                return;
            }

            // FORK: lmp-cs21 (c) -- refuse "Missing" for a kerbal a stored craft lists aboard: it is KSP's roster
            // check in a joining game, run before that game loaded the craft (lmp-F10). The sender gets the stored
            // kerbal back; a real loss (the craft removed just after) is accepted on a second look 2 s later
            // (see the Fork Change Notes at the end of this file)
            if (RefuseFalseMissing(client, data)) return;
            RefusedMissing.TryRemove(data.Kerbal.KerbalName, out _);  // FORK: lmp-cs21 (c2) -- a newer record replaces a refused Missing

            // FORK: R4-43 (r4) -- with CrewRespawnSeconds set, a lost kerbal's state and return time are the server's, and a
            // kerbal brought back too early is refused (CrewRespawnSystem)
            if (CrewRespawnSystem.HandleKerbal(client, data)) return;

            // FORK: lmp-cs21 (e) -- the status in the log, to follow a kerbal through EVA swaps (R4-16)
            LunaLog.Debug($"Saving kerbal {data.Kerbal.KerbalName} ({ReadState(data.Kerbal.KerbalData, Math.Min(data.Kerbal.NumBytes, data.Kerbal.KerbalData.Length))}) from {client.PlayerName}");

            var path = Path.Combine(KerbalsPath, $"{data.Kerbal.KerbalName}.txt");
            FileHandler.WriteToFile(path, data.Kerbal.KerbalData, data.Kerbal.NumBytes);

            MessageQueuer.RelayMessage<KerbalSrvMsg>(client, data);
        }

        /// <summary>
        /// FORK: lmp-cs21 (c) -- true (and the message dropped) when the kerbal is sent as Missing while a stored
        /// craft lists it aboard
        /// </summary>
        private static bool RefuseFalseMissing(ClientStructure client, KerbalProtoMsgData data)
        {
            var name = data.Kerbal.KerbalName;
            var numBytes = Math.Min(data.Kerbal.NumBytes, data.Kerbal.KerbalData.Length);
            if (!IsMissing(data.Kerbal.KerbalData, numBytes) || !IsAboardStoredVessel(name, out var vesselName)) return false;

            LunaLog.Normal($"Refused kerbal {name} as Missing from {client.PlayerName}: aboard {vesselName}; sent the stored kerbal back (lmp-cs21)");
            SendStoredKerbal(client, name);

            var copy = new byte[numBytes];
            Array.Copy(data.Kerbal.KerbalData, copy, numBytes);

            // FORK: lmp-cs21 (c2) -- keep the refused Missing for RefusedMissingKeep: it is accepted at the first look
            // (2 s, and each time a stored craft is removed) that finds no stored craft listing the kerbal; a removal
            // can arrive more than 2 s after its crew's update (a recovery's removal came 11 s later, 2026-12-06)
            RefusedMissing[name] = new RefusedKerbal { Data = copy, Player = client.PlayerName, Refused = DateTime.UtcNow };
            _ = Task.Delay(2000).ContinueWith(task => LookAgain(name), TaskScheduler.Default);
            _ = Task.Delay(RefusedMissingKeep + TimeSpan.FromSeconds(1)).ContinueWith(task => LookAgain(name), TaskScheduler.Default);
            return true;
        }

        /// <summary>
        /// FORK: lmp-cs21 (c2) -- a Missing refused by RefuseFalseMissing, kept for a later look
        /// </summary>
        private class RefusedKerbal
        {
            public byte[] Data;
            public string Player;
            public DateTime Refused;
        }

        private static readonly ConcurrentDictionary<string, RefusedKerbal> RefusedMissing = new ConcurrentDictionary<string, RefusedKerbal>();
        private static readonly TimeSpan RefusedMissingKeep = TimeSpan.FromSeconds(30);

        /// <summary>
        /// FORK: lmp-cs21 (c2) -- look again at every refused Missing (VesselStoreSystem.RemoveVessel calls it)
        /// </summary>
        public static void LookAgainAtRefusedMissing()
        {
            foreach (var name in RefusedMissing.Keys) LookAgain(name);
        }

        /// <summary>
        /// FORK: lmp-cs21 (c2) -- accept a refused Missing once no stored craft lists the kerbal; drop it when too old
        /// </summary>
        private static void LookAgain(string name)
        {
            try
            {
                if (!RefusedMissing.TryGetValue(name, out var refused)) return;
                if (DateTime.UtcNow - refused.Refused > RefusedMissingKeep)
                {
                    if (RefusedMissing.TryRemove(name, out _))
                        LunaLog.Normal($"Kerbal {name} from {refused.Player}: still aboard a stored craft after {RefusedMissingKeep.TotalSeconds:0} s; the refused Missing dropped (lmp-cs21)");
                    return;
                }
                if (IsAboardStoredVessel(name, out _)) return;
                if (!RefusedMissing.TryRemove(name, out refused)) return;

                LunaLog.Normal($"Kerbal {name} from {refused.Player}: no stored craft lists it any more; Missing accepted (lmp-cs21)");
                refused.Data = CrewRespawnSystem.AcceptedLoss(name, refused.Data);  // FORK: R4-43 (r4) -- the server's return time (or Dead under -1)
                FileHandler.WriteToFile(Path.Combine(KerbalsPath, $"{name}.txt"), refused.Data, refused.Data.Length);
                var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<KerbalProtoMsgData>();
                msgData.Kerbal.KerbalName = name;
                msgData.Kerbal.KerbalData = refused.Data;
                msgData.Kerbal.NumBytes = refused.Data.Length;
                MessageQueuer.SendToAllClients<KerbalSrvMsg>(msgData);
            }
            catch (Exception e)
            {
                LunaLog.Error($"Second look at kerbal {name} failed: {e}");
            }
        }

        /// <summary>
        /// FORK: lmp-cs21 (c) -- the kerbal's text has "state = Missing"
        /// </summary>
        /// <summary>
        /// FORK: lmp-cs21 (e) -- the kerbal record's status ("state = ..."), for the log
        /// </summary>
        private static string ReadState(byte[] kerbalData, int numBytes)
        {
            try
            {
                var text = Encoding.UTF8.GetString(kerbalData, 0, numBytes);
                var line = text.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith("state = "));
                return line != null ? line.Substring("state = ".Length) : "state unknown";
            }
            catch (Exception)
            {
                return "state unknown";
            }
        }

        private static bool IsMissing(byte[] kerbalData, int numBytes)
        {
            var text = Encoding.UTF8.GetString(kerbalData, 0, numBytes);
            return text.Split('\n').Any(l => l.Trim() == "state = Missing");
        }

        /// <summary>
        /// FORK: lmp-cs21 (c) -- a stored craft lists the kerbal aboard (a part's "crew = name")
        /// </summary>
        internal static bool IsAboardStoredVessel(string kerbalName, out string vesselName)  // FORK: R4-43 (r4) -- internal: CrewRespawnSystem
        {
            vesselName = null;
            try
            {
                foreach (var keyVal in VesselStoreSystem.CurrentVessels)
                {
                    foreach (var part in keyVal.Value.Parts.GetAllValues())
                    {
                        if (part.Fields.GetAll().Any(f => f.Key == "crew" && f.Value == kerbalName))
                        {
                            vesselName = $"{keyVal.Value.Fields.GetSingle("name")?.Value} ({keyVal.Key})";
                            return true;
                        }
                    }
                }
            }
            catch (Exception e)
            {
                LunaLog.Error($"Could not check the stored craft for kerbal {kerbalName}: {e.Message}");
            }
            return false;
        }

        /// <summary>
        /// FORK: lmp-cs21 (c) -- send one stored kerbal to one game (puts a refused sender right)
        /// </summary>
        internal static void SendStoredKerbal(ClientStructure client, string kerbalName)  // FORK: R4-43 (r4) -- internal: CrewRespawnSystem
        {
            var path = Path.Combine(KerbalsPath, $"{kerbalName}.txt");
            if (!FileHandler.FileExists(path)) return;

            var kerbalData = FileHandler.ReadFile(path);
            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<KerbalProtoMsgData>();
            msgData.Kerbal.KerbalName = kerbalName;
            msgData.Kerbal.KerbalData = kerbalData;
            msgData.Kerbal.NumBytes = kerbalData.Length;
            MessageQueuer.SendToClient<KerbalSrvMsg>(client, msgData);
        }

        public static void HandleKerbalsRequest(ClientStructure client)
        {
            var kerbalFiles = FileHandler.GetFilesInPath(KerbalsPath);
            var kerbalsData = kerbalFiles.Select(k =>
            {
                var kerbalData = FileHandler.ReadFile(k);
                return new KerbalInfo
                {
                    KerbalData = kerbalData,
                    NumBytes = kerbalData.Length,
                    KerbalName = Path.GetFileNameWithoutExtension(k)
                };
            });
            LunaLog.Debug($"Sending {client.PlayerName} {kerbalFiles.Length} kerbals...");

            var msgData = ServerContext.ServerMessageFactory.CreateNewMessageData<KerbalReplyMsgData>();
            msgData.Kerbals = kerbalsData.ToArray();
            msgData.KerbalsCount = msgData.Kerbals.Length;

            MessageQueuer.SendToClient<KerbalSrvMsg>(client, msgData);
        }

        public static void HandleKerbalRemove(ClientStructure client, KerbalRemoveMsgData message)
        {
            var kerbalToRemove = message.KerbalName;
            // FORK: R4-341 (r4) -- a plain file name only
            if (!Utilities.PlainFileName.Is(kerbalToRemove))
            {
                LunaLog.Warning($"A kerbal removal from {client.PlayerName} refused: the name is not a plain file name");
                return;
            }

            LunaLog.Debug($"Removing kerbal {kerbalToRemove} from {client.PlayerName}");
            FileHandler.FileDelete(Path.Combine(KerbalsPath, $"{kerbalToRemove}.txt"));

            MessageQueuer.RelayMessage<KerbalSrvMsg>(client, message);
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-06 - lmp-cs21: kerbal status kept right across joins (lmp-F10, K1).
//   Change set lmp-cs21
//   lmp-F10: a joining game's roster check sends every crewed kerbal as Missing before it
//   has loaded the server's craft; the server stored it (Valentina Kerman, KSP Co-op,
//   2026-12-06 09:07). (c) HandleKerbalProto refuses Missing for a kerbal a stored craft
//   lists aboard (RefuseFalseMissing), sends the sender the stored kerbal, and looks again
//   2 s later: if no stored craft lists it any more (the craft's removal arrived after the
//   kerbal, as at a termination or a crash), the Missing is stored and sent to every game.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs21: kerbal status kept right across joins (lmp-F10, K1).
//   Change set lmp-cs21
//   (c2) A refused Missing is kept 30 s and accepted at the first look that finds no
//   stored craft listing the kerbal: at 2 s and at each stored craft's removal
//   (LookAgainAtRefusedMissing, called by VesselStoreSystem.RemoveVessel); a newer record
//   for the kerbal replaces it. Seen in a test: a recovery's removal came 11 s after
//   its crew's update (2026-12-06 11:34), past the fixed 2 s look.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-08 - lmp-cs21 (e): EVA swaps send the kerbal once (R4-16, r4).
//   Change set lmp-cs21
//   The kerbal's status in the "Saving kerbal" log line (ReadState).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-08 - R4-43 (r4): crew respawn decided by the server.
//   With GameplaySettings CrewRespawnSeconds set, HandleKerbalProto hands each record to
//   CrewRespawnSystem first: a loss (Missing or Dead) is stored with the server's state and
//   return time and sent to every game; an Available or Assigned for a kerbal the server
//   holds lost (missing before its return time, or dead under -1) is refused and the
//   stored kerbal sent back. A Missing accepted at lmp-cs21's second look gets the
//   server's return time too. IsAboardStoredVessel and SendStoredKerbal are internal for
//   it. Empty: nothing changes.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-15 - R4-341 (r4): a kerbal (or a kerbal's removal) whose name is not a plain file name
//   (Utilities.PlainFileName) is refused: the name becomes the file's name.
//-------------------------------------------------------------------------------------/
