---
name: lmp-cs17-server-and-build-info
description: "Change set lmp-cs17 -- which server a game is on and which builds are running: the server sends its name (GeneralSettings ServerName) and its fork build in the handshake reply, the client's status window shows the server's name, address and build and the game's own build, and every fork build carries its change set, commit and build time; later steps an information page, the bridge's report and the master's presence"
metadata:
  status: draft
  owner: Chris
  written: 2026-12-06
---

# lmp-cs17 -- Which server, which build

| | |
| --- | --- |
| **Change set** | `lmp-cs17` |
| **Status** | `STEP 1 IN USE` (2026-12-06): on branch `lmp-cs17-server-info` (from `lmp-cs14-no-call-home`, so it can go to the players without lmp-cs16), the solution built on Linux (0 errors), committed, not pushed (Chris, form `linuxai01-1206-b4e1` Q1). Steps 2 to 4 designed, not coded |
| **Touches** | `LmpCommon/ForkInfo.cs` (new), `LmpCommon/LmpCommon.csproj` (the build stamp), `LmpCommon/Message/Data/Handshake/HandshakeReplyMsgData.cs`, `Server/System/HandshakeSystemSender.cs`, `Server/MainServer.cs`, `LmpClient/Network/ConnectedServer.cs` (new), `LmpClient/Network/NetworkConnection.cs`, `LmpClient/Systems/Handshake/HandshakeMessageHandler.cs`, `LmpClient/Windows/Status/StatusWindow.cs`, `StatusDrawer.cs`, `LmpClient/LmpClient.csproj` |
| **Upstream** | Not offered: fork-specific (the build line), though the server name in the handshake could be offered on its own |
| **By** | Claude Opus 5.5 (AI agent), on Chris's word (2026-12-06): "I'd like to figure out a way to get the server name and have it stored on the server and have it displayed on the client" |

## 1. What was seen (Chris, 2026-12-06)

"Confusing as to where the LMP client is. I see the versions. Can we pick up the name of the server when they connect,
and we can define the server in the configuration, and then display the server name somewhere in the menuing system?
I'm not sure what KSP are connected to right now." And: "it would be good just to know what build number they're
running and leverage the same type of build number that we use in the KSP AI bridge ... I'm unable to know what
version and what's running in the LMP right now." And: "why is the Master not showing up in that list? ... even when
I bring up the information about network, I don't see where it's connecting to."

What the code does today:

- **The server already has a name**: `ServerName` in `Config/GeneralSettings.xml` (ours: "KSP Co-op", "KSP Linux test",
  "KSP Career"). It is used only for the public server list and the message of the day; a connected game is never told it.
- **The status window's title** is "Luna Multiplayer 0.30.0", upstream's number, the same in every fork build: it cannot
  tell lmp-cs09 from lmp-cs14 from lmp-cs16.
- **The address** connected to appears only while connecting ("Connecting to ...") and in `KSP.log`.
- **The master was not in the list** on 2026-12-06 because it was not running: the headless master (container `ksp-m0`)
  was started at 10:25 PM with a 4-hour limit (`run.sh --minutes 240`) and stopped at 2:25 AM (exit 124, the limit; no
  crash, no out-of-memory). See sec. 6.

## 2. The design, in steps

| Step | What | Who sees it | State |
| --- | --- | --- | --- |
| **1** | The server's name and build sent on connect; the status window shows them; every fork build has a build line | Every player, in the LMP status window | Coded |
| **2** | An information page (a "Connection" window, from a button in the status window) | Every player | Designed |
| **3** | The bridge reports it: `ksp_multiplayer status` gives `server_name`, `server_address`, `server_build`, `lmp_build` | Agents, the master's agent | Designed |
| **4** | The master's presence: with lmp-cs16's `MasterPlayerName`, the status window says "Master: connected" or, in red, "Master: not connected" | Every player | Designed (needs lmp-cs16) |

## 3. Step 1 (coded)

### 3.1 The build line, the same idea as the bridge's

The bridge shows its fork version and its build time ("v0.11.1 ... build 26-12-02 11:34"). The LMP fork gets the same,
in one line:

```
lmp-cs17, built 26-12-06 06:34 PT, commit 87e2fd11
```

- **The change set** (`ForkInfo.ChangeSet`): the newest fork change set in the build, matching the write-ups in
  `CustomCodeDoc/change-sets/`. Bumped by hand with each change set.
