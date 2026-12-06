---
name: change-sets
description: The register of every change our fork makes to LunaMultiplayer (LunaMultiplayer/LunaMultiplayer), by number (lmp-csNN) -- what each one is, its status, its write-up, the files and markers an upstream merge could collide with, and what upstream has of it. Check every upstream merge against it.
metadata:
  status: current -- lmp-cs01 to lmp-cs10, lmp-cs14, lmp-cs16, lmp-cs17 and lmp-cs18 coded; lmp-cs11 to lmp-cs13 designs; all on master (the main line) since 2026-12-06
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
| `lmp-cs17` | Which server, which build: the server sends its name (`ServerName`) and fork build in the handshake reply (optional fields at the end, old and new still mix); the status window shows the server's name, address and build and the game's own; every build carries its change set, build time and commit (`ForkInfo`, stamped at build) | `IN USE` (2026-12-06: KSP Co-op and KSP Linux test servers on `lmp-runner:cs17`, both players' games and the master; branch `lmp-cs17-server-info`, from `lmp-cs14`, commits `c6f4429b`, `a8c80e28`, not pushed) | [lmp-cs17](lmp-cs17-server-and-build-info.md) | `LmpCommon/ForkInfo.cs` (new), `LmpCommon/LmpCommon.csproj`, `HandshakeReplyMsgData.cs` (3), `HandshakeSystemSender.cs`, `MainServer.cs`, `LmpClient/Network/ConnectedServer.cs` (new), `NetworkConnection.cs`, `HandshakeMessageHandler.cs`, `StatusWindow.cs`, `StatusDrawer.cs`, `LmpRustRunner/docker/Dockerfile.ubuntu` | Not offered: fork-specific (the server name in the handshake could be, alone) |
| `lmp-cs16` | The master keeps time: phase A, the server moves every game behind the newest time forward at its next safe moment (forced sync; a new `Warp` message `ForceSync`, `MasterPlayerName`); phase B (one warp at a time, the control tower, warps at scale) and phase C (removals by the master) designed | `PHASE A COMMITTED, NOT TESTED` (branch `lmp-cs16-master-time`, from `lmp-cs14`, commit `87e2fd11`, not pushed; combined with `lmp-cs17` in the working copy for the test) | [lmp-cs16](lmp-cs16-master-time-authority.md) | `LmpCommon` (message type and data), `Server/System/ForcedSyncSystem.cs` (new), `WarpSystemReceiver.cs`, `WarpSettingsDefinition.cs`, `MainServer.cs`, `LmpClient/Systems/Warp/ForcedSync.cs` (new), `WarpSystem.cs`, `WarpMessageHandler.cs` | Not offered: changes the game's time rules, a design for our servers |
| `lmp-cs14` | The server calls LMP's master servers and GitHub only when its settings ask (finding `lmp-F04`): no NAT check, and so no master-server list, when `RegisterWithMasterServer` is off; a new setting `CheckForUpdates` (on by default, as before) for the version check; it is also on the web page | `TESTED` (built; ServerTest 37 passed; run locally, then on the Linux test server and the new career server, 2026-12-05; branch `lmp-cs14-no-call-home`, from `lmp-cs09`; the co-op server waits for Chris's word) | [lmp-cs14](lmp-cs14-no-call-home.md) | `Server/Server/LidgrenMasterServer.cs` (1), `Server/Settings/Definition/MasterServerSettingsDefinition.cs` (1), `Server/Utilities/VersionChecker.cs` (2), `Server/Web/Structures/Settings/ServerMasterServerSettings.cs` (1) | Not offered yet: a small pull request |
| `lmp-cs10` | The server's web page reported `AutoNuke` from the `AutoDekessler` setting (finding `lmp-F08`) | `AWAITING REVIEW` (built; committed with `lmp-cs09`, not pushed) | [lmp-cs10](lmp-cs10-web-autonuke.md) | `Server/Web/Structures/Settings/ServerGeneralSettings.cs` (1) | Not offered yet: a one-line pull request |
| `lmp-cs09` | The debris sweep (`/dekessler`, `AutoDekessler`) can keep the debris still in space and cap it: the settings `DekesslerMode` (`All`, the default, as before; `SurfaceOnly`) `MaxDebris` (coming down first; with `DebrisNearKm`, far from every station before near one; then the fewest parts, then the oldest; never kept, loaded or useful pieces) and `DebrisNearKm`, `/dekessler list`, `keep`, `unkeep`, `<id>` | `AWAITING REVIEW` (built; ServerTest 39 passed; committed on branch `lmp-cs09-dekessler-surface`, not pushed, from `lmp-cs07`; not deployed) | [lmp-cs09](lmp-cs09-dekessler-surface.md) | `Server/Command/Command/DekesslerCommand.cs` (7), `Server/Settings/Definition/GeneralSettingsDefinition.cs` (3), `Server/Command/CommandHandler.cs` (1); new `LmpCommon/Enums/DekesslerMode.cs` (1), `ServerTest/DekesslerCommandTest.cs` (1) | Not offered yet |
| `lmp-cs08` | `lmp-runner allow-part <name>...`: adds part names to the server's `Config/LMPModControl.xml` after a copy into `backups/`, then restarts the server only when it says nobody is online (else says who is); operator-only, through the runner's socket. With it, the runner acts only on the server's own output lines. lmp-runner 0.2.0 | `AWAITING REVIEW` (built and tested on macOS, natively against the real server and in Docker; committed on branch `lmp-cs08-allow-part`, not pushed; **not deployed**: the live server still runs `lmp-cs07`'s image) | [lmp-cs08](lmp-cs08-allow-part.md) | `LmpRustRunner/src/` (new `modcontrol.rs`; `main.rs`, `control.rs`, `supervisor.rs`, `backup.rs` 0.2.0), `Cargo.toml` 0.2.0, `Cargo.lock`, `README.md`; no upstream file changed | Not offered: our own tool |
| `lmp-cs07` | lmp-runner's Docker image on Ubuntu 26.04 LTS too, beside the Alpine one, with a compose file that picks it; the Alpine image no longer stores the server twice (292 MB to 161 MB) | `AWAITING REVIEW` (built and run in Docker; **in use** for our test games' server since 2026-12-04; committed on branch `lmp-cs07-runner-ubuntu`, not pushed) | [lmp-cs07](lmp-cs07-runner-ubuntu.md) | `LmpRustRunner/docker/` (3 new files; `Dockerfile` 0.1.2, `compose.yaml` 0.1.1), `LmpRustRunner/README.md`; no upstream file changed | Not offered: our own tool |
| `lmp-cs06` | Upstream's server and master server images on Alpine 3.24 (3.20's support ended 2026-04-01; finding `lmp-F06`); lmp-runner's image follows | `AWAITING REVIEW` (built and run in Docker; pull request mrchriswanderson/LunaMultiplayer#3) | [lmp-cs06](lmp-cs06-docker-alpine.md) | `Dockerfile_Server` (1), `Dockerfile_MasterServer` (1), `LmpRustRunner/docker/Dockerfile` | Clean branch in pull request mrchriswanderson/LunaMultiplayer#2; not offered yet |
| `lmp-cs05` | lmp-runner: a Rust program that runs the server natively on macOS and in Docker (a stop that lets it save, its console on a socket, restarts, a copy of the universe before each start), with its builder, a launchd agent, Docker files and a README; Linux and Windows backlog | `AWAITING REVIEW` (built and tested on macOS, natively and in Docker; in a pull request in our fork) | [lmp-cs05](lmp-cs05-rust-runner.md) | `LmpRustRunner/` (new, 14 files); no upstream file changed | Not offered: our own tool. Findings `lmp-F06`, `lmp-F07` from making it |
| `lmp-cs11` | A stale copy of a craft after a revert: one saved copy per craft id, a resync after a revert to the editor or to launch, and craft the server removed dropped after a revert (client only) | `IN PROGRESS` (a design, not coded; branch `lmp-cs11-stale-copy` from `master`, no commits) | [lmp-cs11](lmp-cs11-stale-copy.md) | Planned: `LmpClient/VesselUtilities/VesselLoader.cs` (3), `LmpClient/Systems/VesselSyncSys/VesselSyncSystem.cs` (1), `.../VesselSyncSys/VesselSyncMessageSender.cs` (1), `LmpClient/Systems/VesselRemoveSys/VesselRemoveSystem.cs` (2), `.../VesselRemoveSys/VesselRemoveMessageHandler.cs` (1), `LmpClient/Systems/VesselProtoSys/VesselProtoMessageHandler.cs` (1) | Not offered; no upstream issue found |
| `lmp-cs13` | Stale orbits after a sync: a game keeps a craft's old orbit while taking its new parts (the proto swap, KSP's save, the unchanged-structure early-out) and later writes it back to the server. A: the orbit taken from the proto for a craft not loaded and not ours, when newer; C: a resync after a sync; B: the server keeps a stored orbit newer than the one sent | `IN PROGRESS` (a design, not coded; branch `lmp-cs13-stale-orbits` from `lmp-cs11-stale-copy`, no commits) | [lmp-cs13](lmp-cs13-stale-orbits.md) | Planned: client `VesselLoader.cs` (2 + a method), `VesselSyncDiagnostics.cs` (1), `WarpSystem.cs` (1), the sync system with lmp-cs11; server `VesselDataUpdater.cs` (1), `VesselMsgReader.cs` (1), `VesselPositionDataUpdater.cs` (1), `OrbitGuard.cs` (new), `ServerTest` | Not offered; LunaMultiplayer/LunaMultiplayer#251 (2018, closed) names the symptom |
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
- `lmp-cs09` and `lmp-cs10` stand alone (server only) and are offered separately. `lmp-cs08` (`lmp-runner allow-part`)
  is built on `lmp-cs07`. Since 2026-12-06 every change set is merged into `master`, the fork's main line
  (upstream's base kept as `upstream-master`).
- `lmp-cs01` to `lmp-cs03` are in one client build (`LmpClient.dll` `4d328d00...`). Both games on one server need the same client.
- `lmp-cs11` stands alone (client only). It changes none of `lmp-cs01` to `lmp-cs03`'s files, but both games need it
  in the same client build.
- `lmp-cs13` comes after `lmp-cs11` (the same client files; its resync is lmp-cs11's, made general). Its server part
  (B) needs a server image and restart; its client part works with servers without it. Both games need the client.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | `lmp-cs13` added as a design (Chris: "A, C and server guard B"; tests on a "Second test server" with "The two existing games"), stacked on `lmp-cs11`. |
| 2026-12-05 | `lmp-cs11` added as a design (Chris, 2026-12-05: "New designs: should I write lmp-cs11 and lmp-cs12 ... Yes"). |
| 2026-12-05 | `lmp-cs14` tested on the Linux test server (Developer2) and running on the new career server. |
| 2026-12-05 | `lmp-cs14` (the server's NAT check and version check only when the settings ask), on Chris's word: "Yes, code it as an lmp-cs". |
| 2026-12-04 | Written with `lmp-cs01` to `lmp-cs04` (Chris: "Let us add the "/change-sets/" ... and also let call the change request lmp-cs01 as we know it is a LMP change request"). The three code changes were made and built on 2026-12-04; the wiki copy was committed on 2026-12-03 and numbered now. |
| 2026-12-04 | `lmp-cs01` to `lmp-cs03` committed (`6acd346d`, Chris: "commit the LMP changes"). `lmp-cs05`, the runner, added (Chris: "Can you make a cs for a rust runner"). |
| 2026-12-04 | `lmp-cs06`, Alpine 3.24 for the images (Chris: "Can you create a PR for the docker issue/concern and fix it"). |
| 2026-12-04 | `lmp-cs09` and `lmp-cs10` (Chris: "Build lmp-cs09", from his question on keeping debris in space until it comes down). `lmp-cs09` then took `MaxDebris`, the keep list and the exemptions (Chris: "Cap + keep list + auto"), and the near rule, `DebrisNearKm` (Chris: "We could also add a near rule ..."). |
| 2026-12-04 | `lmp-cs07`, the runner's image on Ubuntu 26.04 LTS (Chris: "For the Rust runner can you ALSO create a docker container also with Ubuntu 26.04 LTS"). |
| 2026-12-04 | `lmp-cs08`, `lmp-runner allow-part` (Chris: "Runner: allow-part command -- Yes - now would be nice"). |
