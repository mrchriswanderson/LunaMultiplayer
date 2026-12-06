---
name: lmp-cs16-master-time-authority
description: Change set lmp-cs16 -- the Main Server (the headless KSP client "Master") as the authority over time and cleanup -- the master always at the newest time, the server forcing lagging players forward, one warp at a time granted by the master and everyone moved with it, a schedule of future events so nobody waits on the pad, and the rules for creating, removing and touching craft around a warp; removals of craft nobody flies made only by the master and only when everyone is in step
metadata:
  status: draft
  owner: Chris
  written: 2026-12-06
---

# lmp-cs16 -- The master keeps time: forced sync, one warp at a time, and craft around a warp

**What this is.** A design for our LunaMultiplayer fork in which one client, the Main Server (the headless KSP joined
as "Master", the bridge fork's cs36), is the authority over **time** and **cleanup**. Upstream LMP treats every player
as a peer: each warps when it likes into a subspace of its own, syncs forward only when it chooses, and removes any
craft its own game sees destroyed, for everyone, at once. With AI players that act fast and literally, and with ten of
them, that gives timelines that disagree about which craft exist. This change set makes the timelines meet.

**What this is not.** Not physics on the server (the server still runs no KSP). Not the bridge's part (the bridge only
reports what LMP did: the bridge fork's cs41). Not the career referee (contracts, tech; M2 of the bridge fork's
lmp-master-ksp), though the cleanup duties here are the first piece of it.

| | |
| --- | --- |
| **Change set** | `lmp-cs16` |
| **Status** | `PHASE A CODED, NOT TESTED` (2026-12-06): forced sync (secs. 3 and 5) coded on branch `lmp-cs16-master-time` (from lmp-cs14), the solution built on Linux (0 errors), uncommitted; Chris: "the coding for the LMP ... so we can start testing that heavily". Phase B (one warp at a time, sec. 4, and the schedule, sec. 7) and phase C (removals, sec. 6) designed, not coded |
| **Touches (planned)** | Server: a master setting, a warp grant, held removals, forced sync, the schedule (`Server/System/WarpSystem*`, `VesselRemove*`, settings). Client: `LmpClient/Systems/Warp/` (forced sync applied when safe), `VesselRemoveSys/` (who may send a removal), messages in `LmpCommon` (new message types; the old ones left alone, as lmp-cs15) |
| **Related** | Bridge fork: cs36 (the headless master), cs38 (co-op career), cs41 (the bridge reporting forced syncs), lmp-master-ksp sec. 7 (the time token) and M2/M3; this fork: lmp-cs15 (career deltas) |

## 1. Why (Chris, 2026-12-05 and 06)

- "The removal can only happen when everybody's in sync ... After the services are completed, we should automatically
  sync everybody to the master."
- "Why do we allow clients to do removals when maybe only the Maestro should do any removal of it?"
- "The master should catch up as quickly as possible to all the clients, and all the clients should catch up as
  quickly as possible to the master, with the ultimate goal always being in sync with the master."
- "Most of the time, I think we want the LMP server to force all of the syncs and keep them in sync with the master
  server."
- "The goal is no warping of two clients at the same time ... One warp at a time and syncing it will make it much easier
  for us to create a series of continuities around what gets changed and rules of engagement for what gets changed.
  Remove, add, and delete are an important part of rectifying the syncing of the time."
- "We most likely will need to talk about how we can schedule things in the future and not warp everything to it ...
  Creating the windows where nothing really happens other than waiting on the launchpad should be something we rectify."

Seen on 2026-12-05 on KSP Co-op: Player2 warped on the pad (subspace 80), the others stayed behind (78); Player2's game,
ahead, removed D1 Lifter for everyone; the master sat 3,087 s behind until synced by hand.

## 2. What LMP does today (read in this fork)

| What | Today | File |
| --- | --- | --- |
| Warp | Any player warps at any time (`WarpMode.Subspace`, the only mode besides `None`); stopping makes a new subspace ahead | `LmpClient/Systems/Warp/WarpSystem.cs`, `LmpCommon/Enums/WarpMode.cs` |
| Sync | Only the player starts it (LMP window's Sync: `SyncToSubspace`); automatic only when spectating the controller (`WarpIfSpectatingToController`) or docking with a craft further ahead (`WarpIfSubspaceIsMoreAdvanced` in `VesselCoupleEvents`) | `WarpSystem.cs` |
| Server forcing a time | No message for it | -- |
| Removal | Any game sends one for a craft it sees destroyed, when it holds that craft's UnloadedUpdate lock or nobody does; also recovery, termination, revert, boarding, docking; applied to everyone at once | `VesselRemoveSys/VesselRemoveEvents.cs` |
| Safety bubble | 100 m around the launch sites: other players' craft inside it are not loaded into your physics; a warning when spawning there. Nothing to do with time | `SafetyBubbleSystem.cs`, `Harmony/Vessel_Load.cs` |

## 2.1 Phases

| Phase | What | State |
| --- | --- | --- |
| **A** | Forced sync: the server moves every lagging client to the newest subspace at its next safe moment; the master (always safe) is never behind. Bridge: cs41 phase A | Coded (sec. 10) |
| **B** | One warp at a time: warp requests queued and granted in order; quiet windows for precise events (sec. 4.1, the control tower); scheduled events with a lead time and an expiry; a structured flight start/end message. Bridge: cs41 phase B | Designed |
| **C** | Removals of craft nobody flies made only by the master, when everyone is in step; reports instead of removals | Designed |

## 3. The master

- The server knows which player is the master: `MasterPlayerName` in the server's settings (default empty: upstream's
  behaviour, nothing in this change set active). The master's client is the bridge fork's headless KSP.
