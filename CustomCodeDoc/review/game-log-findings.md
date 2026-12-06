---
name: game-log-findings
description: "What the players' game logs showed on KSP Co-op after lmp-cs17 (2026-12-06) -- findings lmp-F10 (crew set missing for a second at the join), lmp-F11 (non-finite DiscoveryInfo in three of the server's vessel files), lmp-F12 (the manoeuvre-node log shows 0 m/s on every ADDED line), lmp-F13 (LMP restarts its network threads while the game quits), lmp-F14 (Mono JIT crashes at start under Rosetta)"
metadata:
  status: current
  owner: Chris
  written: 2026-12-06
---

# The players' game logs: findings

**What this is.** What Player2's review of its own `KSP.log` and `Player.log` found (2026-12-06, the run from 06:57
with the lmp-cs17 client, joined to KSP Co-op at 06:59), read against this fork's code. None is urgent.

**What this is not.** A fix: each is a finding until Chris decides.

## lmp-F10 -- Crew set missing for about a second at the join

At 06:59:27.97 to 28.00 KSP set Jebediah, Bill and Bob (aboard Station Core) and Valentina (aboard the splashed
Dynawing) "found assigned but no vessels reference him ... set as missing", then restored them 0.8 to 1.9 s later as
LMP loaded their craft. The likely order: LMP applies the kerbals ("Kerbals Synced!") before the vessels that hold them,
and KSP's roster check runs in between. Harmless in this run. **To look at**: whether it is behind the lab's "Not Enough
Crew (0/1)" with Bob aboard Station Core (Player2), and whether the roster check can be held until the vessels have
loaded.

**Worse than thought: it reaches the server (2026-12-06, 09:09 AM, Developer1's reading of Player1's 09:06:55 join; checked on
the server by Developer2).** LMP sends every kerbal status change to the server (`KerbalEvents.StatusChange` ->
`SendKerbal`; the kerbal-lock check only skips kerbals another player holds). So KSP's join-time roster check, which runs
at the Space Center before LMP has loaded the vessels, sends "Missing" for every crewed kerbal at every join, and only
KSP's restore when the kerbal's vessel loads sends "Assigned" back. At Player1's 09:06:55 join the restore came for Jeb,
Bill and Bob (Station Core) but **not for Valentina** (her splashed Dynawing loaded without a restore line), so **KSP
Co-op's server now stores Valentina Kerman as `Missing`** (`Universe/Kerbals/Valentina Kerman.txt`, saved 09:07:04 from
Player1; the other three `Assigned`, saved 09:07:06). Every game that joins now gets her as missing. A kerbal-safety
finding under Chris's first rule. **Not corrected yet** (Chris's word first). **Fix proposed for r2 (K1)**: the client
does not send a kerbal's change to `Missing` while the game is still loading the server's vessels at a join, or ever
for a kerbal that a server vessel lists aboard; and her server file put back to `Assigned`.

**The game and the server disagree (2026-12-06, 09:11 AM, Developer1, Player1's game read at 09:10, nothing changed).**
Player1's game has Valentina `assigned` on the splashed Dynawing (4 active kerbals, none missing), so KSP restored
her, but **silently**: no "Restoring assigned status" line, most likely in the Dynawing's proto load at 09:07:05, without
going through `KerbalEvents.StatusChange`, so no `SendKerbal` ran and the server keeps `Missing`. Whether the next
joining game puts her right depends on which restore path runs there. **K1 must cover the silent path too**: either no
`Missing` sent during the join load, or after each proto vessel load the kerbal is sent if its roster status differs
from what the server last had. The T8 check reads the roster after each join (`ksp_crew`) as well as the log lines.

## lmp-F11 -- Non-finite DiscoveryInfo in three of the server's vessel files

At every load the client logs `[LMP]: Sanitised 2 non-finite DiscoveryInfo value(s) on vessel <guid> (wire-input)` for
three vessels: Fuel Pod 007-01 (`53c2a377`), the splashed Dynawing (`da81d926`) and Dynawing 009 Probe (`dddc83c4`).
lmp-cs01 to lmp-cs03's sanitiser catches it each time, so nothing breaks, but the server's files keep the NaN or
infinity. **Proposed**: clean the three files once on the server (the values set to finite ones, as the sanitiser does),
after a backup and with the server stopped, on Chris's word. **Done 2026-12-06 07:18 AM** (Chris, form `linuxai01-1206-c7d2` Q2): KSP Co-op stopped, backed up (`backups/manual/coop-before-f11-20261206-0717.tar.gz`), `lifetime` and `refTime` set from `Infinity` to `1E+20` (the sanitiser's value, already in three other vessels) in the three files, 6 lines, nothing non-finite left; restarted with 11 vessels; the master's fresh load logs no "Sanitised" line.

