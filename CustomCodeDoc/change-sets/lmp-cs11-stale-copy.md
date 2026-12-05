---
name: lmp-cs11-stale-copy
description: "Change set lmp-cs11 (a design, not coded) -- after a revert to the editor or to launch, a game can hold an old copy of a craft in place of the server's (same craft id, other parts), and LMP never notices because its sync compares craft ids only; the cause re-read in LMP's code on master and in KSP's code; how LMP's locks decide who sends a craft nobody flies; the client-only fix (one saved copy per craft id, a resync after a revert, craft the server removed dropped after a revert); its risks and the two-game tests"
metadata:
  status: current -- a design, not coded
  owner: Chris
  written: 2026-12-05
---

# lmp-cs11 -- A stale copy of a craft after a revert

| | |
| --- | --- |
| **Change set** | `lmp-cs11` |
| **Status** | `IN PROGRESS` (2026-12-05): a design, not coded. Branch `lmp-cs11-stale-copy`, from `master` (`1f7c6a1b`), no commits |
| **Touches (planned)** | Client only. `LmpClient/VesselUtilities/VesselLoader.cs` (3 markers, points 1 to 3, the full Fork Change Notes entry), `LmpClient/Systems/VesselSyncSys/VesselSyncSystem.cs` (1, point 4), `.../VesselSyncSys/VesselSyncMessageSender.cs` (1, point 5), `LmpClient/Systems/VesselRemoveSys/VesselRemoveSystem.cs` (2, points 6 and 7), `.../VesselRemoveSys/VesselRemoveMessageHandler.cs` (1, point 8), `LmpClient/Systems/VesselProtoSys/VesselProtoMessageHandler.cs` (1, point 9). No server or protocol change |
| **Upstream** | Not offered. No upstream issue found for this case (a search for "revert", 2026-12-05); the nearest, LunaMultiplayer/LunaMultiplayer#88 (2018, closed), was about the reverted craft itself being duplicated |
| **Approved** | Chris, 2026-12-05: "New designs: should I write lmp-cs11 and lmp-cs12 ... Yes" |
| **By** | Claude Opus 5.5 (AI agent), for the fork's owner |

## 1. What was seen (2026-12-04)

Two games on one server. Game A launched a station module, reverted to the VAB and launched again. A few minutes
later A's craft list showed the shared station with **138 parts**; the server and game B had it with **40** (a module
had undocked from it 20 minutes before). Same craft id (GUID), another persistentId. A's sync log
(`Logs/LMP/VesselSyncLog.txt`) has no line for the station after the revert. It was noticed before a dock, by
comparing part counts. A held the station's update lock, so A's game sent the stale copy's position to the server.

The full analysis, with the save backups and the times, is in our KSP AI Bridge fork's
`CustomCodeDoc/reference/lmp-stale-copy-after-revert.md`. This design turns its sec. 3 into a change set.

## 2. Why (re-read on `master`, 2026-12-05)

1. **In the editor, LMP writes craft updates into the game's saved state.** A proto from the server becomes a
   `ProtoVessel` in `VesselProto.CreateProtoVessel` (`VesselProtoSystem.cs` line 266, which calls
   `VesselSerializer.cs` line 72, `new ProtoVessel(inputNode, HighLogic.CurrentGame)`). In SPACECENTER and EDITOR, when
   a live craft exists, `VesselLoader.UpdateProtoInPlace` (lines 89 to 111) puts it in `flightState.protoVessels` in
   place of the first entry with that id ("SWAPPED" in the sync log). KSP's `ProtoVessel(ConfigNode, Game)` constructor
   calls `FlightGlobals.CheckVesselpersistentId` and gives the craft a new persistentId when that one is taken. The
   summary of `UpdateProtoInPlace` (lines 66 to 69) says the swap "does NOT trigger stock KSP's persistentId collision
   rewrite": the rename has already happened in the constructor.
2. **A launch saves that state.** In the editor KSP keeps `flightState` as it is; the launch saves it to `persistent`
   and keeps it as `FlightDriver.PreLaunchState`.
