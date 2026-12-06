---
name: lmp-cs13-stale-orbits
description: "Change set lmp-cs13 (a design, not coded) -- a game can keep a craft's old orbit while taking its new parts, and later write that old orbit back to the server for everyone: LMP's proto swap at the Space Center and in the editor never moves the live craft, KSP's save then puts the live craft's orbit back into the new proto, and LMP's unchanged-structure early-out drops a proto's orbit with the rest of it; the fixes Chris chose (A: take the orbit from the proto for a craft not loaded and not ours; C: ask the server for every craft after a sync; B: the server keeps a stored orbit newer than the one sent), their risks, and the tests on a second test server with the two games"
metadata:
  status: current -- a design, not coded
  owner: Chris
  written: 2026-12-05
---

# lmp-cs13 -- Stale orbits after a sync

| | |
| --- | --- |
| **Change set** | `lmp-cs13` |
| **Status** | `IN PROGRESS` (2026-12-05): a design, not coded. Branch `lmp-cs13-stale-orbits`, from `lmp-cs11-stale-copy` (`cc28b0dc`), because it changes the same client files and reuses lmp-cs11's resync; no commits |
| **Touches (planned)** | Client: `LmpClient/VesselUtilities/VesselLoader.cs` (2 markers: A1, A2; A3 a new method), `LmpClient/Diagnostics/VesselSyncDiagnostics.cs` (1, A4), `LmpClient/Systems/Warp/WarpSystem.cs` (1, C1), `LmpClient/Systems/VesselSyncSys/VesselSyncSystem.cs` and `.../VesselSyncMessageSender.cs` (with lmp-cs11's points 4 and 5, C2). Server: `Server/System/Vessel/VesselDataUpdater.cs` (1, B1), `Server/Message/VesselMsgReader.cs` (1, B2: the player's name passed on), `Server/System/Vessel/VesselPositionDataUpdater.cs` (1, B3), a new `Server/System/Vessel/OrbitGuard.cs` (B4), and `ServerTest` (B5). No protocol change |
| **Upstream** | Not offered. LunaMultiplayer/LunaMultiplayer#251 (2018, closed with no comments) names the symptom ("Ships being taken back in time and position when players sync to most recent subspace") but predates the proto swap of point 1 below (upstream's `fff1efa2`, "0_29_3-PR2: Vessel Runtime Stability"). #292 (2019, fixed) was about UnloadedUpdate locks across subspaces |
| **Approved** | Chris, 2026-12-05, on Player1's request "How do we fix that issue in the LMP game": fixes "A, C and server guard B"; tested on a "Second test server" with "The two existing games" |
| **By** | Claude Opus 5.5 (AI agent), for the fork's owner |

## 1. What was seen (2026-12-05)

Two games on one server, both on a client with `lmp-cs01` to `lmp-cs03`. The times are Los Angeles time; the full
notes are in our KSP AI Bridge fork's `CustomCodeDoc/session-resume.md` (rows of 4:15 AM and 8:40 AM).

| When | What |
| --- | --- |
| 4:09 AM | Game P1 synced forward to P2 at the Space Center and took P2's dock of a fuel pod to the station through the proto swap: the station's parts were right in P1 |
| 4:19 AM | P1, in flight and the latest in time, ended a warp 496 m from the station and 2.1 km from an upper stage P2 had de-orbited. The stage loaded in P1, P1 took its Update lock, and the server's copy went from SUB_ORBITAL 100.2 x 14.8 km back to ORBITING 101.5 x 98.2 km (4:19:39 and 4:19:49): the de-orbit undone for everyone. P1's game also wrote back the station's orbit from before the fuel pod's dock (101,404 x 98,399 m against 101,508 x 98,208) |
| 8:33 AM | P1 at the Space Center, in subspace 64 (the latest was 67), was switched to the station by hand. The server's copy took P1's parts, fuel and crew, all exact (69 parts), but an orbit of 101,404 x 98,403 m with epoch 304,591, where the copy before had 101,164 x 98,657 with epoch 341,943: the same old orbit as at 4:19, four hours and two syncs later |
| 8:51 AM | P1 synced to P2 (subspace 67), switched to the station and held it 45 s. Afterwards P1, P2 and the server agreed within about 30 m. P1's own copy was still the old orbit until it flew the station: only flying it fixed it |

