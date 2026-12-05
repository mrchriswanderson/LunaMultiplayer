---
name: change-sets
description: The register of every change our fork makes to LunaMultiplayer (LunaMultiplayer/LunaMultiplayer), by number (lmp-csNN) -- what each one is, its status, its write-up, the files and markers an upstream merge could collide with, and what upstream has of it. Check every upstream merge against it.
metadata:
  status: current -- lmp-cs01 to lmp-cs07, lmp-cs09, lmp-cs10 and lmp-cs12 (a design); lmp-cs08 and lmp-cs11 are on their own branches
  owner: Chris
  written: 2026-12-04
---

# Change set register

**What this is.** Every change our fork makes to upstream's files, by number, and the additions we want a reason
written down for. Upstream does not know about them, so an upstream release can undo one silently. **Check every
upstream merge against this list.** Markers: `grep -rn "FORK: lmp-cs" --include=*.cs .` lists every changed spot in
the code; `grep -n "FORK: lmp-cs" Dockerfile_*` those in upstream's Dockerfiles.

**What this is not.** This folder itself is not a change set: upstream never touches it.

> **Prefer no change set.** Offer the change upstream first; a change set is what we carry until upstream has it.

## 1. The register

| # | Change set | Status | Write-up | Files (markers) | Upstream |
| --- | --- | --- | --- | --- | --- |
| `lmp-cs12` | Who changes and removes craft, with part names (server, log only): a warning when a game sends a craft whose part count the stored copy and the recent docks and undocks do not explain, or holding none of its locks; part names grouped on every removal line (the sweep, `/dekessler list` and `<id>`, `/clearvessels`, `/nukeksc`, the craft audit log); the server's own removals in the audit log. Nothing refused | `IN PROGRESS` (a design, not coded; branch `lmp-cs12-craft-audit` from `lmp-cs09-dekessler-surface`, no commits) | [lmp-cs12](lmp-cs12-craft-audit.md) | Planned: new `Server/Log/CraftAudit.cs` (1), `ServerTest/CraftAuditTest.cs` (1); `Server/Message/VesselMsgReader.cs` (4), `Server/System/Vessel/VesselDataUpdater.cs` (1), `Server/Log/CraftCreationAndRemovalLog.cs` (3), `Server/Command/Command/DekesslerCommand.cs` (4), `Server/Command/Command/ClearVesselsCommand.cs` (1), `Server/Command/Command/NukeCommand.cs` (2) | Not offered: parts 2 and 3 could be, Chris decides |
| `lmp-cs10` | The server's web page reported `AutoNuke` from the `AutoDekessler` setting (finding `lmp-F08`) | `AWAITING REVIEW` (built; committed with `lmp-cs09`, not pushed) | [lmp-cs10](lmp-cs10-web-autonuke.md) | `Server/Web/Structures/Settings/ServerGeneralSettings.cs` (1) | Not offered yet: a one-line pull request |
| `lmp-cs09` | The debris sweep (`/dekessler`, `AutoDekessler`) can keep the debris still in space and cap it: the settings `DekesslerMode` (`All`, the default, as before; `SurfaceOnly`) `MaxDebris` (coming down first; with `DebrisNearKm`, far from every station before near one; then the fewest parts, then the oldest; never kept, loaded or useful pieces) and `DebrisNearKm`, `/dekessler list`, `keep`, `unkeep`, `<id>` | `AWAITING REVIEW` (built; ServerTest 39 passed; committed on branch `lmp-cs09-dekessler-surface`, not pushed, from `lmp-cs07`; not deployed) | [lmp-cs09](lmp-cs09-dekessler-surface.md) | `Server/Command/Command/DekesslerCommand.cs` (7), `Server/Settings/Definition/GeneralSettingsDefinition.cs` (3), `Server/Command/CommandHandler.cs` (1); new `LmpCommon/Enums/DekesslerMode.cs` (1), `ServerTest/DekesslerCommandTest.cs` (1) | Not offered yet |
| `lmp-cs07` | lmp-runner's Docker image on Ubuntu 26.04 LTS too, beside the Alpine one, with a compose file that picks it; the Alpine image no longer stores the server twice (292 MB to 161 MB) | `AWAITING REVIEW` (built and run in Docker; **in use** for our test games' server since 2026-12-04; committed on branch `lmp-cs07-runner-ubuntu`, not pushed) | [lmp-cs07](lmp-cs07-runner-ubuntu.md) | `LmpRustRunner/docker/` (3 new files; `Dockerfile` 0.1.2, `compose.yaml` 0.1.1), `LmpRustRunner/README.md`; no upstream file changed | Not offered: our own tool |
| `lmp-cs06` | Upstream's server and master server images on Alpine 3.24 (3.20's support ended 2026-04-01; finding `lmp-F06`); lmp-runner's image follows | `AWAITING REVIEW` (built and run in Docker; pull request mrchriswanderson/LunaMultiplayer#3) | [lmp-cs06](lmp-cs06-docker-alpine.md) | `Dockerfile_Server` (1), `Dockerfile_MasterServer` (1), `LmpRustRunner/docker/Dockerfile` | Clean branch in pull request mrchriswanderson/LunaMultiplayer#2; not offered yet |
| `lmp-cs05` | lmp-runner: a Rust program that runs the server natively on macOS and in Docker (a stop that lets it save, its console on a socket, restarts, a copy of the universe before each start), with its builder, a launchd agent, Docker files and a README; Linux and Windows backlog | `AWAITING REVIEW` (built and tested on macOS, natively and in Docker; in a pull request in our fork) | [lmp-cs05](lmp-cs05-rust-runner.md) | `LmpRustRunner/` (new, 14 files); no upstream file changed | Not offered: our own tool. Findings `lmp-F06`, `lmp-F07` from making it |
| `lmp-cs04` | The wiki copy: LMP's GitHub wiki, 41 pages unchanged, in `wiki/` beside the code, with a README naming its source | `COMMITTED` (`b29e9997`, 2026-12-03, pushed) | [lmp-cs04](lmp-cs04-wiki-copy.md) | `wiki/` (new, 42 files); no upstream file changed | Nothing to offer: it is upstream's own wiki |
| `lmp-cs03` | The port fixer docks an undocked craft again: a port in "Disengage" whose old partner is known is left to KSP | `COMMITTED` (`6acd346d`; built, installed in two test games; in-game test to do) | [lmp-cs03](lmp-cs03-undock-redock.md) | `LmpClient/VesselUtilities/DockingPortUtil.cs` (1) | To offer, with `lmp-cs02` |
| `lmp-cs02` | The port fixer clears and recovers a docked Clamp-O-Tron Shielded (no `referenceAttachNode`) at every unpack: the partner is looked for from the other port's side | `COMMITTED` (`6acd346d`; built, installed in two test games; in-game test to do) | [lmp-cs02](lmp-cs02-shielded-port-ghost.md) | `LmpClient/VesselUtilities/DockingPortUtil.cs` (1) | To offer, with `lmp-cs03` |
| `lmp-cs01` | LunaMultiplayer/LunaMultiplayer#380: docking to a vessel another player flies disconnects that player, and the joined vessel never reaches them | `COMMITTED` (`6acd346d`; built; two independent AI reviews; installed in two test games 2026-12-04; in-game tests to do) | [lmp-cs01](lmp-cs01-coupling-disconnect.md) | `LmpClient/Systems/VesselCoupleSys/VesselCouple.cs` (6), `.../VesselCoupleSys/VesselCoupleEvents.cs` (1), `LmpClient/Systems/VesselProtoSys/VesselProtoEvents.cs` (2) | A comment on #380 once the in-game test passes, then a pull request |