- **The master is never behind**: whenever any subspace newer than its own appears, the master's LMP syncs to it at
  once (it never flies, so a jump is always safe for it; cs36 sec. 4.1).
- With the master offline, nothing is lost: removals wait (sec. 6), warps are not granted (sec. 4), players play in the
  present. A restart of the master is logged.

## 4. One warp at a time

1. **A player asks to warp** (LMP's warp key or the bridge's `ksp_warp`): the client sends a warp request (to UT, or by
   seconds) to the server instead of warping.
2. **The master grants it** when: no other warp is running; no other player is in an unsafe moment (sec. 5); the target
   is not past the next scheduled event of another player (sec. 7) unless that player agrees. Otherwise refused, with
   the reason and when to ask again.
3. **Everyone warps together**: the server tells every client "warp to UT X"; each LMP warps when safe (sec. 5), up to
   the grant's limit; the master warps first and is the reference. At the end everyone is in one subspace, the
   master's.
4. **Short local warps** (physics warp 2x to 4x while flying) stay local, as upstream, and are pulled together at the
   next forced sync.
5. While a warp runs, no other warp is granted, and no creation, removal or docking of other players' craft is
   accepted (sec. 6).

## 4.1 The control tower: warp-free windows for precise events (Chris, 2026-12-06)

Chris: "register when somebody is coming in for a landing, and we want to hold a time limit for no warps ... ask for a
moratorium around warp for ... events like landing that are precise ... like anything that would be requested for
landing and takeoff at an airport ... a realistic reason why a denial is happening."

A player (a human through LMP's window, an agent through the bridge) can **reserve a quiet window**: a span of time
in which no warp is granted to anyone and no forced sync moves that player. Warps and quiet windows share one queue
at the master, like a control tower giving out the runway.

| Kind | Asked by | Window | Examples |
| --- | --- | --- | --- |
| `landing` | The player landing | From the de-orbit burn (or the approach, for a plane) to wheels stopped, at most 30 min | Shuttle return to the runway, a Mun landing |
| `launch` | The player launching | From the clamps' release to a stable orbit, at most 20 min | Any ascent |
| `docking` | Either player of the pair | From the approach (within 2.3 km) to docked and still, at most 30 min | Flight 015's dock |
| `burn` | The flying player | The burn's lead to its end | A transfer burn |
| `warp` | Any player | A warp's span (phase B's grant) | "Warp 6 hours to the Mun transfer" |

**The rules.**

1. **Quiet windows may overlap each other**: two landings, or a landing and a docking, happen at once as in the game
   today (Chris: "Two landings can still happen as they would"). Each only forbids warping.
2. **A warp may not overlap any quiet window.** A warp request whose span would cross one is **held in the queue**,
   not refused outright, with the tower's reason and an estimate: "Warp held: Player2 is landing the Dynawing at the
   KSC runway (quiet until about 14 min from now). You are next."
3. **A granted or running warp holds off new quiet windows that would start inside it**: "Landing not cleared:
   Player1's warp to UT 455,000 is under way (ends in 40 s real time). Hold your de-orbit burn." The agent then knows
   not to start its landing, as a pilot told to hold.
4. **Windows end** at the event's end (the player says so, or the bridge sees it: wheels stopped, docked, engines off
   in orbit) or at their limit; a player that disconnects loses its windows at once. No window can stall the
   universe longer than its limit; the tower logs every overrun.
5. **The master's forced sync respects them**: a player inside its own quiet window is never moved (it is an unsafe
   moment, sec. 5); other players are moved as usual, since a window forbids warps, not syncs to the present.
6. Everything granted, held, refused and ended is one line in the server's log and an event to the asking player's
   bridge, with the plain reason ("realistic denials").