So a game can take a craft's new parts and keep its old orbit, carry that orbit through syncs, and later send it to
the server for every game, when it loads the craft. Nothing warns: the part count is right.

**The same blind spot for crew** (read 2026-12-05 5:40 PM, when the players planned moving a kerbal inside the
station with KSP's Transfer Crew): the sender sends the craft on `onVesselCrewWasModified`
(`VesselCrewEvents.OnCrewModified`, from the holder of its UnloadedUpdate lock), but a receiver in flight or the
tracking station drops it, because `LoadVesselIntoGame`'s early-out (`VesselLoader.cs` line 739) compares only the
part count and the crew count, and a seat change keeps both. A receiver at the Space Center or in the editor takes
it (`UpdateProtoInPlace` swaps the stored copy whole, seats included). Fix A2 (apply a newer proto before the
early-out) covers the orbit; a seat change needs the early-out to compare seats too, or a versioned copy
(Player1's R1). Noted for the design; until then, a rejoin after any same-count change.

## 2. Why (read on `master`, LMP's code, and KSP's code with our probe, 2026-12-05)

1. **The proto swap leaves the live craft where it was.** In SPACECENTER and EDITOR an incoming proto of a craft the
   game has is applied by `VesselLoader.UpdateProtoInPlace` (`VesselLoader.cs` lines 77 to 120; called from
   `VesselProtoSystem.cs` line 306 when `willUseProtoSwap`, line 248). It replaces the entry in
   `flightState.protoVessels` and the live craft's `protoVessel`, and nothing else: the live `Vessel`'s orbit (its
   `OrbitDriver.orbit`) stays the old one. Its summary (lines 61 to 74) says it does not reload the craft, which is
   the point of it; it does not say the orbit stays.
2. **KSP's save puts the live craft's orbit back.** KSP's `Vessel.BackupVessel()` for a craft that is not loaded keeps
   its `protoVessel` (parts, crew, resources) but sets `protoVessel.orbitSnapShot = new OrbitSnapshot(vessel.orbit)`
   (the game's code, `BackupVessel` IL 0x0033 to 0x0068). Every save does this: a scene change, a launch, the
   autosave. So after a swap the new proto soon carries the old orbit: **new parts, old orbit**. That is the 4:09
   swap seen at 4:19 and 8:33.
3. **The unchanged-structure early-out drops the orbit.** In FLIGHT and TRACKSTATION (and in any scene when the swap
   is not used), `LoadVesselIntoGame` returns `UnchangedEarlyOut` (line 739) when the proto has the same part and crew
   counts as the game's copy (lines 714 to 739), and applies nothing, orbit included. A de-orbit burn, a correction
   burn or a station's slow drift changes no count. That fits the 4:19 stage (the de-orbit was a burn).
4. **Positions do not make up for it.** A game sends positions only for craft it has loaded (the active one and loaded
   ones it holds the Update lock of; the sends for unloaded craft are commented out, `VesselPositionSystem.cs` line
   75), so a craft nobody has loaded gets none. A game ignores another's positions for a craft it holds any lock of,
   UnloadedUpdate included (`VesselCommon.DoVesselChecks`, lines 108 to 126), and in FLIGHT and TRACKSTATION it
   holds UnloadedUpdate of every craft nobody else holds (lmp-cs11 sec. 3). Positions that did arrive set the live
   orbit (`VesselPositioner.cs` line 42, `UpdateFromStateVectors`), but a sync drops those still queued that are
   older than the new time (`VesselPositionSystem.AdjustExtraInterpolationTimes`, lines 213 to 227, through
   `PositionEvents.WarpStopped`, which `WarpSystem.ProcessNewSubspace` fires at every subspace change, lines 350 to 354). Which of these kept P2's positions of the station out of P1's game between 4:09
   and 8:33 is not known; the fix does not depend on it: the proto is the last word on a craft nobody flies, and
   LMP throws away its orbit in points 1 to 3.
5. **The sync compares ids only.** After a sync the game asks for the craft it lacks (lmp-cs11 sec. 2 point 6); a
   craft whose orbit changed on the server, by positions alone, is never sent again.
6. **The server stores what it is sent.** `VesselMsgReader.HandleVesselProto` (lines 114 to 141) stores any game's
   proto (`VesselDataUpdater.RawConfigNodeInsertOrUpdate`, lines 43 to 72), whatever its subspace; positions only from
   the latest subspace (line 38), written by `VesselPositionDataUpdater.cs` (lines 64 to 71, `EPH` from the
   message). Nothing compares an orbit's epoch with the stored one. At 8:33 P1 was not in the latest subspace, so
   the old orbit came in a proto.

## 3. The change (planned)

**Client: A, take the orbit with the proto.**

| Point | File | What |
| --- | --- | --- |
| A1 | `VesselLoader.cs`, `UpdateProtoInPlace` | After the swap, `ApplyProtoOrbit(existingVessel, newProto)` (A3) |
| A2 | `VesselLoader.cs`, `LoadVesselIntoGame` | Before `return VesselLoadOutcome.UnchangedEarlyOut`: when the existing craft is not loaded, `ApplyProtoOrbit(existingVessel, vesselProto)`. The early-out stays as it is otherwise (no reload, no event) |
| A3 | `VesselLoader.cs` (new) | `ApplyProtoOrbit(Vessel, ProtoVessel)`: does nothing when the craft is loaded, is the active craft, or this game holds its Control or Update lock (not UnloadedUpdate: a craft on rails cannot change its own orbit in this game); when the proto's situation or the craft's is LANDED, SPLASHED or PRELAUNCH; when the snapshot's body differs from the craft's and the body is unknown; or when the snapshot's epoch is not newer than the live orbit's (by 1 s or more). Otherwise it sets the live orbit from the snapshot (`Orbit.SetOrbit` with the snapshot's elements, epoch and body; then the driver's update from those elements) and returns true. Names to be checked with our probe and `./build.sh`-style compile before coding |
| A4 | `VesselSyncDiagnostics.cs` | A line in `Logs/LMP/VesselSyncLog.txt` when A3 moved a craft: `ORBIT <id> <name> epoch <old> -> <new>, Pe/Ap <old> -> <new> km` |

**Client: C, ask again after a sync.**

| Point | File | What |
| --- | --- | --- |
| C1 | `WarpSystem.cs`, `SyncToSubspace` and `WarpIfSubspaceIsMoreAdvanced` | When the subspace actually changes to another player's (not the server's answer to our own warp, `WarpMessageHandler.cs` line 57, and not -1 while warping): `VesselSyncSystem.RequestResync("sync to subspace N")` |
| C2 | `VesselSyncSystem.cs`, `VesselSyncMessageSender.cs` | lmp-cs11's points 4 and 5 made general: `RequestResync(reason)` sets "resync pending"; once the scene is ready (at most 10 s) and the protos held back for the old time have drained (the proto queue holds none with a game time at or below the new time, or 3 s), one sync message with only the active craft and `VesselsUnableToLoad`, so the server sends every other craft. Logged once: "Resync (sync to subspace N): asking the server for every craft but N". lmp-cs11's revert hooks call the same method |

With C, the server's copy of every craft comes after each sync, and A takes each one's orbit where it is newer.

**Server: B, keep the newer orbit.**

| Point | File | What |
| --- | --- | --- |
| B1 | `VesselDataUpdater.cs`, `RawConfigNodeInsertOrUpdate` | Inside the per-vessel lock, before `AddOrUpdate`: when a copy is stored, `OrbitGuard.KeepNewerOrbit(stored, incoming, player)` (B4) |
| B2 | `VesselMsgReader.cs`, `HandleVesselProto` | Passes the player's name and subspace on to B1, for the log |
| B3 | `VesselPositionDataUpdater.cs` | Before writing a position's orbit: when its epoch (`Orbit[6]`) is older than the stored `EPH` by 1 s or more, the position is not written (a Debug line, at most one a minute per craft) |
| B4 | `OrbitGuard.cs` (new) | `KeepNewerOrbit`: when both copies are in flight (not LANDED, SPLASHED or PRELAUNCH) and the incoming `EPH` is older than the stored one by 1 s or more, the incoming copy takes the stored `ORBIT` node and `lat`, `lon`, `alt`; its parts, crew and resources are kept. A stored `EPH` more than 60 s past the latest subspace's time is not trusted (the guard stands aside). Logged at the normal level: "Kept the stored orbit of <name> (<id>): <player>'s copy is from UT <a>, the stored one from UT <b> (subspace <s>, latest <l>)" |
| B5 | `ServerTest` | `KeepNewerOrbit` and B3's check: older, newer, equal within 1 s, landed, a future stored epoch, a missing `EPH` |

**The relay stays as it is.** The server passes a game's proto on as it came (`VesselMsgReader.cs` line 140); with
A, each game takes its orbit only if it is newer than its own, the same rule as B.

## 4. Decisions

- **The epoch decides, in both A and B.** An orbit's epoch (`EPH`) is when that orbit was last set: by a load, by a
  game's physics, or by a position. A stale copy keeps its old epoch (304,591 at 8:33 against the stored 341,943).
- **B for every game, not only one behind in time** (Chris's words were "a game not in the latest subspace"). At 8:33
  the stale copy came from a game behind (64 against 67), which both rules catch. A copy can also be stale in the
  game that is the latest (P1 at 4:19, if its writes carried the old epoch: not known, the file was not read then).
  A game behind that really changed an orbit is not lost by this rule: it sends it again with a newer epoch once it
  syncs. LMP already ignores positions from games behind for the same reason (point 6). The subspace is logged.
  Chris's choice, sec. 10 question 1.
- **A only for craft not loaded and not ours.** A loaded craft is moved by physics and by positions; LMP reloads it
  when its structure changes. A craft whose Control or Update lock this game holds is the one it sends.
- **C after a sync only.** After our own warp we are the latest: nothing newer is waiting on the server. After a join
  every craft is loaded anyway.
- **On top of lmp-cs11.** It changes `VesselLoader.cs` and the sync files too, and its resync is C2's. If lmp-cs11 is
  dropped, C2 brings the resync with it.

## 5. Not taken

- **Reloading a craft (the destructive path) to take its orbit.** In flight that renames persistentIds and has broken
  craft before (`VesselLoader.cs` lines 747 to 758).
- **Epoch checks on positions in the games.** Positions from a game behind are used on purpose, corrected for the time
  difference (`VesselPositionUpdate.cs` lines 217 to 280); checking them would change rendezvous behaviour. A and C
  stop a stale copy from forming, so its positions are right.
- **Rewriting the relayed proto with the kept orbit.** It would need the server to serialize each proto again; A's
  rule does the same in each game.
- **Refusing a stale proto outright.** Its parts, crew and resources can be news (a dock); only its orbit is old.

## 6. Risks

| Risk | What happens, and what limits it |
| --- | --- |
| A sets an orbit a game had right, from a proto that is wrong | Only with a newer epoch. A wrong orbit with a newer epoch is what the server already holds, and every game takes it today when it loads the craft |
| A moves a craft the player is about to switch to | Only unloaded craft; the switch then loads the right orbit |
| The orbit names (`Orbit.SetOrbit`, the driver's update, the snapshot's fields) differ from what is written here | Checked with our probe and a compile before coding |
| C's burst after each sync | One answer with every craft but one (about 0.7 MB for 7 craft in lmp-cs11's case); in the Space Center and editor they are swaps, in flight early-outs with A, both cheap |
| C before the held-back protos are applied | C2 waits for the queue to drain (at most 3 s) |
| B keeps an orbit that is really older, because a game's clock was set wrong | The 60 s check on stored epochs; the log line names both times |
| B and a craft that changes body (an SOI change) | Epochs are game time, comparable across bodies; B copies the stored body with the orbit |
| A game behind's real change is held back by B | Until it syncs (sec. 4); LMP's positions already work that way |
| The server's clock and the subspaces | B uses the latest subspace's time only for the 60 s check |

## 7. Tests (on a second test server, with the two games)

**Build:** the client with `dotnet build LmpClient/LmpClient.csproj -c Release` against a game's own libraries, 0
errors, no new warnings; the server and `ServerTest` with `DOTNET_ROLL_FORWARD=Major`; the files keep their byte-order
marks and LF line ends. A server image `lmp-runner:ubuntu-cs13` from the branch (as lmp-cs09's was built).

**The test server** (on Chris's word, as each step that starts or changes a server): a second container `lmp-test`
from that image, its own data folder (a copy of the live universe's newest backup and its Config), bound to
127.0.0.1 on another port (8801). Chris saves it in each game's LMP window as "Test"; the games join it through the
bridge's cs35 (`connect` "Test") and come back to the live server the same way. The client with this change goes
into both games first (an install: Chris's yes, both games closed). It speaks the same protocol, so it works on the
live server too.

The checks read: each game's craft list and `KSP.log` ("[LMP]" lines), `Logs/LMP/VesselSyncLog.txt` (A4's lines), the
test server's craft file (`ORBIT`: `SMA`, `ECC`, `EPH`; Ap and Pe with our parse script) and its log (B4's lines). A
backup of the test universe before each test. A test craft "S" in orbit, of type Station, nobody flying it.

| Test | Steps | Passes when | Without the fix |
| --- | --- | --- | --- |
| T1, the swap (8:33) | Both in one subspace. B goes to the Space Center. A warps ahead 10 minutes, flies to S, docks a small module M, leaves. B syncs to A | B's VesselSyncLog has SWAPPED and ORBIT for S; B's craft list shows S with the joined parts and the server's Ap/Pe (within 100 m); B then switches to S: the server's `EPH` does not go back, and A's S is unchanged | B's S has the new parts and the old orbit; B's switch writes the old orbit back |
| T2, a burn with no dock (4:19) | B in flight far from S (it holds UnloadedUpdate of S). A, ahead, flies S and burns 5 m/s, leaves. B syncs to A | B's KSP.log has the resync line once; ORBIT for S (an early-out with A); B's S at the server's Ap/Pe | B keeps the old orbit (the early-out drops it) |
| T3, the server guard (B) | A ahead changes S's orbit as in T2. B stays behind (no sync), switches to S | The test server's log: "Kept the stored orbit of S ..." naming B and both times; the file's `ORBIT` and `EPH` unchanged; A's S unchanged | The file takes B's old orbit; A's S jumps when A next loads it |
| T4, nothing stale | Both in one subspace, a normal flight and a dock between them | No "Kept the stored orbit" line, no ORBIT line for a craft nobody changed; the dock as before (parts, ports, crew) | (Same) |
| T5, the burst | During T1 and T2 | One "Sending ... vessels" (server Debug) per sync, the craft count less one | No such line |
| T6, the old cases | lmp-cs11's T1 to T4 if lmp-cs11 is coded with it | As written there | |

## 8. Collision note

An upstream merge that touches `VesselLoader.UpdateProtoInPlace`, the early-out in `LoadVesselIntoGame`,
`WarpSystem.SyncToSubspace` or `WarpIfSubspaceIsMoreAdvanced`, `VesselDataUpdater.RawConfigNodeInsertOrUpdate`,
`VesselMsgReader.HandleVesselProto` or `VesselPositionDataUpdater` will conflict. lmp-cs11 changes the same two
client files (`VesselLoader.cs`, the sync system): this branch is on top of it. lmp-cs09/cs10 and lmp-cs12 change other
server files (`DekesslerCommand.cs`, the web and audit logs); `VesselMsgReader.cs` is also touched by lmp-cs12's
log lines (merge by hand).

## 9. Offering it upstream

After T1 to T5 pass: an issue upstream with the mechanism (sec. 2, points 1 to 3 are upstream's own code paths) and
the logs, then, on Chris's word, a pull request from a branch made from upstream's `master` with the client part (A
and C) alone first; B as a second, since it changes what the server stores.

## 10. Open questions for Chris

1. **B for every game or only games behind** (sec. 4)? Recommendation: every game, the subspace logged; both catch
   the 8:33 case.
2. **B's tolerance** (1 s) and the 60 s check on stored epochs: recommendation: as written.
3. **Code lmp-cs11 with it** (one client install, one test session for both)? Recommendation: yes; T6 then covers
   lmp-cs11's tests on the same test server.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Sec. 1: the same blind spot for a crew seat change (same part and crew counts), read in `VesselCrewEvents` and `VesselLoader` when the players planned a Transfer Crew inside the station. |
| 2026-12-05 | Written as a design (Chris: "A, C and server guard B"; "Second test server"; "The two existing games"), from the cases of 4:19 and 8:33 AM, LMP's code read on the `lmp-cs11` branch (`master` plus lmp-cs11's document), and KSP's `Vessel.BackupVessel` read with our probe. Not coded. |
