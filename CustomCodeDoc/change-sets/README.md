---
name: change-sets
description: The register of every change our fork makes to LunaMultiplayer (LunaMultiplayer/LunaMultiplayer), by number (lmp-csNN) -- what each one is, its status, its write-up, the files and markers an upstream merge could collide with, and what upstream has of it. Check every upstream merge against it.
metadata:
  status: current -- five change sets, lmp-cs01 to lmp-cs05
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
| `lmp-cs05` | lmp-runner: a Rust program that runs the server natively on macOS and in Docker (a stop that lets it save, its console on a socket, restarts, a copy of the universe before each start), with its builder, a launchd agent, Docker files and a README; Linux and Windows backlog | `AWAITING REVIEW` (built and tested on macOS, natively and in Docker; pull request mrchriswanderson/LunaMultiplayer#1) | [lmp-cs05](lmp-cs05-rust-runner.md) | `LmpRustRunner/` (new, 14 files); no upstream file changed | Not offered: our own tool. Findings `lmp-F06`, `lmp-F07` from making it |
| `lmp-cs04` | The wiki copy: LMP's GitHub wiki, 41 pages unchanged, in `wiki/` beside the code, with a README naming its source | `COMMITTED` (`b29e9997`, 2026-12-03, pushed) | [lmp-cs04](lmp-cs04-wiki-copy.md) | `wiki/` (new, 42 files); no upstream file changed | Nothing to offer: it is upstream's own wiki |
| `lmp-cs03` | The port fixer docks an undocked craft again: a port in "Disengage" whose old partner is known is left to KSP | `COMMITTED` (`6acd346d`; built, installed in two test games; in-game test to do) | [lmp-cs03](lmp-cs03-undock-redock.md) | `LmpClient/VesselUtilities/DockingPortUtil.cs` (1) | To offer, with `lmp-cs02` |
| `lmp-cs02` | The port fixer clears and recovers a docked Clamp-O-Tron Shielded (no `referenceAttachNode`) at every unpack: the partner is looked for from the other port's side | `COMMITTED` (`6acd346d`; built, installed in two test games; in-game test to do) | [lmp-cs02](lmp-cs02-shielded-port-ghost.md) | `LmpClient/VesselUtilities/DockingPortUtil.cs` (1) | To offer, with `lmp-cs03` |
| `lmp-cs01` | LunaMultiplayer/LunaMultiplayer#380: docking to a vessel another player flies disconnects that player, and the joined vessel never reaches them | `COMMITTED` (`6acd346d`; built; two independent AI reviews; installed in two test games 2026-12-04; in-game tests to do) | [lmp-cs01](lmp-cs01-coupling-disconnect.md) | `LmpClient/Systems/VesselCoupleSys/VesselCouple.cs` (6), `.../VesselCoupleSys/VesselCoupleEvents.cs` (1), `LmpClient/Systems/VesselProtoSys/VesselProtoEvents.cs` (2) | A comment on #380 once the in-game test passes, then a pull request |

## 2. Order

- `lmp-cs01` stands alone.
- `lmp-cs02` and `lmp-cs03` change the same method (`DockingPortUtil.FixDockingPortFsmStates`) and come from the same
  cause, LMP's clock steps unpacking the vessels; offer them together.
- `lmp-cs05` stands alone and changes no upstream file.
- `lmp-cs01` to `lmp-cs03` are in one client build (`LmpClient.dll` `4d328d00...`). Both games on one server need the same client.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written with `lmp-cs01` to `lmp-cs04` (Chris: "Let us add the "/change-sets/" ... and also let call the change request lmp-cs01 as we know it is a LMP change request"). The three code changes were made and built on 2026-12-04; the wiki copy was committed on 2026-12-03 and numbered now. |
| 2026-12-04 | `lmp-cs01` to `lmp-cs03` committed (`6acd346d`, Chris: "commit the LMP changes"). `lmp-cs05`, the runner, added (Chris: "Can you make a cs for a rust runner"). |
