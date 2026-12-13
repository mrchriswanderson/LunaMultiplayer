# Fork changes

What this fork adds to [LunaMultiplayer](https://github.com/LunaMultiplayer/LunaMultiplayer) 0.30.0, by release. The fork's version is upstream's plus the release, for example `0.30.0r3-pre`; LMP's window shows the build.

## r4 (in work)

- A kerbal going out on EVA or boarding a craft is sent once, as aboard, after the craft.
- Chat: the sender's name in their colour, made light enough to read, and the message in the window's own colour.
- A physics trace in the game's log around EVA, boarding, craft switches and sudden jumps (setting `PhysicsTraceEnabled`), and every change of a craft's immortal state logged with its reason.
- Leaving a server: the server logs the reason the game gave, not "Disconnected".
- A kerbal's lock is released once at a recovery, and the server says "already free" (not "failed to release") for a lock nobody holds.
- No "Skipping ProtoPart resource write" warnings in the other games just after a craft rolls out.
- Records (distance, altitude, speed, depth) are shared at most every 30 s while they rise, a milestone sent again unchanged is not sent, and a game no longer sets its funds, science or reputation to the same value at each one.
- A contract change received from another game (accepted, completed ...) no longer pays its advance, reward or penalty in this game only to take it back: the game that made the change pays it and shares the totals.
- An offer that ends unaccepted (its time is up, or it no longer applies, such as an exploration offer once its world first is done) leaves every game's list and the server's, not only the list of the game holding the contracts.
- With a master set, the asteroid and comet lock is the master's while it is connected, like the contract lock: a game that took it while the master was away gives it back when the master joins.
- Crew respawn set by the server (`CrewRespawnSeconds` in GameplaySettings, any difficulty: -1 never, N seconds, empty the difficulty's own rule): every game follows it, the server keeps each lost kerbal's return time, refuses a game that brings one back early and returns it itself on time; LMP's window lists each lost kerbal.
- The server holds a kerbal's lock: another game's ordinary request for it is refused (a forced one still takes it).
- A contract finished in another game keeps its goals' states in every game and on the server (a completed contract no longer shows its goals Incomplete).
- At the join the server checks the game's fork release: `MinimumGameRelease` (GeneralSettings, empty: any) refuses an older game with both versions in the reason; a game on another release or build joins with a warning in LMP's window, on screen and in the server's log, and the server logs each game's build.
- The version where people look for it: LMP's main window shows the fork's version (`0.30.0r4-pre`) in its title and this game's build under the status; servers send their fork version when they register, and the server lists (in the game, after each name, and the master server's web page) show it.
- Experimental parts (a part lent for a part-test contract): the server no longer writes a `dummyPart` placeholder when the list empties (every joining career game failed to load its R&D data and lost the parts lent after it), a joining game leaves out entries it cannot load (a part it lacks), and a part message that fails in a game is logged instead of disconnecting that game.
- Science shared by another game reaches this game's archive after a scene change too: received results went into the science list of the first scene loaded on the server, which the game no longer used, and showed up only after a rejoin (a revert could also bring that old list back). Leaving a server no longer clears the science list in the game's memory.
- A game joining a career server no longer fails or completes contracts before it has loaded every craft the server sent: a contract about one craft ("Be in command of ...", as in a satellite contract) failed, with its penalty for everyone, because that craft arrived a moment after the contracts. The game's log says when the hold starts and ends and what it held. A craft goal about to fail while its craft is there is linked to the craft again instead.
- A contract goal met in one game now counts in every game and on the server: before, only the whole contract's end was shared, so a goal met by a player without the contract lock (a survey point, for example) stayed open everywhere else and opened again in that player's game at the next join or reload, and meeting it again paid its reward again. Only goals the game itself treats as done for good are shared; goals it checks again and again (a satellite contract's orbit, parts and "maintain stability") must still hold together in one game. A game never reopens a shared goal, and the server never stores one as open again.
- A contract another player accepts while you are flying now counts what you do in that flight: a survey reading taken at one of its points counted only after your next scene change.
- A contract that wants a new craft (a satellite contract's "new vessel" goal) now counts a craft launched after a rejoin or in another player's game: the game's launch counter started at 1 again at every join and each game counted on its own, so a new craft could carry a lower launch number than the one the contract stored when it was accepted, and its goal never completed. Each game now keeps its counter above every launch number it knows of (its crafts' parts and its contracts), and its log says when it raises it.
- A forced catch-up of the clock (the master game's forced sync) no longer lands while your craft is changing sphere of influence: the game moves a craft across at most one orbit patch per frame, so a jump past a sphere change (a Mun encounter on a transfer, for example) could leave the craft in a Mun orbit it never flew. The catch-up now waits while the craft's orbit leaves its sphere before the jump would end, on any open orbit, and for 15 s after the craft has changed sphere.
- Another game's parachutes and building upgrades are shown as they are: a craft another player flies opens its chutes in your game when it opens them there, and a building upgraded in another game keeps its level in yours even when its buildings are not loaded.
- Go to a player's craft: a button in LMP's player list takes you to the craft another player flies, and back. A full player leaves its craft only when the game itself would allow the switch; a spectator always may.
- A kerbal whose first name is part of another kerbal's name (Bob and Bobuki) is no longer left out of a game that joins: kerbals are loaded shorter first names first, and a kerbal the game's roster refuses is logged instead of lost without a word.
- A spectator warps along with the player it watches: while the pilot of the craft it watches warps on rails, the spectator's game warps at the pilot's rate (catching up its lag), and when the pilot stops it joins the pilot's time. Nothing goes to the server for it.
- No clock jump while your craft flies or is under power: a forced catch-up waits until it is safe. Switching craft is no longer taken for entering a new sphere of influence.
- Warp turns (a server in Subspace warp mode with `MasterPlayerName` set in WarpSettings, or with `MinimumWarpProtocol` 41 in GeneralSettings): one player warps at a time, in turns of 5 minutes of real time, with a queue. `/warp turn` asks for the turn, `/warp done` ends it or leaves the queue, `/warp` says your turn or place, `/queue` lists the queue, `/time` your time against the newest, `/warplog [n]` the last lines of the server's warp log (`Universe/WarpLog.txt`). A turn ends after 3 minutes without a warp; a turn whose time is up gives way at once to the next player who warps or asks. The server enforces the turn: time gained out of turn is refused.
- Flight holds: while your craft is in the air, will reach air within 10 minutes, is landing on a world without air (from the de-orbit burn to touchdown), or has an engine pushing, every other player's warp waits; your own warp is still allowed. A hold ends 5 s after its reason has gone; a destroyed craft holds nothing. The turn's clock stands still meanwhile, and the chat says who holds the warp and why.
- Shared alarms: `/alarm <UT or +seconds> <name>` sets an alarm for everyone (the same name again moves yours), `/alarms` lists them, `/alarm off <id, name or all>` removes your own (the console removes any). Every warp, its owner's too and the time keeper's skip, steps down and stops 60 s of game time before an alarm, and none starts inside those 60 s. Alarms are kept in `Universe/Alarms.txt` and dropped 10 minutes after they have passed.
- Pause a warp under way: `/warp pause [reason]` stops it for everyone, the warper too, without blocking warps for long as a `/stay` window does; the warper keeps its turn and the turn's clock stands still. It ends at `/warp go` from the one who paused (or the console, or the time keeper), or by itself after 5 minutes. One pause per player per minute; never a spectator. The console has `/warp pause` and `/warp go` too.
- Checkpoints in a long warp: while another player or a spectator is online, a warp under way stops after an hour of real time or 30 Kerbin days of game time (`WarpCheckpointMinutes` and `WarpCheckpointGameDays` in WarpSettings; 0 turns either off), whichever comes first. Every game behind then moves forward to the warper's time (a short pause by the server, 5 to 30 seconds, with a chat line and a warp-log line), and the warper may warp on; an AI Bridge program goes on with its own warp by itself, and a player's warp goes on by itself at the rate it had (also after a `/warp pause`). A game that goes past a checkpoint without stopping gains no more game time than the limit plus a slack for the checkpoint's own delay (`WarpCheckpointSlackSeconds`, default 500000: 5 seconds at 100,000x); the server holds its new time there and writes a warp-log line. Time gained while nobody else is online is never refused.
- A strategy that ends is taken out of the server's scenario, so it does not come back when a game joins.

## r3 (pre-release, 2026-12-08)

- Co-op career: contracts, science, funds and reputation shared by every game on the server, with a master game that holds the career's locks.
- The spectator role: a player who watches and changes nothing.

## r2 (2026-12-06)

- Kerbal status kept right across joins.
- Manoeuvre nodes sync again.
- One player id per game, not per machine, so two games on one computer are told apart.
- The server's universe as a query point.
- The incident hold.
- The time keeper's warp request, and the warp gate (no-warp windows, one warp at a time).

## r1 (2026-12-06)

- Docking to a vessel another player flies; a docked shielded docking port kept at every unpack; an undocked craft docked again.
- lmp-runner, a runner for the server, with images on a supported Alpine and on Ubuntu, and `allow-part` for a part the server should accept.
- The debris sweep can keep what is still in space, and cap it.
- The web page's AutoNuke setting shown correctly.
- No call home from the server unless its settings ask for it.
- A master game keeps the time: forced sync, one warp at a time, and craft around a warp.
- Which server and which build, shown in LMP's window.
- Our own master server for the server list, configurable with `CustomMasterServer`.
- The fork's releases (r1, r2 ...) in the version.