- **The build time**, Pacific (the project's clock), and **the commit**, both compiled into `LmpCommon.dll` by a small
  build step in `LmpCommon.csproj` (`git rev-parse --short HEAD`), so copying the DLL to the Mac does not change them.
  A build made with uncommitted changes says `commit 87e2fd11+changes`; one built without git says `commit unknown`.
- Upstream's number ("0.30.0") stays as it is, beside it.

### 3.2 The server tells the game

The server's handshake reply (sent once, when a game connects) gets two more fields **at its end**: the server's name
(`ServerName` from `GeneralSettings.xml`) and its build line. Old and new still mix:

| Server | Game | Result |
| --- | --- | --- |
| lmp-cs17 | lmp-cs17 | Name and build shown |
| lmp-cs17 | older | The older game stops reading before the new fields: works as today |
| older | lmp-cs17 | No fields: "Server: (the server did not say: older LMP)", "Server build: not reported" |

The server's log also says `Fork build: lmp-cs17, built ...` under its version line at start.

### 3.3 What the player sees

The status window (the LMP button on the toolbar):

```
+---------------------------------------+
| Luna Multiplayer 0.30.0 (lmp-cs17)    |
| [chat] [craft] [camera]               |
| Server: KSP Co-op                     |  <- bold
| <address>:8800                        |  <- small, grey (the address you connected to)
| Server build: lmp-cs17, built ...     |
| This game: lmp-cs17, built ...        |
| ---- subspace ---- players ----       |
| Player1   ...                         |
| Player2   ...                         |
+---------------------------------------+
```

`KSP.log` gets one line on connect: `[LMP]: Server 'KSP Co-op' at <address>, build ...; this game ...`.

### 3.4 Where the name is set

On the server, `Config/GeneralSettings.xml`, `<ServerName>`, as today. Changing it needs a server restart. Nothing on
the game side: the name in a player's saved server list stays the player's own label.

## 4. Steps 2 to 4 (designed)

**Step 2, the information page.** A small "Connection" window from a button beside the settings button:

| Line | Example |
| --- | --- |
| Server | KSP Co-op, address, port |
| Server build / this game | the two build lines; red when the change sets differ |
| Connected | since 06:41 (12 min), ping 38 ms |
| Your time | subspace 83, in step with the newest (or "312 s behind") |
| Players | each with subspace, and the master marked (step 4) |
| Settings that matter | warp mode (subspace), safety bubble, mod control, `MasterPlayerName` (lmp-cs16) |
| Forced sync (lmp-cs16) | waiting or not, why, the last move |

**Step 3, the bridge.** `ksp_multiplayer status` adds `server_name`, `server_address`, `server_build` and `lmp_build`
(read by reflection from `ConnectedServer` and `ForkInfo`, as cs27 reads LMP), so an agent's first status call says
which server and builds it is on. A bridge change set (cs43) when step 1 is in the games.

**Step 4, the master's presence.** With lmp-cs16, the server already knows `MasterPlayerName`; it sends it in the same
handshake fields, and the status window shows "Master: connected" or "Master: not connected" in red, so a stopped
master is seen at once, not guessed from a missing name.

## 5. Tests

| # | Where | Test | Pass |
| --- | --- | --- | --- |
| S1 | KSP Linux test (8801) with lmp-cs17, the master's headless game with lmp-cs17 | Connect | The master's `KSP.log` has `Server 'KSP Linux test' at ..., build lmp-cs17 ...`; the server log has `Fork build:`  **Passed 2026-12-06 06:46 AM**: both lines seen. The master's own build time shows in UTC (its Linux container has no time-zone data); the Macs show PT |
| S2 | the same, an older game (lmp-cs14 build) | Connect | Works as today |
| S3 | KSP Co-op still on its older server, a game with lmp-cs17 | Connect | "the server did not say", the address shown, plays normally |
| S4 | Player1's and Player2's games with lmp-cs17 (Developer1) on KSP Co-op (lmp-cs17 since 06:49 AM) | Open the status window | Name, address and both builds shown, readable at the window's width. **Player1 passed 2026-12-06 06:59 AM**: "Luna Multiplayer 0.30.0 (lmp-cs17)", "Server: KSP Co-op", the address, both build lines `lmp-cs17, built 26-12-06 06:43 PT, commit a8c80e28`. **Player2 passed 06:59 AM**: the same lines; in step at subspace 83, 11 vessels, the depot's and station's orbits as its notes. Its first start (06:56) crashed in Mono's JIT under Rosetta compiling `ThreadLocal<T>..ctor` from `SystemsHandler.FillUpSystemsList` (upstream code, not touched by lmp-cs17; the same DLLs started fine in Player1's game that minute and in Player2's second start; the stack names no LMP type, only a System's Singleton built by reflection whose constructor made a framework `ThreadLocal`): watched as intermittent; Player2 now starts a minute after the other game |

## 6. The master stopping (not part of the code, found while looking)

`run.sh` stops the headless game after `--minutes` (a safety for tests). The master was started with 240 minutes. For
the master: run without a limit (a `--minutes 0` meaning none), or restart it on a timer, and step 4 makes a stopped
master visible to the players. A question for Chris.

## 7. Questions for Chris

In the answer form of 2026-12-06 (`linuxai01-1206-b4e1`).

## History

| When | What |
| --- | --- |
| 2026-12-06 07:00 AM | S4 passed for Player2 too; one native crash at its first start (Mono JIT under Rosetta, upstream startup code), the second start fine: watched. Step 1 done on KSP Co-op for all three games. |
| 2026-12-06 06:59 AM | Rolled out (Chris, form `linuxai01-1206-b4e1` Q2 and Q3): KSP Co-op's server on `lmp-runner:cs17` (06:49, after a backup, both players off); Developer1 installed the client in both Mac games; the master on KSP Co-op. S4 passed for Player1. |
| 2026-12-06 06:48 AM | Test S1 passed on KSP Linux test (server image `lmp-runner:cs17`, built with `LMP_UID=1001`) with the master; the client package `lmp-client-cs17-20261206.zip` handed to Developer1 for both players' games. |
| 2026-12-06 06:36 AM | Written and step 1 coded (Chris: "get the server name and have it stored on the server and have it displayed on the client"; "what build number they're running"): the server's name and build in the handshake reply, the status window's server line, the fork build line compiled into LmpCommon; built (0 errors), not tested. Steps 2 to 4 designed. The master's stop found: the 4-hour limit, not a crash. |
