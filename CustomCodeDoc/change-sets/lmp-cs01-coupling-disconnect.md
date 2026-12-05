---
name: lmp-cs01-coupling-disconnect
description: "Change set lmp-cs01 -- LunaMultiplayer/LunaMultiplayer#380 -- docking to a vessel another player flies disconnects that player (NullReferenceException in VesselCouple.AfterCouplingEvent), and the joined vessel never reaches them; why, read in LMP's code; what pull request #660 does and what we took from it; the change, its tests and what is still open"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# lmp-cs01 -- Docking to a vessel another player flies

| | |
| --- | --- |
| **Change set** | `lmp-cs01` |
| **Status** | `AWAITING REVIEW` (2026-12-04): built, 0 errors; two independent AI code reviews; installed in two test games on one server. Committed (`6acd346d`). **The in-game tests are still to do** (sec. 6) |
| **Touches** | `LmpClient/Systems/VesselCoupleSys/VesselCouple.cs` (6 markers, points 1 to 4), `LmpClient/Systems/VesselCoupleSys/VesselCoupleEvents.cs` (1, point 5), `LmpClient/Systems/VesselProtoSys/VesselProtoEvents.cs` (2, points 6 and 7). The full Fork Change Notes entry is at the end of `VesselCouple.cs` |
| **Upstream** | Issue [LunaMultiplayer/LunaMultiplayer#380](https://github.com/LunaMultiplayer/LunaMultiplayer/issues/380), "Docking with other player leads to one player getting kicked", open since 2020-12-08. Pull request [LunaMultiplayer/LunaMultiplayer#660](https://github.com/LunaMultiplayer/LunaMultiplayer/pull/660), open, not merged (sec. 3). Not offered yet |
| **By** | Claude Opus 5.5 (AI agent), for the fork's owner |

## 1. What was seen (2026-12-03)

Two games on one server. Player A flew a station (a vessel of type Station, holding still); player B docked a module to
it. B's game docked, removed the module from the server and switched to the station. A's game, 40 ms later:

```text
[LMP]: Killing vessel 4e588034-.... Reason: Received a vessel remove message from server
[LMP]: Received a coupling against our own vessel! We own the Dominant vessel
[LMP]: Error handling message type LmpCommon.Message.Data.Vessel.VesselCoupleMsgData. Details: System.NullReferenceException: Object reference not set to an instance of an object
  at LmpClient.Systems.VesselCoupleSys.VesselCouple.AfterCouplingEvent ()
  at LmpClient.Systems.VesselCoupleSys.VesselCouple.ProcessCouple (LmpCommon.Message.Data.Vessel.VesselCoupleMsgData msgData)
  at LmpClient.Systems.VesselCoupleSys.VesselCoupleMessageHandler.HandleMessage (LmpCommon.Message.Interface.IServerMessageBase msg)
[LMP]: Disconnected, reason: Error handling message type ...VesselCoupleMsgData. ...
```

The server joined the two vessels and kept the joined one. B watched it until A had dropped, then took its controls.
A's game stayed in flight, offline, with the station as it was before the dock.

## 2. Why (read in LMP's code at `8550d29a`)

Three problems, each hidden by the one before.

1. **The crash.** `VesselCoupleMessageHandler` skips `VesselCommon.DoVesselChecks` on purpose (a coupling may be
   against our own vessel) and calls the static `VesselCouple.ProcessCouple(VesselCoupleMsgData)`. That calls
   `ProcessCoupleInternal`, whose first line is `if (!VesselCommon.DoVesselChecks(vesselId)) return false;`: false for
   a vessel whose locks are ours, so it returns before the static `_dominantVessel` is set. `_dominantVessel` is still
   null, or the vessel of an earlier coupling. `AfterCouplingEvent` runs anyway, sees `_activeVesselIsDominantVessel`,
   and `_dominantVessel.MakeActive()` throws. LMP disconnects on any error in a message handler. The coupling could not
   have been done in A's game anyway: the weak vessel's removal reached it first.
2. **The joined vessel is never sent.** LMP's design for this case is that the joined vessel arrives as a proto
   (`VesselProtoSystem` applies one to any vessel whose part count differs, the player's own active vessel included).
   In B's game two handlers hang on `onPartCoupled`: `VesselCoupleEvents.CoupleComplete` and
   `VesselProtoEvents.PartCoupled`. KSP fires an event's handlers last added first (`EventData<T1,T2,T3>.Fire` counts
   down), and `VesselCoupleSystem` is enabled after `VesselProtoSystem`, so `CoupleComplete` runs first. It ends with
   `ReleaseAllVesselLocks` on the weak vessel, which takes the locks out of the local store at once. `PartCoupled` then
   finds B owning neither vessel's update lock and sends nothing. A gets the joined vessel only once B comes to own it.
3. **A proto taken at the couple holds the ports undocked.** `PartCoupled` runs inside `Part.Couple`, which
   `ModuleDockingNode.DockToVessel` calls. The ports' state machine moves to "Docked (docker)" and "Docked (dockee)"
   only after `DockToVessel` returns, so a proto taken then has them as "Acquire" and "Acquire (dockee)". The server's
   universe showed exactly that after a dock, until a later send put them right. A vessel loaded from such a proto can
   leave a port "Docked (same vessel)".

## 3. Pull request #660, and what we took

#660 changes three things: in `VesselCouple`, `AfterCouplingEvent` only after a successful couple, the statics
cleared after a failed one, and a null check before `MakeActive`; in `CoupleComplete`, the docking player takes the
joined vessel's control, update and unloaded-update locks by force; in `PartCoupled`, the joined proto is sent with
`forceReload`. Read against `master` and reviewed:

| What | Effect |
| --- | --- |
| Only the queued `ProcessCouple()` changed; the static `ProcessCouple(VesselCoupleMsgData)`, the one in the log above, still calls `AfterCouplingEvent` unguarded | The null check stops the exception, but a `_dominantVessel` left from an earlier coupling is still made active |
| `AfterCouplingEvent` only after a success | A player flying the weak vessel, whose removal arrives first, is no longer moved to the dominant vessel (`master` moves them) |
| The forced locks are sent without `immediate`, so they are not in the local store when `PartCoupled` checks | `PartCoupled` still sends nothing (problem 2) |
| The docking player takes the joined vessel whenever they hold either vessel's update lock | A kerbal taking an external seat on another player's rover takes the rover from its driver; the server allows one control lock per player and drops the other without telling anyone |
| The joined proto still taken inside `Part.Couple` | The ports still go out undocked (problem 3) |
| `forceReload` on the joined proto | When another game replays a couple (`PartCoupled` fires there too), its copy, which may lag, makes the docking game rebuild its own vessel |

It also removes the files' byte-order marks, and its base is older than `master`, so it does not apply as it is. **We
took its null check (point 4) and its idea of clearing the statics; not its lock change, nor `forceReload`.** LMP's
rule stays as `master` has it: **whoever controls the dominant vessel keeps the joined vessel; the other player watches
it.** The dominant vessel is the one of the higher type, then the heavier: at a station, the station.

## 4. The change

| Point | File | What |
| --- | --- | --- |
| (1) | `VesselCouple.cs` | Both `ProcessCouple` entry points run one new `ProcessCoupleAndFollowUp`. It clears `_dominantVessel` and `_weakVessel` before each couple; runs `AfterCouplingEvent` as `master` does, also after a failed couple, so a player flying the weak vessel still goes to the dominant one; and when the couple isn't done here, logs "Coupling of X to Y not done here; the joined vessel comes with the next proto update" and removes the weak vessel |
| (2) | `VesselCouple.cs` | The replay in `ProcessCoupleInternal` is in `try`/`catch`/`finally`: an error is logged and counts as not coupled (no disconnect), and `IgnoreEvents` is always cleared. A missing module also counts as not coupled; before, it returned true |
| (3) | `VesselCouple.cs` | Coupled only when the two parts are now in one vessel. `Part.Couple` is refused while spectating, for example; before, that returned true and left the weak vessel beside the joined one. A seat boarding runs through the kerbal's state machine, so it isn't checked |
| (4) | `VesselCouple.cs` | A null check on `_dominantVessel` before `MakeActive` (#660's) |
| (5) | `VesselCoupleEvents.cs` | `CoupleComplete` asks for the joined vessel's proto, `DelayedSendVesselMessage` 0.5 s (as `PartUndocked` does), after the ports are docked: problems 2 and 3 |
| (6) | `VesselProtoEvents.cs` | `PartCoupled` sends nothing for a couple replayed from another player's message (`IgnoreEvents` set): that player sends it, and our copy, which may lag theirs, would overwrite it on the server when the part counts are equal |
| (7) | `VesselProtoEvents.cs` | `PartCoupled`'s own send delayed 0.5 s too (problem 3). The delayed send goes once per vessel, so with (5) there is one |

In the case of sec. 1: A's game logs "not done here", removes the module, stays connected and keeps flying the station;
about half a second later B's proto replaces the station in place (kept active). The station is rebuilt from B's copy
of it, which follows A's updates and lags them a little: a station holding still does not notice, a vessel under
thrust would jump. B watches the joined station, as on `master`, and takes its controls when A leaves it.

## 5. Collision note

An upstream merge that touches `VesselCouple.ProcessCouple` (either), `ProcessCoupleInternal`'s switch,
`AfterCouplingEvent`, `VesselCoupleEvents.CoupleComplete` or `VesselProtoEvents.PartCoupled` will conflict. #660, if
merged, overlaps points 1, 4 and 7 (`PartCoupled`'s send).

## 6. Tests

**Done (2026-12-04):**

| Check | Result |
| --- | --- |
| `dotnet build LmpClient/LmpClient.csproj -c Release`, against the player's game's libraries | PASS: 0 errors, the same 3 warnings as `master`. Only `LmpClient.dll` changes; the server is unchanged (client-only) |
| The new code is in the build | PASS: the new log texts are in the new DLL. The files keep their byte-order marks |
| KSP's handler order (`EventData<T1,T2,T3>.Fire`) | Read in the game's assembly: counts down from the last handler added |
| Independent AI code review, first version (#660 fitted to `master`) | Seven findings, five against #660's lock change and `forceReload`, which led to this version |
| Independent AI code review, this version | Five of the seven resolved, two left (LMP's own, unchanged: sec. 7); four new points, one fixed (a replay counted done when the couple was refused: point 3), one confirmed and fixed (the ports undocked in the proto: points 5 and 7) |
| Installed in two test games | `LmpClient.dll` `4d328d00...` (with `lmp-cs02` and `lmp-cs03`), 2026-12-04 |

LMP's client code runs only inside the game, and LMP has no client tests, so the behaviour is tested in the games.

**To do (both games on this client; a universe backup first; a test vessel of type Station, not the real station):**

| Test | How | Passes when |
| --- | --- | --- |
| T1, the bug | One game flies the target, holding still; the other docks a vessel to a free port of it | The target's game stays connected, logs "not done here" and no "Disconnected", keeps flying the target and within seconds shows the joined part count and crew; the docking game watches it; the server's copy has the new ports "Docked (docker)" and "Docked (dockee)"; the target's game can undock the new vessel |
| T2, nobody on the target | The target's game at the Space Center; the other docks | As before: joined, the docking game flies it; no errors; the server's copy has the new ports docked |
| T3, one game alone | A dock between two vessels of one game, the other game connected and elsewhere | Joined in both games; the other game's locks unchanged |

## 7. Left, and not known yet

- **A Klaw grab replayed in another game** (LMP's, on `master` too): `ProcessCoupleInternal` passes
  `ProtoPartSnapshot`s to `ModuleGrappleNode.Grapple`. With this change an error there no longer disconnects (the joined
  vessel comes by proto instead), but the replay is not done. Untried.
- **A player flying the weak vessel when the dominant one is not in their game** (another time, not loaded): the weak
  vessel is removed under them (LMP's, unchanged).
- **A seat boarding** is sent as `Other`, not `Kerbal` (`CoupleComplete` looks for `KerbalEVA` on the seat's part):
  LMP's, unchanged; the replay's `Part.Couple` handles it.
- **Both games detecting the same dock at once** (each flies one of the two vessels): not seen; not changed.

## 8. Offering it upstream

After T1 passes: a comment on #380 with the log, the three problems (sec. 2), how #660 compares (sec. 3) and the
results; then, on Chris's word, a pull request from a branch made from upstream's `master` with the three files'
changes alone (no markers, no footers, the byte-order marks kept).

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written up as `lmp-cs01` (Chris: "let call the change request lmp-cs01 as we know it is a LMP change request"), from the fork's Fork Change Notes and our KSP AI Bridge fork's record of the case. The change itself was made, reviewed, built and installed earlier the same day. |