3. **A revert brings it back.** KSP's `FlightDriver.RevertToPrelaunch` calls
   `FlightGlobals.ClearpersistentIdDictionaries`, saves `PreLaunchState` over `persistent` and starts the editor.
   `RevertToLaunch` does the same with `PostInitState` (the state at the start of the flight) and loads the flight
   scene. Both fire KSP's own `GameEvents.OnRevertToPrelaunchFlightState` / `OnRevertToLaunchFlightState`.
4. **LMP's revert only removes the reverted craft.** `RevertEvent.onReturnedToEditor` (fired by
   `FlightDriver_RevertToPrelaunch.cs`, and also by `FlightDriver_ReturnToEditor.cs`) runs
   `VesselRemoveEvents.OnRevertToEditor` (lines 133 to 147); `onRevertedToLaunch` runs `OnRevertToLaunch` (lines 119 to
   128). Both are hooked in `VesselRemoveSystem.cs` lines 42 and 43. Nothing in LMP's client reads `PreLaunchState` or
   `PostInitState`.
5. **LMP's loads do not reach the saved state.** In the editor after the revert the server sent every craft, and
   `VesselLoader.LoadVesselIntoGame` (lines 703 to 850) loaded each as a live craft: the `else` branch (lines 769 to
   772), then `vesselProto.Load` (line 784). KSP's `ProtoVessel.Load` never touches `FlightState.protoVessels` (the
   game's code: it is not among that field's users). LMP's clean-up of saved copies (line 758) runs only when a live
   craft already exists. So the saved state kept the stale copy, and the second launch saved it again.
6. **LMP never sees it.** The sync compares craft ids only: every 10 s the game sends the ids it has
   (`VesselSyncMessageSender.cs` lines 26 to 30: `FlightGlobals.Vessels` and `VesselsUnableToLoad`) and the server sends
   the craft it lacks (`Server/Message/VesselMsgReader.cs` lines 164 to 186). The station's id was there; nobody changed
   the station afterwards, so no update replaced it.
7. **The sync only adds.** The server never tells a game to drop a craft it no longer has. A craft removed on the
   server after A's launch (a debris sweep, `lmp-cs09`) comes back in A with the revert and stays.
8. **A removal can miss the saved state too.** `VesselRemoveSystem.KillVessel(Guid, ...)` looks for a live craft;
   with none (line 115 returns), the entry in `flightState.protoVessels` (removed at line 143 otherwise) stays.

**The line references of the analysis** (read at `8550d29a`) all match `master` `1f7c6a1b`, which adds only `lmp-cs01`
to `lmp-cs04` and this folder (none of them changes these lines):

| Analysis | On `master` |
| --- | --- |
| `VesselSerializer.cs` line 72 | Same |
| `VesselLoader.UpdateProtoInPlace` lines 89 to 111; its summary lines 66 to 69 | Same (the method is lines 77 to 120) |
| `VesselLoader.cs` lines 769 to 784 (load as a live craft); line 758 (clean-up only with a live craft) | Same |
| `VesselLoader.LoadVesselIntoGame`, around lines 769 to 849 | Same (the method is lines 703 to 850) |
| `VesselRemoveEvents.cs` lines 133 to 147 | Same |
| `VesselRemoveSystem.cs` lines 42 and 43 | Same |
| `VesselSyncMessageSender.cs` lines 26 to 30 | Same |
| `Server/Message/VesselMsgReader.cs` lines 164 to 186 | Same (the method is lines 162 to 190) |
| `VesselProtoMessageHandler.cs` line 30 | Same |
| `VesselProtoSystem.cs` line 266 | Same |

New since the analysis: points 3 (KSP's revert methods, read with our probe of the game's code), 7 and 8, and that
`ReturnToEditor` fires the same LMP event (KSP's `ReturnToEditor` saves the game too, but does not read
`PreLaunchState`).

## 3. Who sends a craft nobody flies (LMP's locks, verified)

Read in `LmpClient/Systems/VesselLockSys/VesselLockEvents.cs` and the server:

| When | What the game does |
| --- | --- |
| A craft loads in the game (`VesselLoaded`, KSP's `onVesselLoaded`) | Takes its **Update** lock if nobody holds one and the game is not spectating (lines 78 to 84) |
| The game enters FLIGHT or TRACKSTATION (`LevelLoaded`, `onLevelWasLoadedGUIReady`) | Takes the **UnloadedUpdate** lock of every craft in `FlightGlobals.Vessels` whose UnloadedUpdate lock nobody holds (lines 58 to 67). Any other scene releases all its UnloadedUpdate locks; leaving FLIGHT releases its Control, Update and Kerbal locks (lines 50 to 56, 68 to 72) |
| It takes a craft's **Control** lock | Takes its Update, UnloadedUpdate and Kerbal locks by force (lines 94 to 118) |
| It takes an **Update** lock | Takes the UnloadedUpdate and Kerbal locks of that craft by force (lines 162 to 166) |
| Another game takes Control or Update of a craft | It drops its own Update / UnloadedUpdate of that craft (lines 125 to 161) |

What the locks then do: the Update holder sends the loaded craft's position (every `SecondaryVesselUpdatesMsInterval`,
150 ms by default), its update messages (every 5 s), a proto when its part count drifts (checked every 2.5 s), and the
event protos (undock, decouple, couple, manoeuvre nodes). On `master` the periodic sends for **unloaded** craft are
commented out (`VesselPositionSystem.cs` line 75, `VesselUpdateSystem.cs` line 42); the UnloadedUpdate holder ignores
other games' messages for that craft (`VesselCommon.DoVesselChecks`, used by the position and update handlers) and
removes the craft from the server when it is destroyed in its game (`VesselRemoveEvents.OnVesselWillDestroy`).

**The server stores what any game sends.** `Server/Message/VesselMsgReader.cs` stores a game's proto, position, update
and resource messages without looking at locks (lines 30 to 52; a position only when the sender is in the latest
subspace); only a removal checks the Control lock (line 90). The locks are coordinated by the games.

A `/listlocks` on our test server on 2026-12-05 showed it: one game, in flight, held UnloadedUpdate for all 9 craft;
the other, at the Space Center, held none. So the game that reverts and launches again takes the locks of every craft
nobody holds, and with them the right to send its copies.

## 4. The change (planned)

| Point | File | What |
| --- | --- | --- |
| (1) | `VesselLoader.cs`, `LoadVesselIntoGame` | **One saved copy per craft id.** Before `vesselProto.Load`, remove every entry with this id from `flightState.protoVessels`, whether or not a live craft exists (line 758 does it only with one, and stays as it is). After a successful load, just before the final `return`, add the new proto: it is then the only entry for that id. In every scene: KSP rebuilds the list in flight, the tracking station and the space center anyway; the editor is where it matters |
| (2) | `VesselLoader.cs`, `UpdateProtoInPlace` | After replacing the first entry with the id, remove any further entries with it |
| (3) | `VesselLoader.cs`, the summary of `UpdateProtoInPlace` (lines 66 to 69) | Corrected: the swap does not call `Load`, but the new proto's persistentId may already have been changed by KSP's `ProtoVessel` constructor |
| (4) | `VesselSyncSystem.cs` | **A resync after a revert.** Subscribes to `RevertEvent.onRevertedToLaunch` and `onReturnedToEditor` (the same LMP events as `VesselRemoveSystem.cs` lines 42 and 43) and sets "revert pending". At the next `onLevelWasLoadedGUIReady`: point 6's purge at once, then point 5's sync as soon as the scene is ready (`UpdateSystemReady`; in flight, once the active craft is there; at most 10 s) |
| (5) | `VesselSyncMessageSender.cs` | `SendResyncAfterRevert`: one sync message whose id list holds only the active craft (when there is one and the game is not spectating) and `VesselsUnableToLoad`. The server then sends every other craft; those that differ reload (rate-limited, `MaxExpensiveReloadsPerTick`). Logs "Resync after a revert: asking the server for every craft but N" |
| (6) | `VesselRemoveSystem.cs` | **Craft the server removed.** A set of the ids the server told this game to remove while connected, and `PurgeServerRemovedVessels`: for each id still in the set (never the active craft), `KillVessel` and remove its entries from `flightState.protoVessels`. Cleared in `OnDisabled` |
| (7) | `VesselRemoveSystem.cs`, `KillVessel(Guid, ...)` | With no live craft for the id, the entry in `flightState.protoVessels` is removed too (as line 143 does when there is one) |
| (8) | `VesselRemoveMessageHandler.cs` | Each id the handler acts on goes into point 6's set (not the active craft, which the handler leaves alone) |
| (9) | `VesselProtoMessageHandler.cs` | A proto that passes the kill-list check takes its id out of point 6's set: the server has that craft again |

