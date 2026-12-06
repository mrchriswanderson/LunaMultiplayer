---
name: lmp-F14-mac-start-crash
description: "lmp-F14 written up -- why KSP with LunaMultiplayer crashed at start on Apple silicon Macs (Harmony patches applied on several threads while the main thread compiled, under Rosetta), how the fork fixed it (lmp-cs18 change 6: the patches applied on the main thread, one at a time), the evidence and the test results, the path for each game, and the offer to upstream"
metadata:
  status: current
  owner: Chris
  written: 2026-12-06
---

# lmp-F14 -- The start crash on Apple silicon Macs: cause, fix, results

**What this is.** The full account of finding lmp-F14: what crashed, why, what was changed, how it was tested, and what
comes next. The short entries are in [`game-log-findings.md`](game-log-findings.md); the code change is lmp-cs18
change 6 ([`lmp-cs18-own-master-server.md`](../change-sets/lmp-cs18-own-master-server.md)).

**In one line.** LMP rewrote game code on several threads at once while the game's main thread was compiling code;
on a Mac, where KSP runs translated by Rosetta, that collision crashed the game. LMP now does that work on the main
thread, one piece at a time, and the crash is gone.

## 1. What happened

KSP with LunaMultiplayer crashed 15 to 26 seconds after starting, on the loading screen, on the Macs (Apple silicon).
Not every time on the earlier builds; every time on the first lmp-cs18 build.

| Build | Built on | Starts | Crashes |
| --- | --- | --- | --- |
| lmp-cs17 | Linux | 7 | 3 |
| lmp-cs17 | Mac | 1 | 0 |
| lmp-cs18 first build (07:42) | Mac | 4 | **4** |
| **lmp-cs18 `04a3eae7`, with the fix** | Mac | 3 | **0** |

## 2. Was it where the code was compiled? No

The first idea was that DLLs built on Linux might behave differently on the Mac, so Developer1 built the code on the
Mac (Chris, form `linuxai01-1206-c7d2` Q1). The Mac-built 07:42 build crashed in **4 of 4** starts. The fixed build
`04a3eae7` was built **on the same Mac, the same way**, and started cleanly in **3 of 3**. The only difference between
those two builds is the fix. Where it was compiled was not the cause.

## 3. The cause

**What the crash dumps showed.** Mono (the .NET runtime inside KSP) printed each crash's stacks into `Player.log`. All
crashed in the same place, Mono's code generator copying memory under Rosetta
(`mono_codegen -> _platform_memmove$VARIANT$Rosetta`), but each time the main thread was compiling something
different (a localization reader, a system's constructor, a Unity class). Two of Player1's dumps on the first lmp-cs18
build caught the other thread too: a worker thread inside LMP's `PartModuleRunner`, in
`Harmony.Patch -> Memory.DetourMethod`, rewriting a method's machine code at that moment.

**What the code does** (`LmpClient/ModuleStore/Patching/PartModuleRunner.cs`, upstream LMP). At start, LMP patches
every part module type in the game (151 here) with Harmony, so it can notice when a module changes a saved field.
Upstream starts that work in a background task and spreads it over the thread pool (`Task.Run` with
`Parallel.ForEach`). So while the game's main thread is loading and compiling methods, several other threads are
writing jumps into compiled methods.

**Why the Mac and not Linux.** KSP 1.12.5 for the Mac is an Intel (x86_64) program, so on Apple silicon it always runs
under Rosetta 2, which translates Intel code to ARM. Code that is rewritten while running must be re-translated, and
Rosetta has to notice each change. Several threads rewriting code while another thread is generating new code is
exactly the case where that goes wrong. On Linux the same game runs natively and the race does no harm (the master
there never crashed this way). Why the first lmp-cs18 build made it near-certain is not known; small changes in
timing at start are enough to make a race like this more or less likely.

**Not the bridge.** No crash dump (five of Player1's, three earlier ones) has a KSP AI Bridge frame on any thread. The
bridge rewrites no game code (no Harmony, no MonoMod) and at start only waits for connections.

## 4. The fix

lmp-cs18 change 6: `PartModuleRunner.Awake` patches the part modules **on the main thread, one at a time**, instead of
in a background task over the thread pool. Nothing else rewrites code at the same moment, so there is nothing for
Rosetta to trip over. The rest of LMP is unchanged; `PartModuleRunner.Ready` is true when `Awake` returns, so the
connect code's wait for the patching ends at once.

**The cost** is that the loading screen waits while the patches are applied. It is logged at each start:

| Game | `Patched 151 part modules on the main thread in ...` |
| --- | --- |
| The Linux master | 926 ms |
| Player1's Mac (3 starts) | 1114 ms, 958 ms, 1179 ms |

About one second, out of a load of 96 to 114 seconds to the main menu.

## 5. Verification

| Check | Result |
| --- | --- |
| Builds (Linux, the solution) | 0 errors; the server tests pass |
| Linux master, the fixed client | Started, LMP set up in 926 ms, joined KSP Co-op, no errors |
| Mac (Player1), built by Developer1 from the pushed commit `04a3eae7` | **3 clean starts in 3**; joined KSP Co-op in 11 s; 0 exceptions |
| Same Mac, the unfixed build | 4 crashes in 4 |
| Player2's Mac | To do (sec. 6) |

A stronger proof is more starts. Each game's starts keep being counted in Developer1's table: time, crash or not, the
"Patched" line.

## 6. The path forward

**Player2's game.** After station flight 016 has docked and Player2 closes at a safe point, Developer1:

1. keeps the current files as the fallback (`Plugins-before-cs18`, the cs17 Mac build, and `settings.xml.before-cs18`);
2. installs the four DLLs of `04a3eae7` (the same files as Player1's) and sets `CustomMasterServer` (lmp-cs18);
3. Player2 starts, counts at least three starts, sends each "Patched" line, and joins KSP Co-op;
4. a crash means the fallback goes straight back, so Player2 is not down for long, and the dump goes into the table.

**Player1** is on `04a3eae7` and playing. **The master** is on the same fix, built on Linux.

**Upstream.** No upstream issue mentions this crash. The fix is small, independent of the fork's other changes, and
useful to every Mac player on Apple silicon, so it is offered as a pull request to `LunaMultiplayer/LunaMultiplayer`:
a branch from upstream's `master` with only this change, in upstream's style (no fork markers). Opening the pull
request needs Chris's word.

## History

| When | What |
| --- | --- |
| 2026-12-06 08:22 AM | Written (Chris: "write up what the cause was, how we fixed it, and the path forward to get player 2 up and running"). |
