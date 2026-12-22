using Server.System;
using Server.Command.Command;
using Server.Context;
using Server.Log;
using System;
using System.Collections.Concurrent;
using System.Threading;
using System.Threading.Tasks;

namespace Server.Command
{
    public class CommandHandler
    {
        static CommandHandler() => RegisterCommands();

        public static readonly ConcurrentDictionary<string, CommandDefinition> Commands =
            new ConcurrentDictionary<string, CommandDefinition>();

        private static void RegisterCommands()
        {
            //Register the server Commands
            RegisterCommand("ban", new BanPlayerCommand().Execute, "Bans someone from the server");
            RegisterCommand("changesettings", new ChangeSettingsCommand().Execute, "Changes the server settings");
            RegisterCommand("cleancontracts", new CleanContractsCommand().Execute, "Moves finished contracts from CONTRACTS to CONTRACTS_FINISHED, freeing offered-contract slots");
            RegisterCommand("clearvessels", new ClearVesselsCommand().Execute, "Clears ALL SPECIFIED vessels from universe");
            RegisterCommand("connectionstats", new ConnectionStatsCommand().Execute, "Displays network traffic usage");
            RegisterCommand("countclients", new CountClientsCommand().Execute, "Counts connected clients");
            // FORK: lmp-cs09 -- the help names list, keep, unkeep and an id, and the settings
            //   (see the Fork Change Notes at the end of this file)
            RegisterCommand("dekessler", new DekesslerCommand().Execute, "Clears out debris from the server (DekesslerMode, MaxDebris and DebrisNearKm in GeneralSettings say which). Usage: /dekessler [list | keep <id> | unkeep <id> | <vessel id>]");
            RegisterCommand("help", new DisplayHelpCommand().Execute, "Displays this help");
            RegisterCommand("universe", new UniverseCommand().Execute, "Prints the server's record of the universe as JSON. Usage: /universe [subspaces,players,vessels,kerbals,locks]"); // FORK: lmp-cs24
            RegisterCommand("hold", new HoldCommand().Execute, "The incident hold: every game's AI Bridge refuses changing commands while it is on. Usage: /hold [reason | off]"); // FORK: lmp-cs25
            RegisterCommand("stay", new StayCommand().Execute, "No-warp windows: nobody warps while one is open. Usage: /stay | /stay <minutes> [reason] | /stay open [reason] | /stay <minutes> for <player> [reason] | /stay off [player|all]"); // FORK: lmp-cs27
            // FORK: lmp-cs41 (28) -- phase 2: shared alarms at the console (removes any player's)
            RegisterCommand("alarm", a => { LunaLog.Normal(WarpAlarmSystem.Command("server console", a, true)); return true; }, "Shared alarms: every warp stops 60 s before one. Usage: /alarm | /alarm <UT or +seconds> <name> | /alarm off <id|name|all>");
            RegisterCommand("warp", new WarpCommand().Execute, "The time keeper's warp request: its AI Bridge (the master by default) warps the universe ahead; the others sync. Usage: /warp <seconds> [reason] | /warp ut <UT> [reason] | /warp off | /warp keeper <player> | /warp pause [reason] | /warp go | /warp"); // FORK: lmp-cs26, lmp-cs41 (33)
            // FORK: lmp-cs41 (14) -- the warp turn and its queue, the time, the warp log (players type the same in LMP's chat)
            RegisterCommand("queue", new QueueCommand().Execute, "The warp turn and its queue (players: /queue in LMP's chat). Usage: /queue");
            RegisterCommand("time", new TimeCommand().Execute, "The newest time, the warp gate, the warp turn and its queue (players: /time in LMP's chat). Usage: /time");
            RegisterCommand("warplog", new WarpLogCommand().Execute, "The warp log's last lines (Universe/WarpLog.txt: turns, queue, warps, clamps, windows, the hold, the time keeper). Usage: /warplog [n] (default 10, at most 50)");
            RegisterCommand("master", new MasterCommand().Execute, "Keeps the master (WarpSettings MasterPlayerName) out for a test: its join is refused while held. Usage: /master | /master hold | /master hold off"); // FORK: lmp-cs15 (11)
            RegisterCommand("kick", new KickCommand().Execute, "Kicks a player from the server");
            RegisterCommand("listclients", new ListClientsCommand().Execute, "Lists connected clients");
            RegisterCommand("listlocks", new ListLocksCommand().Execute, "Lists current locks");
            RegisterCommand("nukeksc", new NukeCommand().Execute, "Clears ALL vessels from KSC and the runway");
            RegisterCommand("setfunds", new SetFundsCommand().Execute, "Set funds value");
            RegisterCommand("setscience", new SetScienceCommand().Execute, "Set science value");
            RegisterCommand("restartserver", new RestartServerCommand().Execute, "Restarts the server");
            RegisterCommand("say", new SayCommand().Execute, "Broadcasts a message to clients");
            RegisterCommand("vessel", new VesselCommand().Execute, "Vessel related commands. Usage: /vessel info [name/guid]");
            RegisterCommand("backup", new BackupCommand().Execute, "Backup related commands. Usage: /backup [now]");
        }