## 2. Order

- `lmp-cs01` stands alone.
- `lmp-cs02` and `lmp-cs03` change the same method (`DockingPortUtil.FixDockingPortFsmStates`) and come from the same
  cause, LMP's clock steps unpacking the vessels; offer them together.
- `lmp-cs05` stands alone and changes no upstream file.
- `lmp-cs06` is built on `lmp-cs05` in our fork (it changes the runner's Dockerfile too); its clean branch for
  upstream stands alone.
- `lmp-cs07` is built on `lmp-cs06` (the runner's README and the Docker notes it changes are `lmp-cs06`'s too).
- `lmp-cs09` and `lmp-cs10` stand alone (server only) and are offered separately; their branch is built on `lmp-cs07`
  so that our test server's image can be rebuilt from it. `lmp-cs08` (`lmp-runner allow-part`) is on its own branch,
  also from `lmp-cs07`: the two branches add rows to the same tables here.
- `lmp-cs12` is built on `lmp-cs09` (it adds part names to `lmp-cs09`'s sweep and list lines and changes its
  `RemoveDebris`); its parts for `/clearvessels`, `/nukeksc` and the audit log stand alone. Server only.
- `lmp-cs01` to `lmp-cs03` are in one client build (`LmpClient.dll` `4d328d00...`). Both games on one server need the same client.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written with `lmp-cs01` to `lmp-cs04` (Chris: "Let us add the "/change-sets/" ... and also let call the change request lmp-cs01 as we know it is a LMP change request"). The three code changes were made and built on 2026-12-04; the wiki copy was committed on 2026-12-03 and numbered now. |
| 2026-12-04 | `lmp-cs01` to `lmp-cs03` committed (`6acd346d`, Chris: "commit the LMP changes"). `lmp-cs05`, the runner, added (Chris: "Can you make a cs for a rust runner"). |
| 2026-12-04 | `lmp-cs06`, Alpine 3.24 for the images (Chris: "Can you create a PR for the docker issue/concern and fix it"). |
| 2026-12-04 | `lmp-cs09` and `lmp-cs10` (Chris: "Build lmp-cs09", from his question on keeping debris in space until it comes down). `lmp-cs09` then took `MaxDebris`, the keep list and the exemptions (Chris: "Cap + keep list + auto"), and the near rule, `DebrisNearKm` (Chris: "We could also add a near rule ..."). |
| 2026-12-04 | `lmp-cs07`, the runner's image on Ubuntu 26.04 LTS (Chris: "For the Rust runner can you ALSO create a docker container also with Ubuntu 26.04 LTS"). |
| 2026-12-05 | `lmp-cs12` added as a design (Chris, 2026-12-05: "New designs: should I write lmp-cs11 and lmp-cs12 ... Yes"; "Part names in the lmp-cs12 design: should deletion lines list the parts by name? Yes"; "adding part names to /dekessler list ... Yes"). `lmp-cs11`, its client-side companion, is on its own branch from `master`. |