## lmp-F12 -- The manoeuvre-node log shows 0 m/s on every ADDED line

`LMP_ManeuverNodes.log` (upstream's diagnostics, `VesselProtoEvents.WriteManeuverLog`) has `ΔV: 0.00 m/s` on all 54
ADDED lines, flight 015's de-orbit node (-50.2 m/s) included. Read in the code: the line is written on KSP's
`onManeuverAdded`, which fires when the node is **created**, before its ΔV is set (KSP makes a node with zero ΔV; the
bridge then sets it). The ΔV change itself is caught separately: `VesselProtoSystem` compares a signature of every
node's UT and ΔV (`GetManeuverSignature`) and sends the vessel when it changes. So the log misleads, the sync very
likely does not. **To check** in a two-player test: a node placed by one player shows its ΔV in the other's game.
**Possible fix**: also log an UPDATED line when the signature changes.

## lmp-F13 -- LMP restarts its network threads while the game quits

Player1's run of 06:56 ended in a native crash during the quit (`ksp_raw method=quit` at the main menu): `[AIBridge]
stopped`, `[UIApp] OnDestroy`, then `[LMP]: Send thread exited`, `Receive thread started`, `Send thread started`, then
`mono_arch_patch_callsite <- common_call_trampoline <- Thread:SleepInternal <- Task:InnerInvoke`. LMP starts its send
and receive threads again while the game is closing, and one of them dies in the JIT. Upstream code (not touched by
lmp-cs17). **To look at**: what restarts the threads after the disconnect at quit (`NetworkMain`), and stop it when the
application is quitting.

## lmp-F14 -- Mono JIT crashes at start under Rosetta (2 in 4 starts on 2026-12-06)

**Fixed (lmp-cs18 change 6).** The full account: [`lmp-F14-mac-start-crash.md`](lmp-F14-mac-start-crash.md).

Player2's start at 06:56 and Player1's at 07:02 died about 20 s in, just after `[LMP]: LMP Finished awakening`, in
`_platform_memmove$VARIANT$Rosetta <- mono_codegen <- mini_method_compile`, with a second thread in the same memmove;
the stack names no LMP type (a System's Singleton built by reflection, a framework `ThreadLocal` constructor).
Player1's 06:56 start, Player2's 06:57 start and Player1's 07:06 start were fine. The 07:02 crash had no other game
starting, so overlap does not explain it. **Not yet known**: whether it is new with the lmp-cs17 DLLs, which were built
on Linux (the earlier ones on the Mac): no log of earlier Mac starts survives (KSP overwrites its logs at each start,
cs39 request #12). **Ways to tell** (Chris's call): one game back on its `Plugins-before-cs17` for several starts; or
the same commit built on the Mac (needs the branch pushed) and compared.

**More, 07:13 (Player1's restart test).** Player1's starts on lmp-cs17: 06:56 fine, 07:02 crash, 07:06 fine, 07:09 crash
(26 s in), 07:10 fine; with Player2's 06:56, **3 crashes in 6 starts**. Player1's 07:09 crash (Developer1's reading: the 07:02 one has no managed frame) has the managed
stack: `LmpClient.Localization.LocalizationContainer:LoadLanguage -> LoadWindowTexts<T> -> XmlSerializer:Deserialize`
-> `mono_jit_compile_method -> mono_codegen -> _platform_memmove$VARIANT$Rosetta`. No `LmpClient.XmlSerializers.dll`
ships (old or new), so `XmlSerializer` writes and JIT-compiles its reader for each window's texts at run time, under
Rosetta, during the loading screen: much freshly generated code at once, the likeliest place for a Rosetta JIT fault.
lmp-cs17 does not touch the localization. **Chris's test** (form `linuxai01-1206-c7d2` Q1): the same commit built on
the Mac by Developer1, starts counted. **If it still crashes, ways out**: serializers made at build time (sgen, so
nothing is generated at run time), a plain XML reader for the localization files in place of `XmlSerializer`, or the
texts loaded after the loading screen. Loads were also slow on these starts (150 to 162 s against 71 s; "Loading
Systems: Elapsed time is 131.3 s").

**Parked for later (Chris, 2026-12-06 07:15: "document that and move on").** Developer1 keeps the evidence on the Mac
(private, outside every repo, `logs/lmp-F14/`): macOS's own crash reports (`~/Library/Logs/DiagnosticReports/`), each
crashed start's `KSP.log` and `Player.log`, the machine (macOS, chip, Rosetta, KSP's Mono), and one line per start
(time, game, crashed or not, which LMP build, another game starting or not), the Mac build's starts included. Debugging
resumes from that folder.

**Evidence collected, 07:19 (Developer1).** Kept privately, outside this repository, with a README of tables. The Macs: Apple silicon; KSP 1.12.5 is x86_64, so it always runs under Rosetta; Unity 2019.4.18f1, MonoBleedingEdge. **macOS wrote no
crash reports**: Mono's own handler prints the stack into `Player.log` and cannot write its crash file. The Linux build:
**3 crashes in 7 starts**, plus 1 crash in 2 quits. All three start crashes fault in the same place
(`_platform_memmove$VARIANT$Rosetta <- mono_codegen`, a second thread in the same memmove), but each was compiling
something different: a System's static constructor making a `ThreadLocal` (P2 06:56), no managed frame from Unity's
player loop (P1 07:02), and the run-time `XmlSerializer` of `LocalizationContainer.LoadLanguage` (P1 07:09). Three
different methods failing in one Rosetta copy routine points at Mono's code generator under Rosetta rather than at one
LMP method. The Mac build's starts are being counted in the same tables.

**The lead, 07:45 (Player1, the Mac build of lmp-cs18, start 1 crashed 18 s in).** This dump caught two threads at once.
A thread-pool worker in `PartModuleRunner.Awake`'s `Parallel.ForEach` was in `Harmony.Patch -> Memory.DetourMethod ->
GetFunctionPointer -> mono_jit_compile_method -> mono_codegen -> _platform_memmove$VARIANT$Rosetta`, and the main thread
was in `SendMouseEvents..cctor -> mini_method_compile -> mono_arch_patch_callsite`. In the code
(`LmpClient/ModuleStore/Patching/PartModuleRunner.cs`, upstream): `Awake` starts a `Task.Run` that applies Harmony
detours to every `PartModule` type in parallel, while the main thread goes on loading and JIT-compiling; only
`NetworkConnection` waits for it (`PartModuleRunner.Ready`). Code rewritten on several threads while another thread
compiles is the kind of thing Rosetta (which must re-translate rewritten x86 code) handles badly, and it fits all three
earlier stacks: each is the main-thread side of the same race, caught compiling a different method. The Mac build
crashing too (1 in 1) means the build machine is not the cause. **Proposed fix** (a fork change, Chris's word): apply the
patches on the main thread, one at a time, before the loading goes on (or at least without `Parallel.ForEach`); the cost
is a few seconds of loading, to be measured; then compare crash counts. `LmpBaseEvent.Awake` also uses
`Parallel.ForEach`, but it only creates objects (no code rewriting).

**Fix coded, 07:48.** Player1's Mac lmp-cs18 starts: **4 crashes in 4 starts** (07:44:39 to 07:46:57), each with a
worker thread in `PartModuleRunner`'s parallel Harmony patching. Change lmp-cs18 (6) patches the part modules on the
main thread, one at a time, and logs the time it takes (`Patched N part modules on the main thread in N ms`). It
builds with 0 errors on Linux and has not yet been started on a Mac. Patch for Developer1:
`lmp-cs18-F14-main-thread-patching.patch` (on top of lmp-cs18). Player1's game rolls back to the cs17 Mac build in the
meantime.

**Fixed, confirmed on a Mac (08:15, Player1).** The checked-in build `04a3eae7` (built by Developer1 from GitHub):
**3 clean starts in 3**, where the 07:42 build crashed in 4 of 4. `Patched 151 part modules on the main thread in 1114
ms`, `958 ms`, `1179 ms` (Linux: 926 ms); main menu 96 to 114 s after each start; joined KSP Co-op in 11 s, 0
exceptions. None of Player1's five crash dumps has a bridge frame: the cause was LMP's patching, not the bridge. Still
to watch: Player2's starts on the same build.

**Seen alongside, harmless.** Every start logs two `ADDON BINDER: Cannot resolve assembly: LmpCommon, Culture=neutral,
PublicKeyToken=null` errors just after LMP's DLLs load (cs17 and cs18, the Macs and the Linux master alike). KSP's
add-on binder checks references in alphabetical order, and `Lidgren.Network.dll` and `LmpClient.dll` come before
`LmpCommon.dll`; the bridge does not reference it. LMP works regardless (Player1, 08:13).

## lmp-F15 -- Looking at a craft cleans its docking state and sends it to everyone

Player2 (2026-12-06, lmp-cs17 Mac build, no crash). At 07:31:54 a switch to Fuel Depot 01 from the Tracking Station,
only to look, logged `Clearing ghost docked state on Fuel Depot 01 part (flightID 307262465) fsm='PreAttached' ...` and
`Cleaning stale metadata on Fuel Depot 01 part (flightID 428112501) fsm='Ready' dockedUId=3640797883 otherNode=null`.
Player1's game then reloaded Fuel Depot 01 (07:32:00), and Station Core after Player2's switch there (07:32:53). Part
counts did not change. The cleanup is in `LmpClient/VesselUtilities/DockingPortUtil.cs` (upstream, with lmp-cs02 and
lmp-cs03 changes). **To look at**: whether the same ghost state is cleared again at every look (then the cleaned state
is not saved back to the server), and whether a look alone should send the craft at all.

## lmp-F16 -- Jeb's and Bill's seats swapped on Station Core against the roster

Player2, at 07:32:47 (KSP's "Flight State Captured" during the switch): `[Protocrewmember]: Instance of crewmember Bill
Kerman in part mk1-3pod on Station Core did not match instance of Jebediah Kerman on crew roster. (Stored index:
Jebediah Kerman)`, and the same with the names swapped. Likely since Bill boarded again after his EVA (bridge F67, cs40),
perhaps through LMP's crew sync. KSP carries on. **To look at**: whether LMP's vessel proto keeps each kerbal's seat
index through EVA and boarding. It matters for the crew rotation coming up (Chris's rule: always save every kerbal).

## History

| When | What |
| --- | --- |
| 2026-12-06 09:11 AM | lmp-F10: Player1's game restored Valentina silently (no log line, no send); game and server disagree. K1 widened to the silent path. |
| 2026-12-06 09:09 AM | lmp-F10 reaches the server: the join-time "set as missing" is sent; Valentina stored as Missing on KSP Co-op since Player1's 09:06:55 join. Fix proposed for r2 (K1). |
| 2026-12-06 08:17 AM | lmp-F14 fixed: 3 clean starts in 3 on the Mac with `04a3eae7` (patching 958 to 1179 ms); no bridge frame in any crash. |
| 2026-12-06 07:48 AM | lmp-F15 (docking state cleaned and the craft sent when only looked at) and lmp-F16 (Jeb's and Bill's seats swapped on Station Core), from Player2's log review. |
| 2026-12-06 07:48 AM | lmp-F14: the Mac cs18 build crashed 4 in 4; the fix (main-thread patching, lmp-cs18 (6)) coded and sent to Developer1 to build. |
| 2026-12-06 07:45 AM | lmp-F14 lead (Player1): Harmony patching in parallel worker threads (`PartModuleRunner.Awake`) while the main thread compiles; the Mac build crashes too (1 in 1); a fix proposed. |
| 2026-12-06 07:19 AM | lmp-F14: the evidence folder and what it shows (no macOS crash reports; three different methods, one Rosetta fault). |
| 2026-12-06 07:19 AM | lmp-F11 fixed on KSP Co-op (the three files cleaned after a backup). |
| 2026-12-06 07:15 AM | lmp-F14 parked (Chris): Developer1 keeps the Mac's crash reports, logs and a table of starts for later. |
| 2026-12-06 07:14 AM | lmp-F14: 3 crashes in 6 starts; both of Player1's in `LocalizationContainer.LoadLanguage`'s run-time `XmlSerializer`; the ways out if the Mac build does not help. |
| 2026-12-06 07:07 AM | lmp-F13 (threads restarted at quit) and lmp-F14 (JIT start crashes under Rosetta) from Developer1's review of both Mac games. |
| 2026-12-06 07:06 AM | Written from Player2's log review (lmp-cs17 run of 06:57): lmp-F10 to lmp-F12. |
