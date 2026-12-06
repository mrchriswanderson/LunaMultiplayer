---
name: change-sets
description: The register of every change our fork makes to LunaMultiplayer (LunaMultiplayer/LunaMultiplayer), by number (lmp-csNN) -- what each one is, its status, its write-up, the files and markers an upstream merge could collide with, and what upstream has of it. Check every upstream merge against it.
metadata:
  status: current -- lmp-cs01 to lmp-cs04, lmp-cs11 and lmp-cs13 (designs); lmp-cs05 to lmp-cs10 are on their own branches
  owner: Chris
  written: 2026-12-04
---

# Change set register

**What this is.** Every change our fork makes to upstream's files, by number, and the additions we want a reason
written down for. Upstream does not know about them, so an upstream release can undo one silently. **Check every
upstream merge against this list.** Markers: `grep -rn "FORK: lmp-cs" --include=*.cs .` lists every changed spot.

**What this is not.** This folder itself is not a change set: upstream never touches it.

> **Prefer no change set.** Offer the change upstream first; a change set is what we carry until upstream has it.

## 1. The register

| # | Change set | Status | Write-up | Files (markers) | Upstream |
| --- | --- | --- | --- | --- | --- |
| `lmp-cs11` | A stale copy of a craft after a revert: one saved copy per craft id, a resync after a revert to the editor or to launch, and craft the server removed dropped after a revert (client only) | `IN PROGRESS` (a design, not coded; branch `lmp-cs11-stale-copy` from `master`, no commits) | [lmp-cs11](lmp-cs11-stale-copy.md) | Planned: `LmpClient/VesselUtilities/VesselLoader.cs` (3), `LmpClient/Systems/VesselSyncSys/VesselSyncSystem.cs` (1), `.../VesselSyncSys/VesselSyncMessageSender.cs` (1), `LmpClient/Systems/VesselRemoveSys/VesselRemoveSystem.cs` (2), `.../VesselRemoveSys/VesselRemoveMessageHandler.cs` (1), `LmpClient/Systems/VesselProtoSys/VesselProtoMessageHandler.cs` (1) | Not offered; no upstream issue found |
| `lmp-cs13` | Stale orbits after a sync: a game keeps a craft's old orbit while taking its new parts (the proto swap, KSP's save, the unchanged-structure early-out) and later writes it back to the server. A: the orbit taken from the proto for a craft not loaded and not ours, when newer; C: a resync after a sync; B: the server keeps a stored orbit newer than the one sent | `IN PROGRESS` (a design, not coded; branch `lmp-cs13-stale-orbits` from `lmp-cs11-stale-copy`, no commits) | [lmp-cs13](lmp-cs13-stale-orbits.md) | Planned: client `VesselLoader.cs` (2 + a method), `VesselSyncDiagnostics.cs` (1), `WarpSystem.cs` (1), the sync system with lmp-cs11; server `VesselDataUpdater.cs` (1), `VesselMsgReader.cs` (1), `VesselPositionDataUpdater.cs` (1), `OrbitGuard.cs` (new), `ServerTest` | Not offered; LunaMultiplayer/LunaMultiplayer#251 (2018, closed) names the symptom |
| `lmp-cs04` | The wiki copy: LMP's GitHub wiki, 41 pages unchanged, in `wiki/` beside the code, with a README naming its source | `COMMITTED` (`b29e9997`, 2026-12-03, pushed) | [lmp-cs04](lmp-cs04-wiki-copy.md) | `wiki/` (new, 42 files); no upstream file changed | Nothing to offer: it is upstream's own wiki |
| `lmp-cs03` | The port fixer docks an undocked craft again: a port in "Disengage" whose old partner is known is left to KSP | `AWAITING REVIEW` (built, installed in two test games; not reviewed; in-game test to do) | [lmp-cs03](lmp-cs03-undock-redock.md) | `LmpClient/VesselUtilities/DockingPortUtil.cs` (1) | To offer, with `lmp-cs02` |
| `lmp-cs02` | The port fixer clears and recovers a docked Clamp-O-Tron Shielded (no `referenceAttachNode`) at every unpack: the partner is looked for from the other port's side | `AWAITING REVIEW` (built, installed in two test games; not reviewed; in-game test to do) | [lmp-cs02](lmp-cs02-shielded-port-ghost.md) | `LmpClient/VesselUtilities/DockingPortUtil.cs` (1) | To offer, with `lmp-cs03` |
| `lmp-cs01` | LunaMultiplayer/LunaMultiplayer#380: docking to a vessel another player flies disconnects that player, and the joined vessel never reaches them | `AWAITING REVIEW` (built; two independent AI reviews; installed in two test games 2026-12-04; in-game tests to do) | [lmp-cs01](lmp-cs01-coupling-disconnect.md) | `LmpClient/Systems/VesselCoupleSys/VesselCouple.cs` (6), `.../VesselCoupleSys/VesselCoupleEvents.cs` (1), `LmpClient/Systems/VesselProtoSys/VesselProtoEvents.cs` (2) | A comment on #380 once the in-game test passes, then a pull request |

## 2. Order

- `lmp-cs01` stands alone.
- `lmp-cs02` and `lmp-cs03` change the same method (`DockingPortUtil.FixDockingPortFsmStates`) and come from the same
  cause, LMP's clock steps unpacking the vessels; offer them together.
- All three are in one client build (`LmpClient.dll` `4d328d00...`). Both games on one server need the same client.
- `lmp-cs11` stands alone (client only). It changes none of `lmp-cs01` to `lmp-cs03`'s files, but both games need it
  in the same client build.
- `lmp-cs13` comes after `lmp-cs11` (the same client files; its resync is lmp-cs11's, made general). Its server part
  (B) needs a server image and restart; its client part works with servers without it. Both games need the client.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | `lmp-cs13` added as a design (Chris: "A, C and server guard B"; tests on a "Second test server" with "The two existing games"), stacked on `lmp-cs11`. |
| 2026-12-04 | Written with `lmp-cs01` to `lmp-cs04` (Chris: "Let us add the "/change-sets/" ... and also let call the change request lmp-cs01 as we know it is a LMP change request"). The three code changes were made and built on 2026-12-04; the wiki copy was committed on 2026-12-03 and numbered now. |
| 2026-12-05 | `lmp-cs11` added as a design (Chris, 2026-12-05: "New designs: should I write lmp-cs11 and lmp-cs12 ... Yes"). |