**The fix of the case seen:** point 1 alone. At the revert the server sent the 40-part station and LMP loaded it;
with point 1 that copy replaces the stale one in the saved state, and the next launch saves the right one. Points 4
and 5 cover a revert to launch, where the stale copies are live craft in flight with ids the sync already lists.
Points 6 to 9 cover a craft that is gone on the server.

**Reverted craft:** the reverted craft stays gone, as now: `OnRevertToEditor` puts it on the kill list
(`RemovedVessels`), `VesselProtoMessageHandler.cs` line 30 drops a proto for it, and after a revert to launch the
relaunched craft is the active one, left out of the server's answer by point 5.

## 5. Decisions

- **Client only, no protocol change.** The server's sync answer is used as it is.
- **Stale saved copies go before `Load`**, as upstream's line 758 does for a live craft. A load that then fails leaves
  no saved copy; a failed `LoadVessel` is not put in `VesselsUnableToLoad`, so the next sync (10 s) asks for it again.
- **The resync asks for every craft but the active one, not for all.** After a revert to launch the active craft is
  the relaunched one. The server's copy of it could be the pre-revert one: a revert to launch does not put the id on
  the server's kill list, and a proto still being written on the server's task could store it again.
- **After both kinds of revert.** In the editor the regular sync already gets every craft (`FlightGlobals.Vessels` is
  empty after the scene loads, as at 18:21:33 in the case seen), so the resync may bring a second burst there; those
  loads are proto swaps, cheap. One rule is simpler than two, and point 6's purge is needed in both.
- **The purge at once, the sync when ready.** A game, or an AI flying one, can launch again within seconds of a
  revert: the purge happens as the scene loads, before any launch can save the state.
- **LMP's revert events, not KSP's.** `GameEvents.OnRevertToLaunchFlightState` and `OnRevertToPrelaunchFlightState`
  exist (the game's code) but fire before the scene changes; LMP's events and a scene-loaded step are enough.

## 6. Not taken

- **Keeping the server's persistentId** when a copy replaces a craft (the analysis's optional item 3): unregister the
  old copy's id before `CreateProtoVessel`, or set the server's back afterwards, so that the bridge's ids match across
  games. It touches KSP's id registers (`FlightGlobals.PersistentVesselIds`, `PersistentUnloadedPartIds`), which a
  revert clears and refills. Left for its own change set; only the comment is corrected here (point 3).
- **Forcing a reload of every craft after a revert**, to catch a stale copy with the same part and crew counts: in
  flight every reload is destructive (the persistentId collisions described at `VesselLoader.cs` lines 716 to 724).
- **A server message "this craft is gone"**: a protocol change; points 6 to 9 do it on the client for what it saw.
- **Holding a launch until the resync is done.**

## 7. Risks

| Risk | What happens, and what limits it |
| --- | --- |
| A burst of every craft at each revert | About 0.7 MB for 7 craft in the case seen. Loads are rate-limited to 2 per frame in flight; in the editor they are proto swaps |
| A stale copy with the same part and crew counts | Taken as unchanged (`UnchangedEarlyOut`, line 739) and kept. `lmp-cs12`'s server warning shows a stale copy when its proto reaches the server |
| The restored crew roster against reloaded craft | A revert restores KSP's roster too; LMP's kerbal system merges queued kerbals before vessel loads (`VesselProtoSystem.cs` lines 221 to 225). Untried with crewed craft that changed; part of T2 |
| A failed load after point 1 | No saved copy until the next sync loads it (10 s) |
| The purge removes a craft the server has again | Only if no proto for it came since its removal; the next sync sends it back (it is no longer in `FlightGlobals.Vessels`) |
| A launch in the first seconds after a revert | The purge is done; a stale copy the resync has not replaced yet (point 1 needs the server's copy) can still be saved. The window is the scene load plus the burst, a few seconds |
| `ReturnToEditor` fires the same event | An extra resync after a plain return to the editor; harmless |
| The persistentId changes stay | The server's copy may still get a new persistentId in A (KSP's constructor); the bridge's ids then differ across games (sec. 6) |

## 8. Tests

