---
name: lmp-cs18-own-master-server
description: "Change set lmp-cs18 -- our own master server: LmpMasterServer run privately in Docker (no UPnP, no location lookups, no lists from GitHub, no public address lookup), our servers register with it through DebugSettings CustomMasterServer, a server can give the address players reach it at (MasterServerSettings AdvertisedAddress), and games given CustomMasterServer connect straight to that address"
metadata:
  status: draft
  owner: Chris
  written: 2026-12-06
---

# lmp-cs18 -- Our own master server

| | |
| --- | --- |
| **Change set** | `lmp-cs18` |
| **Status** | `TESTING` (2026-12-06): on branch `lmp-cs18-own-master-server` (from lmp-cs17's `a8c80e28`), not committed. Built on Linux (0 errors, server tests 37 passed). The master server runs as container `lmp-master`; KSP Linux test (8801) registers with it (test M1 to M3 passed). The games: not yet |
| **Touches** | `LmpCommon/RepoRetrievers/MasterServerRetriever.cs`, `LmpCommon/LunaNetUtils.cs`, `LmpCommon/ForkInfo.cs`, `LmpClient/Network/NetworkSender.cs`, `LmpClient/Network/NetworkServerList.cs`, `Server/MainServer.cs`, `Server/Server/LidgrenMasterServer.cs`, `Server/Settings/Definition/MasterServerSettingsDefinition.cs`, `LmpMasterServer/EntryPoint.cs`, `LmpMasterServer/Lidgren/MasterServer.cs`, `LmpMasterServer/Structure/Server.cs`, `LmpMasterServer/RepoRetrievers/BannedIpsRetriever.cs`, `Dockerfile_MasterServer`; and for lmp-F14 `LmpClient/ModuleStore/Patching/PartModuleRunner.cs` |
| **Upstream** | Not offered as is; the `AdvertisedAddress` setting could be offered on its own |
| **By** | Claude Opus 5.5 (AI agent), on Chris's word (form `linuxai01-1206-a91c` Q1, 2026-12-06): "Yes move forward with this and please code now" |

## 1. Why

Chris wants a server list for our own players and servers, and our own master server for the servers we run. LMP
already has a master server (`LmpMasterServer`, upstream's `Dockerfile_MasterServer`), but as shipped it:

- takes the list of master servers from GitHub (upstream's repository), unless `CustomMasterServer` is set;
- looks up each server's country on the internet (two location websites);
- fetches the banned-address list and the dedicated-server list from GitHub;
- asks websites for its own public address, and opens ports with UPnP;
- connects games by NAT punch-through, after an outside lookup of whether the server is on the same network.

Inside Docker a server only knows its container address, so it registers under an address no game can reach.

## 2. What changed

| # | Where | What |
| --- | --- | --- |
| 1 | `MasterServerRetriever`, `LunaNetUtils`, client `NetworkSender` | `UseOwn(list)`: the master servers come from the `CustomMasterServer` setting ("host:port", several separated by `,` `;` or spaces), never from GitHub; with it set, no website is asked for this machine's address |
| 2 | Server `MasterServerSettings` `AdvertisedAddress`, `LidgrenMasterServer` | The address players reach this server at (for example its LAN address and published port). When given, it is sent to the master server as the server's address |
| 3 | Server `MainServer`, client `NetworkServerList` | The server applies `CustomMasterServer` at start and logs it. A game with `CustomMasterServer` connects straight to the address the server gave, no punch-through |
| 4 | `LmpMasterServer` with the argument `private` | No UPnP, no location lookups, no lists from GitHub (banned, dedicated), no listed check, no public address lookup |
| 5 | `LmpMasterServer/Structure/Server.cs` | Private: the address the server gives is the one listed (web page, JSON, games), not its packets' source (a container address) |
| 6 | `LmpClient/ModuleStore/Patching/PartModuleRunner.cs` | **lmp-F14**: the part modules patched on the main thread, one at a time, not in a `Task.Run` with `Parallel.ForEach` (Harmony detours on worker threads while the main thread compiled crashed Mono under Rosetta at start: the first Mac build of lmp-cs18 crashed in 4 of 4 starts). The time taken is logged: `Patched N part modules on the main thread in N ms` |
| - | `Dockerfile_MasterServer`, `ForkInfo` | `FORK_COMMIT` build argument (no `.git` in the image); the change set `lmp-cs18` |

## 3. How it runs here

| Part | Setting |
| --- | --- |
| Master server | Container `lmp-master`, image `lmp-master:cs18`, command `./MasterServer private`; UDP 8700 (registration and lists), TCP 8701 (web page, `/json`), published on 127.0.0.1 and the LAN address; on `bridge` and on `ksp-lmp-test` at a fixed address (so it never takes a server's fixed address) |
| A server | `Config/DebugSettings.xml`: `<CustomMasterServer>lmp-master:8700</CustomMasterServer>`; `Config/MasterServerSettings.xml`: `<RegisterWithMasterServer>true</RegisterWithMasterServer>`, `<AdvertisedAddress><LAN address>:<published port></AdvertisedAddress>` |
| A game (next) | `CustomMasterServer` in LMP's client `settings.xml` set to `<LAN address>:8700` |

The web page: `http://<LAN address>:8701/` (the list as JSON at `/json`).

## 4. Tests

| # | Test | Pass |
| --- | --- | --- |
| M1 | The master server starts in private mode | Log: "Private master server: no UPnP, ...", "started". **Passed 07:26 AM**. Started with no network (`--network none`) it fails with "Lidgren server startup failed: Sequence contains no elements" (no address to bind): run it on a network |
| M2 | KSP Linux test registers | Server log: "Our own master server: lmp-master:8700", "registration is active"; master log: "NEW SERVER". **Passed 07:28 AM** |
| M3 | It is listed at the address games reach | `/json` gives `ExternalEndpoint` = the LAN address and 8801 (first it gave the container address; fixed by `AdvertisedAddress` and change 5). **Passed 07:30 AM**, the page also answers on the LAN address |
| M4 | A game with `CustomMasterServer` sees KSP Linux test in LMP's server list and joins it | To do (the master's headless game first, then a Mac game through Developer1) |
| M5 | KSP Co-op registers as well | To do, on Chris's word (both players off for the restart) |
| M6 | Nothing goes out to the internet | To do: watch the master server's and a server's outbound connections |

## 5. History

| When | What |
| --- | --- |
| 2026-12-06 07:59 AM | Change 6 (lmp-F14, main-thread patching) after the Mac build crashed in 4 of 4 starts; committed and pushed with lmp-cs17's docs merged in (Chris, form `linuxai01-1206-e9b4` Q1), for Developer1's Mac build and Player2's game. |
| 2026-12-06 07:43 AM | Built on the Mac by Developer1 (Chris: "have developer 1 compile the code and have it connect to our master server"): the patch on `a8c80e28`, 0 errors, build line `lmp-cs18, built 26-12-06 07:42 PT, commit a8c80e28+changes`. Install in both games, with `CustomMasterServer` set, waits for the players to close their games; then M4. |
| 2026-12-06 07:31 AM | Written. M1 to M3 passed; change 5 added (the container address was listed); KSP Linux test on `lmp-runner:cs18` after a backup. |
