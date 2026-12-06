---
name: upstream-issues-review
description: "What upstream LunaMultiplayer's 748 GitHub issues and PRs (read 2026-12-06) mean for the fork: numbers, themes, the 30 that matter, the 10 to fix or adopt first (PR #725 maneuver-node sync first), and the open PRs that fix what we suffer from"
metadata:
  status: current
  owner: Chris
  written: 2026-12-06
---

# Upstream LunaMultiplayer issues and PRs: what matters to our fork

Read 2026-12-06 from the public GitHub REST API, unauthenticated and read-only. I fetched all 748 issues and PRs (8 list pages) and the comments on 13 of them. 34 of the 60 requests were used, so the rate limit did not stop the review. I checked each claim against our working copy of `/opt/ksp/LunaMultiplayer` (branch `lmp-cs16-master-time`, base `8550d29a`).

**Base check.** Every upstream PR merged so far (the last one is #757, merged 2026-12-02) is in `8550d29a`. That includes the 0_29_3 back-ports #708 to #712, #716, #726, #739, #754 and #756, and fix `344c8763` for #724. So every closed and fixed item is already in our code. What matters is the 55 open issues and the 29 open PRs, plus any regression that came in with the merged ones.

## 1. Numbers

| | Count |
| --- | --- |
| Items in all | 748 |
| Issues | 417: 55 open, 362 closed |
| PRs | 331: 29 open, 251 merged, 51 closed without merging |
| Newest item | #759, opened 2026-12-05 (KSP "Retooled" 1.13 not supported) |
| Last update to any item | 2026-12-05 |
| Issues opened per year | 2018: 140 (the peak) · 2019 to 2021: about 40 a year · 2022 and 2023: 24 · 2024: 9 · 2025: 13 · **2026: 30** |
| Issues closed in 2026 | 35 |
| PRs merged in 2026 | about 80, from February to December |

The project came back to life in 2026. A new group of maintainers is active: DrewBanyai, BraveCaperCat2, ShiralynDev, AdmiralRadish and Matszwe02. A `Release/0.30.0` branch is open (#723), and a 0.31.x label is in use.

## 2. Themes (issues only)

Counts come from matching keywords in each title; for the two platform rows, the start of the body counts too. One issue can fall under more than one theme, so the counts are approximate.

| Theme | Total | Open |
| --- | --- | --- |
| Vessel sync (duplication, disappearing craft, position, spectating, kerbals) | 122 | 17 |
| Career, science and contracts | 53 | 8 |
| Networking, NAT, master server, connection | 50 | 8 |
| Linux and Docker (includes server-on-Linux questions) | 45 | 8 |
| Crashes, freezes, NRE spam | 38 | 5 |
| Warp, subspace and time | 37 | 7 |
| Server performance and scale (lag, FPS, memory, threads) | 28 | 8 |
| Mod compatibility | 17 | 1 |
| Docking and undocking | 15 | 4 |
| macOS | 7 | 0 |
| Other (questions, translations, docs, requests) | about 115 | about 10 |

On macOS, all 7 issues are old (2017 to 2023) and closed. **Nothing upstream mentions Rosetta or Apple silicon.** Our start crash (lmp-F14) has never been reported there, so it is worth offering upstream.

## 3. The ones that matter to us (most important first)

Codes for what our fork has: cs = change set (lmp-csNN), F = finding (lmp-FNN).

| # | Title | State | What it is | Our fork | Recommendation |
| --- | --- | --- | --- | --- | --- |
| **PR #725** | Restore maneuver node ingestion on skip-reload path | open | When 0_29_3-PR2 (#709) refactored the code, it dropped the one line that copies an incoming FLIGHTPLAN into a vessel that is already loaded. Nodes are sent and relayed, but the receiving game throws them away whenever the part and crew counts match. | **The bug is in our base.** I confirmed it: `VesselLoader.LoadVesselIntoGame` returns `UnchangedEarlyOut` (around line 739) without touching the flight plan. This answers lmp-F12's "to check": the other player's game does *not* get node changes. | **Adopt now.** It is a one-line change, client only. The bridge's agents plan with nodes. |
| #380 / **PR #660** | Docking with another player kicks one of them / fix for vessel coupling | both open | Docking to a vessel another player flies gives an NRE in `AfterCouplingEvent`, then a disconnect. #660 adds a null guard, forces the locks and sends with `forceReload`. | **cs01** fixes this more completely and was written with #660 in hand (cs01 sec. 3). Upstream's maintainers think #660 fixes #380. | **Fix in fork (done).** Finish the cs01 in-game tests, then comment on #380 and #660. Don't adopt #660 on top of cs01: it changes the same three files. |
| #469, #255 | Server forces your craft to catch up even when you are alone in your subspace / can't rendezvous because of time-sync jumps | open (#469 has 8 comments) | When a slow game falls more than 3.5 s behind, LMP jumps its time. Thrust is cut and craft can end up in the ground. A maintainer confirms the throttle and controls get cut. | **cs16 touches this.** Phase A moves lagging games forward on purpose, though at a safe moment. | **Fix in fork, inside cs16.** Take ideas from PRs #744 and #715 (next row). |
| PR #744 / PR #715 | Smooth time sync / Time correction fix | open | #744 eases `skewClock` in and out, so catching up causes no physics stutter. #715 opens a new subspace instead of rubber-banding when the player is alone, and **keeps the throttle** when it rubber-bands; it is still a work in progress. Both claim #255 and #469. | Neither is in our base. Both overlap cs16's code (`WarpSystem` and the time sync). | **Take ideas, don't merge either.** Keeping the throttle and easing the clock matter for AI burns. Fold them into cs16 phase A or B. |
| PR #662 | Time Paradoxes Fix | open (several review rounds) | Holds back vessel updates "from the future" in about 13 client message handlers. | It conflicts with cs16 and with the docking work. | **Watch.** It is big, touches almost every vessel handler, and is not merged. |
| **PR #758** | Fix server OutOfMemoryException when serializing large scenarios | open (2026-12-02) | `CfgNodeWriter` copies each nested node once per level. One 16.5 MB scenario took about 604 MB to serialize. Players can't join, and scenario saves stop silently. | Not in our base. | **Adopt.** It is server only and low risk. It matters for long careers, for mods that store craft in scenarios, and in memory-capped Docker. |
| #509 | Race condition serializing `CurrentScenarios` in `BackupScenarios()` | open | Saving scenarios crashes now and then, and progress is lost. It was reported again on 0.29.2 in May 2026. | **Partly mitigated in our base.** The dictionary is copied with `ToArray()` under `BackupLock`. But `scenario.Value.ToString()` serializes `ConfigNode`s that the data updaters (`Task.Run`) may be changing at the same moment. | **Fix in fork.** Serialize each node under the same per-scenario lock the updaters use. Check that lock first. |
| #736 | LMP uses 1 thread per player, potentially causing crashes | open (label: performance) | Each client gets a send loop that polls every 5 ms. The original author (gavazquez) says the per-client design is on purpose and that LMP "was not designed for 50 concurrent players"; he suggests Channels. | Not touched. In our code (`ClientStructure.SendMessagesThreadAsync`) it is a LongRunning task that polls with `Task.Delay(SendReceiveThreadTickMs = 5)`. After its first await it runs on the thread pool, so it does not hold a thread for each client. | **Watch for now; fix in fork if we grow past about 20.** At 20 players that is about 4,000 wake-ups a second, cheap. A good small fix later: signal the loop through a `Channel` or `SemaphoreSlim` instead of polling. Not a crash risk at our size. |
| #750 | Craft positions not updating after the server is shut down | open (2026-11) | Everyone leaves, the server keeps running, then it restarts, and orbiting craft haven't moved. It reproduces in **Docker**. | We run in Docker; this touches cs16 (master time) and the cs05 runner's restarts. | **Fix in fork: reproduce on the KSP Linux test server.** |
| #654 | Craft explodes on game exit within rendering distance of another player | open | Leaving the game blows up craft that the other player sees (Ubuntu client). | Probably linked to **F13** (LMP restarts its network threads while the game quits). | **Fix in fork, with F13.** |
| #752 (and #747, closed) | Right-click "Warp here" isn't blocked by `WarpMode.None` / warping with keybinds | open / closed | Some warp paths get past the warp gate. | Our gate is the Harmony prefix on `TimeWarp.SetRate` plus `WarpValidation`. cs16 phase B (one warp at a time) depends on every warp path being gated, and the bridge's agents probably warp with `WarpTo`. | **Fix in fork during cs16 phase B.** Test `WarpTo` and "Warp here" against the gate. |
| PR #755 | Reject partless crafts and validate craft names | open | A `.craft` with no PART block crashes KSP in the editor. Craft and folder names from the network reach the file system unchecked. | It overlaps **cs12** (the craft audit, designed but not coded). | **Adopt or fold into cs12.** The path check is a security fix. |
| #542 | Extreme server lag from large crew lists in ProgressTracking.txt | open | `ProgressTracking` collects long `crew` lists, and the server slows down after a restart. | Not touched. Our long career universe will grow the same way. | **Watch:** check the size of our `ProgressTracking.txt`. Fix in fork if it grows. |
| #571 | Linux server memory leak | open | Memory grows with only 2 players. One report says it doesn't happen in Docker; it may already be fixed. | We run the server on Linux in Docker. | **Watch:** track the container's memory on the career server. |
| #679 | Can't undock | open | Save corruption leaves the ports stuck. Upstream thinks #687 (in our base) or #660 fixes it. | **cs02 and cs03** (`DockingPortUtil`), and F15. | **Watch.** Confirm in the cs03 in-game test. |
| #603, #703, #576 | Assigned kerbals out of sync with the astronaut complex / MIA kerbals back after reconnecting / astronaut complex broken | open | The career roster goes out of sync. | Near **F10** (crew missing for a second at the join) and **F16** (seats swapped). | **Watch.** Look at these with F16. |
| PR #594 | Game parameter sync no longer overwrites unrelated parameters | open | The server's game parameters wipe out parameters that mods store (Click-Through-Blocker and others) at every connect. | Not touched. | **Adopt** if we use mods that store parameters. It is small. |
| PR #685 | `AllowVesselTermination` setting and tracking-station guards | open | A server switch that stops players from terminating or recovering other craft from the Tracking Station. | Not touched. | **Consider** for a 20-player career, against griefing and accidents. |
| PR #730 / #308 | Breaking Ground deployed-science sync | open | Deployed experiments lose their bonuses after a sync or reconnect. | Not touched. | **Watch**, or adopt if we play Breaking Ground in career. |
| PR #554 | Prometheus metrics endpoint | open | Metrics for players online and more. | Not touched. | **Watch.** Useful once we grow toward 20. |
| #543, PRs #670, #742 | Pause or freeze the universe while the server is off or empty | open | Wind time back by the time the server was off. | Conflicts with **cs16** (the master keeps time). | **Ignore**, or design it inside cs16. |
| PR #698 | Universe backup system | open | Zipped backups on an interval. | The **cs05** runner already copies the universe before every start. | **Ignore.** |
| #653, PRs #702, #729 | Can't connect on LAN / ignore non-local addresses / remove the LAN bypass | open | The client's guess that the server is "local" breaks behind carrier-grade NAT (CGNAT) and in some LAN setups. | **cs18** (our own master server; `CustomMasterServer` connects directly) mostly gets around it. | **Watch.** Adopt #729 if a player shares a public IP with the server. |
| #597, #700, #701, PR #731 | Docker server console: backspace not shown, typing broken up by messages | open | Console usability. | The **cs05** runner gives the console on a socket. | **Ignore**, or adopt #731 if we type at the console in Docker. |
| #678, #733, #746, PR #735 | Screenshots broken on Linux / move to ImageMagick | open | Screenshot upload doesn't work on Linux clients. | We have headless Linux clients. | **Ignore** unless we use screenshots. |
| #400, #421, #422, #483, #506, #481 | Craft go back in time, duplicate or disappear (2021 and 2022) | open, old | General vessel sync problems. Many fixes since then are in our base: #625 (a NaN orbit no longer deletes the vessel), #635, #644, #687. | **F11** (DiscoveryInfo sanitiser); **cs09** for #481 (craft removed with dekessler off). | **Watch.** |
| #464, #547, #517, #572 | FPS drops after minutes, NRE spam in `Vessel.UpdateCaches`, editor lag ("Sending 2 vessels") | open | Client performance getting worse over time. | Not touched. | **Watch.** Matters for the game under Rosetta. |
| #717, #723 | Merge Majestic95's fork (AI-written) / Release/0.30.0 | open | Large merges on upstream's side. | Our next base when we rebase. | **Watch.** Recheck the change-set register when they land. |
| #724 | 0.29.2 truncates vessel data for non-ASCII names | open | Byte count vs. character count. | **Already fixed in our base** (`344c8763`). | Ignore. |
| #751, #759 | Wrong KSP version gives NRE spam / KSP Retooled 1.13 | open | Other KSP builds. | We run 1.12.5. | Ignore. |
| #491, #508, #748, PR #745, PR #737, PR #738 | Multiplayer VAB, separate funds, download own crafts, vessel sharing, spectate button, waypoints | open | Feature requests. | No. | Ignore. PR #745 (crafts stored per player) is worth a look later. |

## 4. Fix or adopt first

1. **Adopt PR #725 (maneuver nodes).** It is a confirmed bug in our base: node changes on a vessel that is already loaded never reach the other games. One line. It answers lmp-F12, and the agents depend on nodes.
2. **Finish cs01, then report on #380 and #660.** Docking to another player's craft is our worst known sync bug. Our fix is written; the in-game test is all that is left before offering it upstream.
3. **Adopt PR #758 (scenario OutOfMemoryException).** It is server only, low risk, and stops a silent failure where saves stop and joins fail as the career grows in a memory-capped container.
4. **Fix #509 in the fork (scenario save race).** Our base protects the dictionary but not the nodes. The cost is lost career progress, and it was reported again in 2026.
5. **Fold #744 and #715 into cs16 (#469, #255).** Ease the clock instead of jumping it, keep the throttle when a jump has to happen, and don't rubber-band a player who is alone in their subspace. This is exactly what spoils AI burns and rendezvous, and cs16 is already changing this code.
6. **Fix #752 in the fork during cs16 phase B.** Make sure "Warp here" and `WarpTo` (what the bridge most likely calls) go through the warp gate. One warp at a time depends on it.
7. **Fix #654 (craft explode on game exit) together with F13.**
8. **Reproduce #750 (craft frozen after a Docker restart) on the KSP Linux test server.** It is our setup exactly.
9. **Adopt PR #755 (partless crafts, craft path checks)** or fold it into cs12.
10. **Leave #736 (thread per player) on watch.** It is not a problem at 20 players: the loop is a pooled task that polls every 5 ms. Replacing the polling with a `Channel` is a cheap later improvement if we go well past 20.

## 5. Open upstream PRs that already fix something we suffer from

- **PR #725.** It fixes the maneuver-node sync that our base breaks; this affects the agents' plans and is lmp-F12's open question.
- **PR #660.** It fixes #380, docking to another player's craft. We already carry cs01, which covers more, so take nothing more from it.
- **PR #758.** It fixes a scenario OutOfMemoryException that could hit our career server as it grows. We have not seen it yet.
- **PRs #744 and #715.** They partly fix the catch-up jumps (#469, #255) that cut thrust during burns. Use them as inputs to cs16, not as merges.
- **PR #594.** It fixes mod game parameters being reset at every connect, if we run such mods.
- **PR #755.** It fixes the editor crash on a partless `.craft` and adds craft-name and path checks.

## History

| When | What |
| --- | --- |
| 2026-12-06 08:50 AM | Written (Chris, form `linuxai01-1206-d2c6` Q4: "Can you review all the issue they have recorded in Github and let me know what you see, and should we look at fixing any?"), by a research agent for Developer2; read-only. |