**Messages (planned, phase B).** Client to server: `QuietRequest` (kind, craft, place, expected start, expected
length), `QuietEnd`, `WarpRequest` (to UT or by seconds), `WarpCancel`. Server to client: `TowerReply` (cleared,
held with queue position and estimate, or refused with the reason), `TowerBoard` (the current windows and queue, for
LMP's window and the bridge). The master's client decides (it knows the craft's states); with the master offline the
server clears quiet windows itself and grants no warps.

**In the bridge (cs41 phase B).** `ksp_multiplayer tower` (request, end, board); the bridge's own programs ask for
the window themselves (`ksp_land`, `ksp_ascent`, `ksp_dock`, `ksp_execute_node` request one at start and end it at
the finish), so an agent need not remember, and a refusal stops the program before it starts, with the tower's
reason.

**Later, an air traffic controller.** The runway and the pads as resources too: one landing per runway at a time,
a launch held while a plane is on final, slots at the KSC, the Island airfield and a Mun base, a board showing who
is cleared for what. Chris: "maybe we need to create an app: an air traffic controller concept ... for now, let's
just write up how that rule will work". A design of its own when phase B has been flown.

## 5. Forced sync (Chris, form `linuxai01-1206-7f3d`)

- The master tells the server "everyone to time N" (after a warp, after a player warps locally, at every ENDED). The
  server sends each lagging client a **move forward** message.
- The client's LMP applies it **at once when safe**: at the Space Center, in the editors, in the tracking station,
  landed or splashed and still, in a stable orbit with engines off, or **on the pad or runway in the safety bubble**
  (pre-launch: the safest moment; the bubble needs no time rule of its own).
- **Not safe** (with Player1's review, 2026-12-06): any engine or RCS thruster firing; **any suborbital or escape
  path, at any height** (the coast to apoapsis at 40 to 70 km included); flying in an atmosphere; an orbit whose
  periapsis is inside the atmosphere or below the surface; another craft within 200 m and moving relative to this one,
  or within 2.3 km (physics range) closing faster than 0.2 m/s; a kerbal on EVA off the ground; time warp on; watching
  another player's craft; and any **veto from another mod** (the bridge: a flight plan, an autopilot program, an open
  throttle; cs41).
- **The 10 minutes, both halves** (Player1's reading of Chris's answer 4, to be confirmed): a *safe* moment the player
  wants to keep may be held off up to 10 minutes (phase B: a request to hold); an *unsafe* moment is **never** jumped,
  however long it lasts. Meanwhile (phase B) the master grants no warps and holds removals, and the player is told.
  Phase A has no hold: it moves at the first safe moment.
- Each forced sync: a screen message, a line in the client's log and the server's, and an event the bridge reports to
  the agent ("your clock was moved forward 312 s by the master", cs41).

## 6. Craft around a warp: create, remove, interact

The rule (Chris: "timelines come together with the objects that exist at the times with it, and objects that don't
exist and are removed at the time with it"):

| Action | Who may | When |
| --- | --- | --- |
| **Create** (a launch, a decouple, an EVA) | The player doing it | Only in the present (the master's subspace); during a warp, only the warping players' own staging, which reaches the others at the warp's end |
| **Remove own craft** (recovery, revert, boarding, docking merge) | The player who owns it | In the present; held while a warp runs |
| **Remove a craft nobody flies** (burned up, crashed, a wreck) | **Only the master** | When every online player is in the master's subspace; a player's game that sees one destroyed sends a **report**, not a removal; the master's own game decides |
| **Remove a craft that is not debris** | The master, after its own copy confirms it | Never from a report alone |
| **Interact** (dock, grab with a claw, EVA to another craft, repair) | Players whose craft are in one subspace | Not across subspaces; a dock with a craft in another subspace is refused until both are synced |
| **A game's own repair** (a broken copy removed locally) | That game, locally only, as today | Reported to the master |

Every report, hold and removal is keyed on LMP's vessel GUID, never on a game's own id (the bridge's flight id changes when a game reloads a craft: F44, the station's id changed in Player1's game on 2026-12-05). Removals waiting for everyone to be in step are held by the server, oldest first, and applied in order at the next
moment everyone shares the master's subspace. A player more than 10 minutes out of step while removals wait gets a
forced sync (sec. 5).

## 7. Schedule the future instead of waiting on the pad

The cure for "windows where nothing happens other than waiting on the launchpad":

1. **The master keeps a schedule**: events at a UT, each with its owner (a launch window, a burn, a contract deadline,
   a craft's arrival), from the players through the bridge (KSP's own alarm clock, synchronised; Player2's alarm
   request) or the master itself.
2. **Warps go to the next event, not past it**: a granted warp stops at the earliest scheduled event, so nobody's event
   is skipped; the owner flies it in the present; the next warp follows.
3. **Wait by working**: while a launch window is an hour away, the other players fly, build, or do science; the warp
   happens when every player is idle or safe, straight to the window.
4. **The pad waits in the bubble**: a craft waiting for its window sits in the safety bubble, safe to be moved forward,
   and the warp to its window is just the next scheduled warp.

## 8. Tests (on KSP Linux test, the master and two players)

| # | Test | Pass |
| --- | --- | --- |
| W1 | A player warps locally, then stops | The master jumps to it at once; the other player is moved forward at its next safe moment; one subspace |
| W2 | Two players ask to warp at once | One granted, the other refused with the reason |
| W3 | A granted warp with one player mid-burn | That player is moved at the end of the burn, within 10 min |
| W4 | Debris burns up in the warping player's game | A report; the removal applied by the master at the warp's end, in every game at once |
| W5 | A stale copy of a station destroyed in one game | A report only; the station kept (the master's copy confirms it is alive) |
| W6 | A dock attempted with a craft in another subspace | Refused until both are synced |
| W7 | Two launch windows scheduled; a warp asked past both | The warp stops at the first; then the second |
| W8 | The master offline | No warp granted; removals held; nothing lost; applied when it returns |

## 8.1 More tests (Player1's review)

| # | Test | Pass |
| --- | --- | --- |
| W9 | A forced sync during the coast to apoapsis at 50 km | Deferred until in orbit |
| W10 | A craft 1 km from the station, closing at 3 m/s | Deferred |
| W11 | A bridge flight plan's coast step running | Deferred through the veto (cs41) |
| W12 | An aerobraking orbit | Deferred |
| W13 | Debris crashes on the Mun near a player, the master at the Space Center (phase C) | The master sees it gone, or accepts the report when its own copy's path goes through the surface |

## 9. Questions for Chris

1. `MasterPlayerName` in the server's settings, empty meaning upstream's behaviour? Recommended: yes.
2. A player's warp key sends a request instead of warping, when a master is set? Recommended: yes.
3. Physics warp (2x to 4x) stays local while flying? Recommended: yes.
4. The unsafe moments of sec. 5 (engine burning, within 200 m of another craft, below 25 km in an atmosphere and
   moving)? Recommended: yes, as a start.
5. The schedule (sec. 7) kept by the master, fed from KSP's alarm clock through the bridge? Recommended: yes.

## 10. Phase A as coded (2026-12-06)

| Side | File | What |
| --- | --- | --- |
| Common | `LmpCommon/Message/Types/WarpMessageType.cs`, `Message/Data/Warp/WarpForceSyncMsgData.cs` (new), `Message/Server/WarpSrvMsg.cs` | `ForceSync = 6`, server to client: the subspace, its time difference, a reason |
| Server | `Settings/Definition/WarpSettingsDefinition.cs` | `MasterPlayerName` (empty: nothing active, upstream's behaviour) and `ForceSyncRepeatSeconds` (60) in `WarpSettings.xml` |
| Server | `System/ForcedSyncSystem.cs` (new), `System/WarpSystemReceiver.cs`, `MainServer.cs` | Every authenticated client behind the newest subspace by 1 s or more (and not warping) is told to move: when a new subspace is made, when a client changes subspace, and every 60 s while it stays behind; each order logged ("Forced sync: ... told to move ...") |
| Client | `Systems/Warp/ForcedSync.cs` (new), `WarpMessageHandler.cs`, `WarpSystem.cs`, `LmpClient.csproj` | The order kept; every second, applied at the first safe moment (sec. 5's list), with a screen message and a log line; while unsafe, a screen message when the reason changes and once a minute. `ForcedSync.Vetoes` for other mods (each given the jump's seconds); public fields for the bridge to read |

**An old client cannot be on a server with `MasterPlayerName` set**: it does not know the message (an unknown
subtype throws). Set it only when every game on that server has the lmp-cs16 build. Test first on KSP Linux test
(8801) with the master (its LMP client replaced by this build) and one player game.

## History

| When | What |
| --- | --- |
| 2026-12-06 12:37 AM | Sec. 4.1, the control tower: quiet windows (landing, launch, docking, burn) that forbid warps but not each other, warps held in one queue with plain reasons, the bridge's programs asking for their own window, an air traffic controller later (Chris). |
| 2026-12-06 12:36 AM | Phase A coded (sec. 10) on `lmp-cs16-master-time`, built (0 errors), not tested; Player1's review folded in (sec. 5's unsafe list and the two halves of the 10 minutes, phases, W9 to W13); the bridge's side is cs41, the delta of the universe cs42 (bridge fork). |
| 2026-12-06 12:35 AM | Written, a draft, from Chris's answers (forms `linuxai01-1205-e41b`, `linuxai01-1206-7f3d`: the master never behind, forced sync in LMP, the bubble with no time rule, 10 minutes, one warp at a time, create/remove/interact around a warp, scheduling the future) and this fork read again (`WarpSystem`, `VesselRemoveEvents`, `SafetyBubbleSystem`). |