**Build:** `dotnet build LmpClient/LmpClient.csproj -c Release` against a game's own libraries, 0 errors, no new
warnings; the files keep their byte-order marks and LF line ends (all six have both today). LMP has no client tests,
so the behaviour is tested in the games.

**With two games** (both on a client with this change and `lmp-cs01` to `lmp-cs03`; a universe backup first; a test
station of type Station with a free port, "S", nobody flying it; the checks read each game's craft list, its
`saves/<save>/persistent.sfs` and `Backup/`, `KSP.log` ("[LMP]" lines) and `Logs/LMP/VesselSyncLog.txt`):

| Test | Steps | Passes when | Without the fix |
| --- | --- | --- | --- |
| T1, the case seen | A goes to the VAB. B docks a module to S (A's sync log shows SWAPPED for S). A launches a craft L. B undocks the module. A reverts to the VAB, then launches again | Within 15 s of the editor loading: A's `persistent.sfs` holds one VESSEL with S's id, with the server's part count; after the second launch A's craft list shows S with the server's count; no craft id appears twice in `persistent.sfs` or the newest backup | S comes back with the module |
| T2, revert to launch | A launches L and stays in flight. B docks a module to S. A reverts to launch | A's `KSP.log` has the resync line once; within 15 s A's sync log shows S RELOADED and A's craft list shows S with the server's count; L is A's active craft and is not reloaded from the server; crew in S as on the server | S keeps its count from the start of A's flight |
| T3, a craft removed on the server | A debris piece D exists. A launches L (`PreLaunchState` holds D). While A flies, the operator removes D (`/dekessler <id>`). A reverts to the VAB. Again with a revert to launch (D removed after A's flight started) | After each revert D is not in A's craft list nor in `persistent.sfs`; the server's audit log (`logs/audit/CraftCreationAndRemoval.txt`) has no new "created" line for D, also after A launches again and flies a minute | D comes back in A, and can come back on the server when A sends it |
| T4, nothing changed | A launches, reverts to the VAB, launches, reverts to launch | One resync line per revert; no RELOADED line for a craft that did not change; B's game and the server's audit show only A's reverted craft removed and relaunched | (Same as with the fix) |
| T5, the burst | During T2 | The server's log has one "Sending A n vessels" (Debug) per revert, n = the craft count less one | No such line after a revert to launch |

Also, from `lmp-cs09` sec. 7: T3 is the test of a removal while a game is in the editor or in flight.

## 9. Collision note

An upstream merge that touches `VesselLoader.LoadVesselIntoGame` (its removal at line 758, the `Load` call, the final
`return`), `UpdateProtoInPlace` or its summary, `VesselSyncMessageSender.SendVesselsSyncMsg`'s class,
`VesselSyncSystem.OnEnabled`, `VesselRemoveSystem.KillVessel` or `OnDisabled`, `VesselRemoveMessageHandler.HandleMessage`
or `VesselProtoMessageHandler.HandleMessage` will conflict. `lmp-cs01` changes other files (`VesselCouple.cs`,
`VesselCoupleEvents.cs`, `VesselProtoEvents.cs`); no overlap.

## 10. Offering it upstream

After T1 to T4 pass: an issue upstream with the mechanism (sec. 2) and the logs, then, on Chris's word, a pull request
from a branch made from upstream's `master` with the six files' changes alone (no markers, no footers, the byte-order
marks kept). Points 1 to 3 could go alone first: they fix the case seen.

## 11. Open questions for Chris

1. **Points 6 to 9 (craft the server removed) go beyond the analysis's sec. 3.** Recommendation: keep them here; they
   use the same revert hooks and T3 tests them.
2. **The persistentId (sec. 6):** recommendation: leave it for its own change set; only the misleading comment is
   corrected here.
3. **A stale copy with equal counts:** recommendation: accept the risk for now, and see whether `lmp-cs12`'s warnings
   ever show one before forcing reloads.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Written as a design (Chris, 2026-12-05: "New designs: should I write lmp-cs11 and lmp-cs12 ... Yes"), from our KSP AI Bridge fork's analysis of 2026-12-04, its line references re-read on `master` `1f7c6a1b` (all match), KSP's revert methods read with our probe of the game's code, and LMP's lock events. Not coded. |
