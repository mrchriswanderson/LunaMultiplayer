---
name: lmp-cs12-craft-audit
description: "Change set lmp-cs12 (a design, not coded) -- the server logs who changes and removes craft, with part names: a warning when a game sends a craft's parts it perhaps should not (the part count differs from the stored copy without a dock or undock that explains it, or the sender holds none of the craft's locks), part names grouped on every removal line (lmp-cs09's sweep and /dekessler list and <id>, /clearvessels, /nukeksc, the craft audit log), and the server's own removals in the audit log; log only, nothing refused; builds on lmp-cs09"
metadata:
  status: current -- a design, not coded
  owner: Chris
  written: 2026-12-05
---

# lmp-cs12 -- Who changes and removes craft, with part names (server, log only)

| | |
| --- | --- |
| **Change set** | `lmp-cs12` |
| **Status** | `IN PROGRESS` (2026-12-05): a design, not coded. Branch `lmp-cs12-craft-audit`, from `lmp-cs09-dekessler-surface` (`1f2b119e`), no commits |
| **Touches (planned)** | Server only. New: `Server/Log/CraftAudit.cs` (1 marker), `ServerTest/CraftAuditTest.cs` (1). Changed: `Server/Message/VesselMsgReader.cs` (4), `Server/System/Vessel/VesselDataUpdater.cs` (1), `Server/Log/CraftCreationAndRemovalLog.cs` (3), `Server/Command/Command/DekesslerCommand.cs` (4, after `lmp-cs09`'s 7), `Server/Command/Command/ClearVesselsCommand.cs` (1), `Server/Command/Command/NukeCommand.cs` (2). The full Fork Change Notes entry goes in `CraftAudit.cs` |
| **Depends on** | `lmp-cs09` (its `/dekessler list`, `<id>` and sweep lines). Parts 2 and 3 for `/clearvessels`, `/nukeksc` and the audit log do not need it |
| **Upstream** | Not offered (sec. 10) |
| **Approved** | Chris, 2026-12-05: "New designs: should I write lmp-cs11 and lmp-cs12 ... Yes"; "Part names in the lmp-cs12 design: should deletion lines list the parts by name? Yes"; "adding part names to /dekessler list ... Yes" |
| **By** | Claude Opus 5.5 (AI agent), for the fork's owner |

## 1. Why

1. **A stale copy goes unseen.** On 2026-12-04 one game held a 138-part copy of the shared station in place of the
   server's 40-part one (`lmp-cs11`). The server stores whatever proto a game sends, so the first proto of that copy to
   reach it (a dock to it, a flight started on it, an undock from it) would have replaced the real station for
   everyone, with no line in any log. A line that says "40 -> 148 parts, from game A, after a dock that should have
   made 50" shows it at once. **Nothing is refused**: Chris decides later, from how often it fires, whether to refuse
   such protos.
2. **Removal lines say how many parts, not which.** `lmp-cs09`'s sweep lines and `/dekessler list` give "1 part(s)";
   the audit log gives only the name and the reason. To know whether a removed piece was a spent decoupler or a solar
   panel someone meant to fetch, the part names are needed (Chris: "should deletion lines list the parts by name? Yes").
3. **The server's own removals are missing from the audit log.** The audit log exists "so server operators can
   troubleshoot missing/re-appearing ships", but the debris sweep, `/clearvessels` and `/nukeksc` write nothing to it.

## 2. What LMP has (read on `lmp-cs09-dekessler-surface`, 2026-12-05)

| | |
| --- | --- |
| **A proto from a game** | `VesselMsgReader.HandleVesselProto` (lines 114 to 141): drops it if the craft is on the kill list or empty; writes a "created" audit line for a craft the store does not have; then `VesselDataUpdater.RawConfigNodeInsertOrUpdate` (`VesselDataUpdater.cs` lines 43 to 72) parses it into a `Vessel` on a `Task.Run`, checks `ModControl`, and stores it under a per-craft lock. **No lock is looked at.** Position, update and resource messages are stored the same way (`VesselMsgReader.cs` lines 36 to 52); only a removal checks the Control lock (line 90). The games coordinate the locks among themselves (`lmp-cs11` sec. 3) |
| **The server's locks** | `Server/System/LockSystem.cs` keeps every game's locks; `LockSystem.LockQuery` (LmpCommon's `LockQuery`) answers `ControlLockBelongsToPlayer`, `UpdateLockBelongsToPlayer`, `UnloadedUpdateLockBelongsToPlayer`. A game holding a craft's Control lock also takes its Update and UnloadedUpdate locks (the client does it) |
| **Dock, undock, decouple** | `VesselCoupleMsgData` names the dominant craft (`VesselId`) and the weak one (`CoupledVesselId`); `HandleVesselCouple` (lines 192 to 217) relays it, writes "removed ... (Coupled/Docked)" for the weak craft and removes it. `VesselUndockMsgData` and `VesselDecoupleMsgData` name the craft and the new one (`NewVesselId`); the server only relays them (lines 72 to 80) |
| **The audit log** | `Server/Log/CraftCreationAndRemovalLog.cs` (upstream, LMP 0.29.1), written to `logs/audit/CraftCreationAndRemoval.txt`, new at each server start. One line per event: `[Timestamp UTC] Vessel <GUID> (<Name>) created/removed by player <Player> (<Reason>)`. Called only from `VesselMsgReader`: `LogCreated` (line 136), `LogRemoved` for a game's removal (line 105) and for the weak craft of a couple (line 207). Nothing in our code or tools parses it |
| **The stored parts** | Each stored `PART` has its `name` field (`Part.Fields`, e.g. `dockingPortLarge`); upstream reads it for `ModControl` (`VesselDataUpdater.cs` line 55). **No titles:** a part's title comes from its `.cfg` in the game's `GameData`, which the server does not have (`lmp-cs09` sec. 3: "the server knows a body by name only"; the same holds for parts) |
| **The log level** | `LogSettingsDefinition.LogLevel` is `Debug` by default, so Debug lines are written unless the operator sets `Normal` |

**Removals without an audit line** (every caller of `VesselStoreSystem.RemoveVessel`):

| Path | Where | Audit line today |
| --- | --- | --- |
| A game removes a craft (recovery, termination, revert, destruction) | `VesselMsgReader.HandleVesselRemove`, line 105 | Yes, with the game's reason |
| A couple: the weak craft | `VesselMsgReader.HandleVesselCouple`, line 207 | Yes, "Coupled/Docked" |
| The debris sweep: `AutoDekessler` (`CheckTimer`), `/dekessler`, the in-game admin window (`AdminMsgReader.cs` line 39 runs `/dekessler` with no argument); in `All` mode, on the surface, or over `MaxDebris` | `DekesslerCommand.RunDekessler` -> `RemoveDebris` (line 221) | **No** (the main log has "Removing debris vessel: ...") |
| `/dekessler <id>` | `DekesslerCommand.RemoveOne` -> `RemoveDebris` | **No** |
| `/clearvessels <type> <situation> <splashed> <name>` | `ClearVesselsCommand.RunRemove`, line 76 | **No** (main log: "Removing vessel: <id>") |
| `/nukeksc`, `AutoNuke` (`CheckTimer`), the admin window (`AdminMsgReader.cs` line 44) | `NukeCommand.RunNuke`, line 49 | **No** (main log: "Removing vessel: <id> from KSC") |

## 3. The change (planned)

### 3.1 A warning when a game sends a craft's parts it perhaps should not

In `HandleVesselProto`, at receipt, the sender's locks on the craft are noted (Control, Update, UnloadedUpdate) with
its name, the proto's reason and its `ForceReload` flag. `RawConfigNodeInsertOrUpdate` gets them as an optional
argument; after its own parse and `ModControl` check, under its per-craft lock and before it stores the new copy, it
compares the stored copy with the new one (`CraftAudit.CheckProto`). No second parse; a fault in the check is caught
and logged, and the store write goes on.

The server also remembers, for 60 s, each **couple into a craft** (the parts of the dominant and the weak craft, read
from the store before the weak one is removed) and each **undock or decouple** of a craft. A part-count change
**matches** when, within those 60 s, a couple made the new count (the stored count plus the parts of one, or all, of
the craft coupled into it), or an undock or decouple came before a lower count. It **contradicts** when such a message
came but the count does not fit.

| Sender's locks at receipt | Part count against the stored copy | A couple, undock or decouple in the last 60 s | Line | Also in the audit file |
| --- | --- | --- | --- | --- |
| (no stored copy) | first proto | - | Nothing new: upstream's "created" line | Yes, as today |
| Control, Update or UnloadedUpdate | same | - | None | No |
| None of them | same | - | Debug, at most once per craft and player in 10 minutes | No |
| Control | changed | matches | Debug | No |
| Control | changed | none | Info | Yes |
| Update or UnloadedUpdate only, or none | changed | matches | Info | Yes |
| Update or UnloadedUpdate only, or none | changed | none | **Warning** | Yes |
| Any | changed | contradicts | **Warning** | Yes |
| Any, the proto has `ForceReload` | changed | none or contradicts | **Warning** | Yes |

**Why these thresholds:**

- **Locks alone do not catch a stale copy.** In the case seen, the game with the stale copy held the station's Update
  lock as LMP's rules give it (`lmp-cs11` sec. 3). What gives it away is the count: a dock that should make 50 parts,
  a proto with 148. So a count that contradicts a dock is a warning whoever sends it.
- **60 s:** the joined or split craft's proto follows its couple or undock within half a second (LMP's delayed send,
  `lmp-cs01` points 5 and 7); 60 s covers a slow network, a game busy loading a scene or a slow serializing thread,
  and is short enough that a change minutes later is not excused.
- **Exact arithmetic:** KSP's couple keeps every part of both craft. Two docks within the 60 s are allowed for by
  accepting one or all of them.
- **A flown craft's unexplained change is Info, not Warning:** a craft in flight loses parts to crashes and heat with
  no decouple message, and the flier's copy is the live one.
- **`ForceReload` raises it to Warning:** a forced proto makes every game rebuild the craft from this copy; at the
  start of a flight (the usual forced send, "Flight ready") the count should match the server's. A game that switches
  to its stale copy sends exactly that.
- **10 minutes for the same-count, no-lock line:** LMP sends protos on many events (science, crew boarding, EVA
  construction, manoeuvre nodes); with the default log level Debug, the limit keeps it to a few lines an hour per craft
  while still showing who touches what.
- **The client's reason string is shown, never used for the level:** it is free text from the game.

**The lines** (from a sketch; ids shortened):

```text
Craft 1a2b3c4d-... "Station Core": 40 -> 148 parts from Player1 (holds Update, UnloadedUpdate; not Control), "Parts coupled (joined vessel)"; contradicts a couple from Player1 6 s ago that made 50; added 32x dockingPortLarge, 16x largeAdapter2, 14x Mk1FuselageStructural, 12x largeAdapter, 8x largeSolarPanel, 6x crewCabin, 4x HighGainAntenna, 4x stationHub, +3 more names (12 parts); removed none
```

```text
[2026-12-05 18:30:12] Vessel 1a2b3c4d-... (Station Core) parts changed by player Player1 (Parts coupled (joined vessel)) [40 -> 148 parts; Update, UnloadedUpdate, not Control; contradicts a couple 6 s ago that made 50; added 32x dockingPortLarge, ..., +3 more names (12 parts); removed none]
```

The first is the main log (Warning); the second the audit file, a new action "parts changed". The added and removed
names are the difference between the two copies' name counts, each bounded as in 3.2.

### 3.2 Part names, grouped, on every removal line

`CraftAudit.PartNames(vessel)`: the stored copy's part `name` fields counted, most first, then by name (ordinal),
the first **8** names written, the rest summed: `2x solarPanels4, 1x probeCoreOcto2`, or, for the 102-part example
station in `ServerTest/XmlExampleFiles/BigVessel.txt`:

```text
32x dockingPortLarge, 16x largeAdapter2, 14x Mk1FuselageStructural, 12x largeAdapter, 8x largeSolarPanel, 6x crewCabin, 4x HighGainAntenna, 4x stationHub, +3 more names (6 parts)
```

A part with no `name` counts as `unknown`; a craft with no parts gives `no parts`. Names, not titles: the server has
no part titles (sec. 2).

| Line | Today | With `lmp-cs12` |
| --- | --- | --- |
| `lmp-cs09`'s sweep, `RunDekessler` (lines 90 and 111) | `Removing debris vessel: <id> ("<name>", ..., 1 part(s), ...)[ -- over MaxDebris N]` | The same, then `; parts: 1x solarPanels4` |
| `/dekessler list`, `ListDebris` (line 166) | `<id> "<name>", ..., <fate>` | The same, then `; parts: ...` (Chris: "adding part names to /dekessler list ... Yes") |
| `/dekessler <id>`, `RemoveOne` (line 212) | `Removing debris vessel: <id> (...)` | The same, then `; parts: ...` |
| `/clearvessels`, `RunRemove` (line 74) | `Removing vessel: <id>` | `Removing vessel: <id> ("<name>", N part(s): ...)` |
| `/nukeksc`, `RunNuke` (line 47) | `Removing vessel: <id> from KSC` | `Removing vessel: <id> ("<name>", N part(s): ...) from KSC` |
| The audit log, every "removed" line | `... removed by player <p> (<reason>)` | The same, then ` [N part(s): ...]` |

`Describe` (used in `lmp-cs09`'s refusals and keep messages too) is left as it is: the names are added at the five
call sites only, so `lmp-cs09`'s tests keep passing unchanged.

### 3.3 The server's own removals in the audit log

`DekesslerCommand.RemoveDebris` gets the reason and writes the audit line (name and part names read before the craft
is removed), as `ClearVesselsCommand.RunRemove` and `NukeCommand.RunNuke` do for theirs. The player is the server
(question 3, sec. 11).

| Removal | Reason in the audit line |
| --- | --- |
| Sweep, `DekesslerMode All` | `AutoDekessler sweep: DekesslerMode All`, or `/dekessler sweep: DekesslerMode All` |
| Sweep, debris on the surface (`SurfaceOnly`) | `AutoDekessler sweep: on the surface`, or `/dekessler sweep: on the surface` |
| Sweep over the limit | `AutoDekessler sweep: over MaxDebris 200`, or `/dekessler sweep: over MaxDebris 200` |
| One piece by its id | `/dekessler <id>` |
| `/clearvessels` | `/clearvessels <type> <situation> <splashed> <name>`, the arguments as given |
| `/nukeksc` | `/nukeksc`; `AutoNuke` from the timer (`RunNuke` learns which, as `RunDekessler` does in `lmp-cs09`) |

`/dekessler` and `/nukeksc` include the in-game admin window, which runs the same command; the main log's Debug line
"<player>: Requested a dekessler" (`AdminMsgReader.cs` line 38) names who asked.

## 4. Files and markers (planned)

| File | Marker | What |
| --- | --- | --- |
| `Server/Log/CraftAudit.cs` (new) | `lmp-cs12` (1) | `PartNames`, `PartDiff`, `HeldLocks`, `NoteCouple`, `NoteSplit`, `Explain`, `Classify`, `CheckProto` (returns the line it logged, for the tests), the 60 s notes and the 10-minute memory (concurrent dictionaries, pruned at each use), a clock the tests can set. The full Fork Change Notes entry |
| `Server/Message/VesselMsgReader.cs` (no byte-order mark) | (1) `HandleVesselProto` | The sender's locks, name, reason and `ForceReload` passed to the updater |
| | (2) `HandleVesselRemove` | The part names in its audit line, read before the removal |
| | (3) `HandleVesselCouple` | `NoteCouple` before the weak craft is removed; the part names in its audit line |
| | (4) the switch's `Decouple` and `Undock` cases | `NoteSplit` for the craft, then the relay as before |
| `Server/System/Vessel/VesselDataUpdater.cs` | (1) `RawConfigNodeInsertOrUpdate` | An optional sender argument; `CheckProto` under the per-craft lock, after `ModControl`, before the store |
| `Server/Log/CraftCreationAndRemovalLog.cs` (no byte-order mark) | (1) `LogRemoved` | An optional `parts` argument (upstream's calls unchanged); the line ends ` [N part(s): ...]` |
| | (2) `LogChanged` | New: the "parts changed" line |
| | (3) `WriteLine` and the header | The details in brackets; the `# Format:` line names "parts changed" and the brackets; an `internal` event with each line, for the tests |
| `Server/Command/Command/DekesslerCommand.cs` | (1) `RemoveDebris` | Takes the reason; writes the audit line |
| | (2) `RunDekessler` | The reasons; the part names on the sweep lines |
| | (3) `ListDebris` | The part names on each line |
| | (4) `RemoveOne` | Reason `/dekessler <id>`; the part names on its line |
| `Server/Command/Command/ClearVesselsCommand.cs` | (1) `RunRemove` | The audit line; name and part names on the console line |
| `Server/Command/Command/NukeCommand.cs` | (1) `CheckTimer`, `Execute` | Tell `RunNuke` whether the timer or a command runs it |
| | (2) `RunNuke` | The audit line; name and part names on the console line |
| `ServerTest/CraftAuditTest.cs` (new) | `lmp-cs12` | The tests (sec. 5) |

Each changed file gets the two-line marker at each spot and a Fork Change Notes entry (the footer's top too where the
file has none), as in [`../reference/code-comments-and-footer.md`](../reference/code-comments-and-footer.md). The
encoding stays as found: `VesselMsgReader.cs` and `CraftCreationAndRemovalLog.cs` have no byte-order mark, the
others have one; all are LF. No project file changes (both projects take every `.cs` file; `ServerTest` already sees
the server's `internal` members).

## 5. Tests

**ServerTest** (`ServerTest/CraftAuditTest.cs`, in `DekesslerCommandTest`'s style: the example vessels with lines
replaced or parts cut, the shared store and settings put back in `finally`, the server's locks released in
`TestInitialize` as `LockSystemTest` does). 39 pass today; with these, 50.

| Test | Checks |
| --- | --- |
| `TestPartNamesGroupedAndBounded` | `BigVessel.txt` (102 parts, 11 names) gives exactly the line in 3.2 |
| `TestPartNamesSmallAndEmpty` | `Vessel.txt` cut to 2 parts: two names, no "more"; no parts: `no parts`; a part without a name: `unknown` |
| `TestPartDiff` | `Vessel.txt` (18 parts) against itself cut to 10: "removed" names only, bounded; the other way round, "added" |
| `TestHeldLocks` | None; Update; UnloadedUpdate; Control with the two others, through `LockSystem.AcquireLock` |
| `TestClassifyTable` | Every row of the table in 3.1, `ForceReload` included |
| `TestCoupleMatches` | `NoteCouple` with a 40-part craft and a 10-part one in the store: 50 matches, 148 contradicts, 50 with the clock moved 61 s is "none" |
| `TestTwoCouples` | Two couples of 10 and 5 parts into a 40-part craft: 50, 45 and 55 match; 60 contradicts |
| `TestSplitMatches` | `NoteSplit`: 30 from 40 matches, 45 contradicts |
| `TestNoLockRepeatLimited` | Same count, no lock: a Debug line, then nothing within 10 minutes, then a line again |
| `TestServerRemovalsAudited` | In a temporary data folder: `/dekessler` in `SurfaceOnly` with `MaxDebris`, `/dekessler <id>`, `/clearvessels Debris * * *`, `/nukeksc` on a craft at the launch pad; the audit lines (through the test event) name the server as player, the reasons of 3.3 and the part names; the store as expected |
| `TestAuditLineFormat` | `LogRemoved` without parts writes upstream's line exactly; with parts it adds ` [3 parts: ...]`; `LogChanged`'s line |

**A harness** outside the fork, as for `lmp-cs09`: `/dekessler list` and a sweep on a dozen stored craft, to read the
main-log lines with their part names (LunaLog's output is not captured in ServerTest).

**On our test server, after a deploy** (with nobody playing for the restart): a dock between the two games (one Info
line, matching); a staging in flight (Debug only); `/dekessler <id>` on a debris piece (an audit line with the server,
the reason and the names); then a week of normal play, counting the Warning lines, before Chris decides whether to
refuse such protos.

## 6. Decisions and not taken

- **Log only.** No proto, removal or lock is refused or changed.
- **The check sits where the parse already is** (`RawConfigNodeInsertOrUpdate`), so no proto is parsed twice; the
  locks are read at receipt, the moment that matters.
- **One `N` = 8 for every line** (question 2). The audit line's brackets keep upstream's prefix as it was.
- **Every Info and Warning line also goes to the audit file**, so that it is the one place that says who changed,
  created and removed what. Debug lines stay in the main log.
- **Not taken:** part names on the "created" lines (the name there is read from the raw text before the parse; it
  would mean logging creation from the updater instead; can follow); part titles (the server has no part data);
  checking position, update or resource messages (they carry no part list; the position flow is many lines a
  second); refusing anything; a setting to turn the warnings off (they are log lines; `LogLevel Normal` hides the
  Debug ones).

## 7. Risks

| Risk | What happens, and what limits it |
| --- | --- |
| Legitimate changes at Warning | EVA construction on a craft nobody flies; parts lost by a loaded craft nobody flies (a crash, heat). Rare; the line gives the game's reason ("EVA construction: part attached"), so it reads as what it is |
| Protos stored out of order | Upstream parses each proto on its own `Task.Run`; two quick protos for one craft can be stored in either order, and the second compared with the wrong copy. A spurious line at worst |
| Locks changing in flight | Locks are read when the proto arrives; another game's lock message can land between. Log only |
| Log volume | Debug lines with the default log level; the frequent case is limited to once per craft and player in 10 minutes. A big sweep writes one audit line per piece, by design (the file is new at each start) |
| Memory | The 60 s notes and the 10-minute memory are pruned at each use; bounded by the craft count |
| A fault in the check | Caught and logged; the store write goes on |
| The audit line's format | Longer lines; upstream's prefix unchanged. Nothing of ours parses the file (searched in this fork and in our KSP AI Bridge fork) |

## 8. Seen, not changed

`NukeCommand.RunNuke`'s test reads `landed == true && landedAt contains "ksc" || landedAt contains "runway" ||
landedAt contains "launchpad"`: by C#'s precedence the landed test applies to the KSC name only. Whether that ever
matters depends on whether KSP clears `landedAt` when a craft lifts off (not checked). Left as it is here; a finding
to number and look into separately.

## 9. Collision note

An upstream merge that touches `VesselMsgReader.HandleVesselProto`, `HandleVesselRemove`, `HandleVesselCouple` or the
switch's `Decouple` and `Undock` cases, `VesselDataUpdater.RawConfigNodeInsertOrUpdate`,
`CraftCreationAndRemovalLog` (its `LogRemoved`, `WriteLine` or header), `ClearVesselsCommand.RunRemove` or
`NukeCommand` will conflict. The audit log came with LMP 0.29.1, and upstream changed it four times in June and July
2026 (its subfolder, its writer); it may change again. `DekesslerCommand.cs` is already mostly `lmp-cs09`'s; a merge there is by hand anyway.
`grep -rn "FORK: lmp-cs12" --include=*.cs .` will list the 17 markers.

## 10. Offering it upstream

Chris decides; nothing is filed. Parts 2 and 3 fit the audit log's own purpose ("missing/re-appearing ships") and
could be offered as they are for upstream's commands: the part names on the removal lines, and audit lines for
`/clearvessels`, `/nukeksc`, `AutoNuke` and upstream's own `/dekessler` (without `lmp-cs09`). Part 1 is better
offered after a few weeks of seeing how often it fires, with the counts. Each step on Chris's word, through a clean
branch from upstream's `master` and a pull request in our fork first
([`../reference/fork-pull-requests.md`](../reference/fork-pull-requests.md)).

## 11. Open questions for Chris

1. **The levels and thresholds of 3.1** (60 s, exact arithmetic, 10 minutes, Info for a flown craft's unexplained
   change). Recommendation: take them as they are, and look again after a week of logs.
2. **How many part names per line.** Recommendation: 8 everywhere; a debris piece rarely has more than 3 kinds, and a
   station's 8 commonest names say what it is.
3. **The player named on the server's removals.** The brief says "server"; a player may be called `server` (names are
   compared case-sensitively, and only `Initial` and the `ConsoleIdentifier` setting are reserved). Recommendation:
   use the `ConsoleIdentifier` (by default `Server`), the name the server already uses for its console's chat and
   that no player can take.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Written as a design (Chris, 2026-12-05: "New designs: should I write lmp-cs11 and lmp-cs12 ... Yes"; "Part names in the lmp-cs12 design: should deletion lines list the parts by name? Yes"; "adding part names to /dekessler list ... Yes"), from LMP's server code on `lmp-cs09-dekessler-surface` and the stale copy of `lmp-cs11`. Not coded. |
