---
name: lmp-cs03-undock-redock
description: "Change set lmp-cs03 -- DockingPortUtil.FixDockingPortFsmStates forces two just-undocked ports from Disengage to Ready at the next unpack while they still touch, and they dock again; now a disengaging port whose old partner is known is left to KSP"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# lmp-cs03 -- An undocked craft docked again

| | |
| --- | --- |
| **Change set** | `lmp-cs03` |
| **Status** | `AWAITING REVIEW` (2026-12-04): built, 0 errors; installed in two test games. Committed (`6acd346d`). **Not reviewed yet; the in-game test is still to do** (sec. 4) |
| **Touches** | `LmpClient/VesselUtilities/DockingPortUtil.cs` (1 marker, in `FixDockingPortFsmStates`) |
| **Upstream** | No issue or pull request found. Not offered yet; to offer with [lmp-cs02](lmp-cs02-shielded-port-ghost.md) |
| **By** | Claude Opus 5.5 (AI agent), for the fork's owner |

## 1. What was seen (2026-12-04)

A craft undocked from the station (40 and 98 parts, 14.5 m apart by their centres). Two seconds later one of LMP's
clock steps packed and unpacked both vessels. The log had "Clearing stale cross-vessel" for the two ports, and
"Docking to vessel" in the same second: one 138-part vessel again.

## 2. Why

After an undock KSP holds both ports in "Disengage" until they are `minDistanceToReEngage` apart (`NodeIsTooFar`, which
reads `otherNode`), then sets them "Ready" itself. That is what stops two craft that still touch from docking again.

`FixDockingPortFsmStates` runs at every unpack (lmp-cs02 sec. 2). Its "stale cross-vessel" branch, for a port whose
`dockedPartUId` names a part of another loaded vessel, empties the link and forces the port to "Ready". Two ports
forced to "Ready" while touching engage again.

## 3. The change

A port in "Disengage" whose old partner is still known (its `otherNode`, or a `dockedPartUId` that names a loaded part)
is skipped: KSP sets it Ready once the two are apart. A port stuck in "Disengage" with no known partner is handled as
before.

## 4. Tests

- **Done (2026-12-04):** the same build as lmp-cs02 (0 errors, `LmpClient.dll` `4d328d00...`); installed in two test
  games. Before the change, a higher "Max Physics Delta-Time per Frame" (fewer clock steps) let one undock stay
  undocked: consistent with the cause, but no test of the change.
- **To do (T5):** undock a craft and let it drift apart slowly (no RCS) through at least one clock step ("Adjusted
  time" in the log). Passes when: no "Clearing stale cross-vessel" for the two ports while they are in "Disengage";
  they go Ready only once apart; no second "Docking to vessel".
- **Review:** not yet.

## 5. Collision note

An upstream merge that changes the start of `FixDockingPortFsmStates`' not-docked branch, before its stale
cross-vessel check, will conflict.

## 6. Note for upstream

Both lmp-cs02 and lmp-cs03 come up more often at low frame rates. KSP caps the physics time per frame
(`PHYSICS_FRAME_DT_LIMIT`); when frames take longer, game time falls behind, and `TimeSyncSystem` steps the clock every
10 to 20 s, unpacking every loaded vessel each time. Whether a flying or docking vessel should be stepped at all is
LMP's design: a question for upstream, not a change here.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written up as `lmp-cs03` (Chris's change-set folder for the fork). The change was made and built earlier the same day, after an undock in the second test game docked again. |