        /// <summary>
        /// We receive the console inputs with a pipe
        /// </summary>
        public static async Task ThreadMainAsync()
        {
            try
            {
                while (ServerContext.ServerRunning)
                {
                    var input = Console.ReadLine();
                    if (input == null)
                    {
                        LunaLog.Normal("End of stdin, stopping command listener");
                        break;
                    }
                    if (!string.IsNullOrEmpty(input))
                    {
                        LunaLog.Normal($"Command input: {input}");
                        if (!string.IsNullOrEmpty(input))
                        {
                            if (input.StartsWith("/"))
                            {
                                HandleServerInput(input.Substring(1));
                            }
                            else
                            {
                                Commands["say"].Func(input);
                            }
                        }
                    }

                    //We only accept a command once every 500ms
                    await Task.Delay(500);
                }
            }
            catch (Exception e)
            {
                if (ServerContext.ServerRunning && !(e is ThreadAbortException))
                {
                    LunaLog.Fatal($"Error in command handler thread, Exception: {e}");
                    throw;
                }
            }
        }

        public static void HandleServerInput(string input)
        {
            var commandPart = input;
            var argumentPart = "";
            if (commandPart.Contains(" "))
            {
                if (commandPart.Length > commandPart.IndexOf(' ') + 1)
                    argumentPart = commandPart.Substring(commandPart.IndexOf(' ') + 1);
                commandPart = commandPart.Substring(0, commandPart.IndexOf(' '));
            }
            if (commandPart.Length > 0)
                if (Commands.ContainsKey(commandPart))
                    try
                    {
                        Commands[commandPart].Func(argumentPart);
                    }
                    catch (Exception e)
                    {
                        LunaLog.Error($"Error handling server command {commandPart}, Exception {e}");
                    }
                else
                    LunaLog.Normal($"Unknown server command: {commandPart}");
        }

        private static void RegisterCommand(string command, Func<string, bool> func, string description)
        {
            var cmd = new CommandDefinition(command, func, description);
            if (!Commands.ContainsKey(command))
                Commands.TryAdd(command, cmd);
        }
    }
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - lmp-cs09: /dekessler can keep the debris that is still in space. The
//              full entry is at the end of Server/Command/Command/DekesslerCommand.cs.
//              This file's part:
//   Change set lmp-cs09
//   /help's line for dekessler names "list", "keep", "unkeep", a vessel id and the
//   settings DekesslerMode, MaxDebris and DebrisNearKm.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs24: the server's universe as a query point.
//   Change set lmp-cs24
//   "universe" prints the server's record, as a game's query gets it.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs24: the server's universe as a query point.
//   Change set lmp-cs25
//   (1) the "hold" command registered (console only; r2 plan A13).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-06 - lmp-cs27: the warp gate.
//   Change set lmp-cs27
//   "stay" registered (StayCommand).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-12 - lmp-cs41 (phase 1): warp turns and the queue.
//   Change set lmp-cs41
//   (14) "queue", "time" and "warplog" registered (QueueCommand, TimeCommand,
//   WarpLogCommand): the texts a player gets from /queue, /time and /warplog in the chat.
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
// 2026-12-13 - lmp-cs41 (phase 2): the console's /alarm (removes any player's alarm).
//   Change set lmp-cs41 (28).
//   By: Claude Opus 5.5 (AI agent), for the fork's owner.
//-------------------------------------------------------------------------------------/
