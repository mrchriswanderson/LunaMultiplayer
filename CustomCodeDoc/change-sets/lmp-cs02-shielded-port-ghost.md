---
name: lmp-cs02-shielded-port-ghost
description: "Change set lmp-cs02 -- DockingPortUtil.FixDockingPortFsmStates takes a docked Clamp-O-Tron Shielded for a ghost and clears it at one unpack, then recovers it at the next, for as long as it is loaded, because the part has no referenceAttachNode; now the partner is looked for from the other port's side"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# lmp-cs02 -- A docked Clamp-O-Tron Shielded cleared at every unpack

| | |
| --- | --- |
| **Change set** | `lmp-cs02` |
| **Status** | `AWAITING REVIEW` (2026-12-04): built, 0 errors; installed in two test games. Committed (`6acd346d`). **Not reviewed yet; the in-game test is still to do** (sec. 4) |
| **Touches** | `LmpClient/VesselUtilities/DockingPortUtil.cs` (1 marker, in `FixDockingPortFsmStates`) |
| **Upstream** | No issue or pull request found. Not offered yet; to offer with [lmp-cs03](lmp-cs03-undock-redock.md) |
| **By** | Claude Opus 5.5 (AI agent), for the fork's owner |

## 1. What was seen (2026-12-04)

A craft (the stock Dynawing) docked by its nose port, a Clamp-O-Tron Shielded, to a station's bottom port. For the next
two minutes the docking game's log had "Clearing ghost docked state" for that port six times, and the pair "recovered"
six times, every 10 to 15 s. Only that port was ever cleared. In a cleared half KSP's `Undock` on the pair fails (the
Shielded port's `Undock` reads its own `otherNode`), and the server's copy held whichever half was sent last.

## 2. Why

`FixDockingPortFsmStates` is a Harmony postfix on `Vessel.GoOffRails`, so it runs at every unpack, and each of LMP's
clock steps (`TimeSyncSystem` steps the clock when it is more than 3.5 s out) packs and unpacks every loaded vessel.
It takes a port in a docked state with no partner found by `FindPartnerFromPartTree` for a ghost: the port is set to
"Ready", its `otherNode` and `dockedPartUId` emptied.

`FindPartnerFromPartTree` starts from the port's `referenceAttachNode`. The Clamp-O-Tron Shielded has none (its part
file has a bottom node and a surface node; the standard Clamp-O-Tron has `referenceAttachNode = top`), so from its side
the partner is never found. At the next unpack the station's port, whose own lookup does find the Shielded port, sets
its `otherNode` and `dockedPartUId`, and the not-docked branch recovers the pair. The unpack after that clears it again.

## 3. The change

Before a docked port is called a ghost, take the port named by its `dockedPartUId` in the same vessel, or its
`otherNode`, when that port's own `FindPartnerFromPartTree` finds this one. That is the check the method's not-docked
branch already makes before it recovers a pair, so a real ghost (no partner from either side) is still cleared.

## 4. Tests

- **Done (2026-12-04):** built with `lmp-cs01` and `lmp-cs03`: 0 errors, the same 3 warnings (`LmpClient.dll`
  `4d328d00...`); installed in two test games.
- **To do (T4):** a craft docks by a Clamp-O-Tron Shielded, then a few minutes with the clock steps. Passes when: no
  "Clearing ghost docked state" for that port in either game's log; the pair stays "Docked (docker)" and
  "Docked (dockee)" in the games and on the server; it undocks.
- **Review:** not yet.

## 5. Collision note

An upstream merge that changes `FixDockingPortFsmStates`' docked branch (around `FindPartnerFromPartTree(node)`) will
conflict.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written up as `lmp-cs02` (Chris's change-set folder for the fork). The change was made and built earlier the same day, after the second test game's log showed the port cleared six times. |
