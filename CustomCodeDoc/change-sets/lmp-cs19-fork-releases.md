---
name: lmp-cs19-fork-releases
description: "Change set lmp-cs19 -- the fork's releases: r1, r2 ... shown as 0.30.0r1 wherever people read the version (the LMP status window, the client's and servers' start lines, the console titles, the master server's page), a git tag per release, built on the Linux machine from the tag; upstream's 0.30.0 stays the version games and servers compare"
metadata:
  status: current
  owner: Chris
  written: 2026-12-06
---

# lmp-cs19 -- The fork's releases (r1, r2 ...)

| | |
| --- | --- |
| **Change set** | `lmp-cs19` |
| **Status** | `IN USE` from r1 (2026-12-06) |
| **Touches** | `LmpCommon/ForkInfo.cs` (`Release`, `Version`), `LmpClient/Windows/Status/StatusWindow.cs`, `LmpClient/MainSystem.cs`, `Server/MainServer.cs`, `LmpMasterServer/Lidgren/MasterServer.cs`, `LmpMasterServer/EntryPoint.cs`, `LmpMasterServer/Http/Handlers/ServerListHandler.cs` |
| **Upstream** | Not offered: fork-specific |
| **By** | Claude Opus 5.5 (AI agent), on Chris's word (form `linuxai01-1206-d2c6` Q4): "how about "0.30.0r1" and so we know that we are r1 ... So every day a new rN works or even more" |

## 1. The name

`0.30.0r1`: upstream's version (`0.30.0`, from the assembly version) and the fork's release (`r1`). The next release is
`r2`, and so on; a release can come every day or more often (Chris: "I want to keep the fast pace check in as others
might want to see the project").

**Why not a fourth number.** .NET's `System.Version` has at most four parts, and LMP compares versions when a game
connects and when a server registers. The release is kept out of that number, so a release never stops old and new
from playing together; it is a label for people and logs (`ForkInfo.Version`).

## 2. Where it shows

| Where | Shows |
| --- | --- |
| The LMP status window's title (every game) | `Luna Multiplayer 0.30.0r1` |
| The status window's build lines (lmp-cs17) | `0.30.0r1 (lmp-cs19), built 26-12-06 08:44 PT, commit 1a2b3c4d` |
| The client's start line in `KSP.log` | `[LMP]: LMP 0.30.0r1 (lmp-cs19), built ..., commit ... Starting at: ...` |
| The server's log and console title | `Luna Server version: 0.30.0r1 ...`, `Fork build: 0.30.0r1 (...)`, `LMP 0.30.0r1` |
| The master server's log, console title and web page | `Master server 0.30.0r1 (...) started!`, `Luna Multiplayer servers - Version 0.30.0r1` |

`ForkInfo.ChangeSet` still names the newest change set in the build.

## 3. Making a release

1. Everything for it merged into `master` (the main line) and pushed.
2. `ForkInfo.Release` set to the new `rN` and committed.
3. Built on the Linux machine from a clean checkout of that commit (Chris, form `linuxai01-1206-d2c6` Q1): the client
   package, the server image `lmp-runner:rN`, the master server image `lmp-master:rN`, with a manifest of commits and
   SHA-256 sums.
4. Tested on KSP Linux test (8801) and the headless master, then one Mac, then the other servers and games.
5. The commit tagged `rN` and the tag pushed; the bridge repository gets the same tag for its release.

## History

| When | What |
| --- | --- |
| 2026-12-06 08:44 AM | Written and coded for r1 (Chris: "0.30.0r1"); built, server tests 37 passed. |
