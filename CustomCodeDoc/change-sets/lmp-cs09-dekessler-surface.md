---
name: lmp-cs09-dekessler-surface
description: "Change set lmp-cs09 -- the server's debris sweep (/dekessler and AutoDekessler) can keep the debris still in space (DekesslerMode SurfaceOnly; All, the default, is upstream's behaviour), cap it (MaxDebris: coming down first; with DebrisNearKm, far from every station before near one; then the fewest parts, then the oldest; never kept, loaded or useful pieces), and has commands to find and keep what matters: /dekessler list, keep, unkeep and <id>"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# lmp-cs09 -- The debris sweep can keep what is still in space, and cap it

| | |
| --- | --- |
| **Change set** | `lmp-cs09` |
| **Status** | `AWAITING REVIEW` (2026-12-04): built; ServerTest passes (39, 10 of them new; 2 scratch harnesses); the commands run in two harnesses (sec. 6). Committed on branch `lmp-cs09-dekessler-surface`, not pushed (from `lmp-cs07`'s `3b995614`). **Not deployed**: our test server needs its image rebuilt (sec. 5) |
| **Touches** | `Server/Command/Command/DekesslerCommand.cs` (7 markers), `Server/Settings/Definition/GeneralSettingsDefinition.cs` (3), `Server/Command/CommandHandler.cs` (1); new: `LmpCommon/Enums/DekesslerMode.cs` (1), `ServerTest/DekesslerCommandTest.cs` (1) |
| **Upstream** | Not offered yet. A clean branch would carry the same five files without the markers and footers |
| **By** | Claude Opus 5.5 (AI agent), on Chris's word |

## 1. What was seen

The server's `AutoDekessler` runs `/dekessler` every 0.5 minutes by default, and `/dekessler` removes every vessel
whose type is debris, wherever it is. In a flight on our test server a fairing opened in an 80 by 78.5 km orbit, and
its two halves were gone within a minute. And there was no way to see the debris before a sweep: `/vessel info` needs
a name or an id.

## 2. Why (Chris, 2026-12-04)

1. "I am thinking that debris in space, not resting on the planet is left until it comes to the surface. That should
   be an option and a way to look for items to clean up. Would that work for debris?" (passed on by the AI flying the
   main game, with a proposal). Chris chose "Build lmp-cs09": the setting, the list, removing one by its id.
2. "I understand maybe KSP client has a max 250 debris pieces per game, and if so when we look for debris we delete the
   smallest debris to keep to 200 ... What do you think, also as the Player1 and Player2 what they think." Both AIs
   flying on the server agreed, with 200, and each found the same gap: a one-part piece someone means to keep (a panel
   to grab with the Klaw, a tank waiting for a tug) would go first. One proposed a keep list, the other exemptions
   (a docking port, stored charge, Vessel Naming) and removing what is coming down first. Chris chose "Cap + keep list
   + auto": all of it.
3. "We could also add a near rule that the farest items are delete first from anything like a core." Chris chose an
   orbit-based rule (the distance at a given moment changes from one sweep to the next), then: "Might make more sense
   than part count." and "Ask the Player1 and Plyer2, then a broken solar panel would be retrivable." Both AIs agreed
   that nearness should come before part count and that only craft of type Station should count as a core (other
   craft come and go). The AI flying the second game proposed ranking the far pieces by what a tug would spend to
   fetch them; the AI flying the main game asked for each piece's gap to the station in the list. Both are in.

**The catch, told to Chris before he chose:** stock KSP has no orbital decay, and a vessel on rails has no drag. Debris
whose periapsis is above the atmosphere never comes down by itself; with `SurfaceOnly` it stays until someone removes
it, a sweep over `MaxDebris` takes it, or it is flown down.

## 3. What LMP and KSP already had

| | |
| --- | --- |
| `DekesslerCommand.RunDekessler` (LMP, `8550d29a`) | Removes every vessel of type debris, tells every game, logs each id. Run by `/dekessler`, by the admin window in the game (`AdminMsgReader`, `Func(null)`) and by `CheckTimer` every `AutoDekessler` minutes (0 = off). It does not look at locks: a piece a game has loaded is removed too |
| The stored vessel | Its `sit`, `landed`, `splashed`, `lct` (launch time), kept up to date from the games' updates (`VesselUpdateDataUpdater`); its `ORBIT` (`SMA`, `ECC`, the body's `IDENT`); its parts with their modules, resources and `VESSELNAMING` (only where a player set it) |
| `/clearvessels <type> <situation> <splashed> <name>` | Already removes by situation, by hand. Its name matches any part of the name, so it can remove more than one |
| Body sizes | None: the server knows a body by name only |
| KSP's "Max Persistent Debris" | `settings.cfg` `MAX_VESSELS_BUDGET`, 250 by default. When KSP builds its save (`FlightState`'s constructor) and holds more craft than that, it leaves out craft that cannot be controlled ("Too many vessels in scene - skipping save for ..."); not by size. LMP never touches it, and a craft left out of a save is not removed from the server, which sends it back at the next join: **under LMP it trims each game's save, not the shared universe** |

## 4. The change

| File | Change |
| --- | --- |
| `LmpCommon/Enums/DekesslerMode.cs` (new) | `All = 0`, `SurfaceOnly = 1`, beside the other settings' enums. Only the server reads it |
| `Server/Settings/Definition/GeneralSettingsDefinition.cs` | `DekesslerMode` (default `All`), `MaxDebris` (default 0, no limit) and `DebrisNearKm` (default 0, off), after `AutoDekessler`, each with its comment in the file. The server writes them into `GeneralSettings.xml` at its next start, as it does every new setting (`SettingsBase.Load` saves the file) |
| `Server/Command/Command/DekesslerCommand.cs` | (1) `Execute`: no argument sweeps; `list`; `keep <id>`, `unkeep <id>`; anything else is a vessel id. (2) `RunDekessler`: the modes, `MaxDebris` and the keep list. (3) `ListDebris`. (4) `RemoveOne`. (5) `RemoveDebris`: upstream's removal and message, moved out of the loop unchanged. (6) The helpers. (7) The keep list |
| `Server/Command/CommandHandler.cs` | `/help`'s line names the commands and the settings |
| `ServerTest/DekesslerCommandTest.cs` (new) | Ten tests (sec. 6) |

**What a sweep does, in order:**

1. Debris on the **keep list** is left alone, in both modes.
2. `All`: every other piece is removed, as upstream does.
3. `SurfaceOnly`: debris **on the surface** (LANDED, SPLASHED or PRELAUNCH, or `landed`/`splashed` true) is removed,
   unless a game has it loaded (then at a later sweep).
4. `SurfaceOnly` with **`MaxDebris`** above 0: if the debris away from the surface (kept pieces included) is more than
   `MaxDebris`, pieces are removed until it is not, in this order: **coming down** first (flying, sub-orbital, or a
   periapsis in the atmosphere or below the ground); then, with **`DebrisNearKm`** above 0, the pieces **far from
   every station**, the costliest to fetch first, and the **near** ones last; then the **fewest parts**, then the
   **oldest launch**. Never a
   piece on the keep list, **loaded in a game** (its update or control lock is held), or **exempt**: a docking port, a
   part with stored charge, or a part with Vessel Naming. If those alone are over the limit, the log says so.

**The near rule** (`DebrisNearKm`): a station is a vessel of type Station that is not on the surface. For each piece,
the nearest station around the same body is found by orbit, not by where the two are at the moment: the **gap**
between their height ranges (0 when the ranges overlap) and the **angle between their orbits' planes**. A piece is
**near** when the gap is at most `DebrisNearKm` km and the angle at most 10 degrees; such a piece is removed last, so
a broken solar panel beside the station stays to be fetched. The far pieces go first, ordered by an estimate of what
a tug would spend to match the piece's orbit, `v * gap / 2a + 2v * sin(angle / 2)` (`v` the circular speed, `a` the
semi-major axis): a change of height and a change of plane on one scale. A piece around a body with no station is
far, and goes before the other far ones. The estimate leaves out the phasing a tug needs to reach the piece in its
orbit. With `DebrisNearKm` 0 (the default) none of this is used.

**The keep list** is `Universe/DekesslerKeep.txt`, one id per line with the vessel's name, written in one step. Kept
here, it goes into the server's and `lmp-runner`'s copies of the universe. An id whose vessel is gone is dropped at the
next sweep. Only the operator can change it (the server's console; `lmp-runner send`): an AI in a game cannot reach
the console, which is why the automatic exemptions come with it.

**A list** (`/dekessler list`, in the server's log; from a harness, ids shortened):

```text
Debris: 9 vessel(s), 8 away from the surface, 1 on the keep list. DekesslerMode SurfaceOnly, MaxDebris 4, DebrisNearKm 25, AutoDekessler every 0.5 min; 1 station(s)
b2000000-... "Battery stack", ORBITING at Kerbin, 2 part(s), Pe 120.0 km, Ap 130.0 km, stays up until removed; near Station Core: 19.0 km, 0.0 deg, about 30 m/s to match orbits; never removed by MaxDebris (stored charge)
c1000000-... "Broken Gigantor", ORBITING at Kerbin, 1 part(s), Pe 98.0 km, Ap 101.0 km, stays up until removed; near Station Core: same heights, 0.0 deg; on the keep list: never removed by a sweep
a3000000-... "Decoupler ring", ORBITING at Kerbin, 1 part(s), Pe 95.0 km, Ap 110.0 km, stays up until removed; near Station Core: same heights, 0.0 deg; removed only above MaxDebris, number 3 in line
a1000000-... "Fairing half A", ORBITING at Kerbin, 1 part(s), Pe 78.5 km, Ap 80.0 km, stays up until removed; near Station Core: 18.5 km, 0.0 deg, about 30 m/s to match orbits; removed only above MaxDebris, number 4 in line
a2000000-... "Fairing half B", ORBITING at Kerbin, 1 part(s), Pe 78.5 km, Ap 80.0 km, stays up until removed; near Station Core: 18.5 km, 0.0 deg, about 30 m/s to match orbits; removed only above MaxDebris, number 5 in line
d1000000-... "Low ring", ORBITING at Kerbin, 1 part(s), Pe 55.0 km, Ap 90.0 km, Pe inside the atmosphere; near Station Core: 8.5 km, 0.0 deg, about 14 m/s to match orbits; removed only above MaxDebris, number 1 in line
e1000000-... "Spent booster", LANDED at Kerbin, 3 part(s), on the surface; a sweep removes it
a4000000-... "Tilted ring", ORBITING at Kerbin, 1 part(s), Pe 98.0 km, Ap 101.0 km, stays up until removed; far from Station Core: same heights, 12.0 deg, about 468 m/s to match orbits; removed only above MaxDebris, number 2 in line
b1000000-... "Upper stage", ORBITING at Kerbin, 4 part(s), Pe 95.0 km, Ap 105.0 km, stays up until removed; near Station Core: same heights, 0.0 deg; removed only above MaxDebris, number 6 in line
```

What follows the place: `on the surface`; `coming down`; `escaping`; for ORBITING, `stays up until removed`, `Pe
inside the atmosphere` or `Pe below the surface`. Periapsis and apoapsis are heights above the surface, for the 17
stock bodies; for a body from a mod they are left out (and such a piece is never "coming down" by its orbit). The
station part says `near` or `far from` (just `from` with `DebrisNearKm` 0), the gap (`same heights` when the ranges
overlap), the angle, and the speed to match the orbits when it is 1 m/s or more; `no station around <body>` when
there is none.

**Decisions:**

- **`All` and `MaxDebris` 0 are the defaults**, so a server that takes this change behaves as before until its
  operator chooses (the keep list aside, which is empty until used).
- **An enum, not a true/false**, so a later mode fits the same setting.
- **Parts, not mass:** the server has part counts, not masses (it has no part data).
- **Near by orbit, not by position:** the gap between height ranges and the angle between planes change only when a
  craft burns, so a piece does not move in and out of "near" from one sweep to the next.
- **Only Station-type craft are cores:** a craft is made one with the game's Rename Vessel dialog, or the bridge's
  `ksp_vessels rename type=station`.
- **10 degrees for "near"**, with `DebrisNearKm` the operator's (25 on our server). The AI flying the second game
  suggested 3 degrees; it can be made a setting if 10 proves too wide.
- **Kept and exempt pieces count toward `MaxDebris`**: the limit is about how many craft the games carry.
- **`/dekessler <id>`** removes only debris, ignores the mode, and refuses a kept piece (unkeep it first).
- **At least 4 characters of an id**, refused when two ids start so.
- **The bodies' sizes in the code**, as the server has no body data (it already hard-codes Kerbin's day and year).
- **No log line for a sweep that changed nothing**: AutoDekessler runs every 30 s. A manual run always says what it
  did.

**Not taken:** keeping debris by age; other craft than stations as cores; the distance at the moment; a name changed
from KSP's "... Debris" as an exemption (under LMP a game can rename only the craft it flies, and debris cannot be
flown); bodies from mods; any change to the client.

## 5. Using it (an operator)

1. Deploy a server with this change. Our test server runs in `lmp-runner`'s Docker image (`lmp-cs07`): the image must
   be rebuilt from a branch that has `lmp-cs09` and the container restarted, with nobody playing. At its first start
   the server adds `DekesslerMode` (`All`), `MaxDebris` (0) and `DebrisNearKm` (0) to `GeneralSettings.xml`.
2. `lmp-runner send /changesettings GeneralSettings DekesslerMode SurfaceOnly`, then
   `lmp-runner send /changesettings GeneralSettings MaxDebris 200` and
   `lmp-runner send /changesettings GeneralSettings DebrisNearKm 25` (in Docker: `docker compose exec lmp-server
   lmp-runner send ...`), then `lmp-runner restart` with nobody playing: settings are read at start only.
3. `lmp-runner send /dekessler list`; the answer is in the server's log. `/dekessler keep <id>` before a piece is
   wanted (a Klaw target, a payload); `/dekessler unkeep <id>` after; `/dekessler <id>` removes one.

**`MaxDebris` against each game's 250:** KSP counts every craft in a game's save (stations, planes, flags, kerbals on
EVA), and leaves debris out of that game's save above it. 200 leaves room for about 50 other craft. Setting
`MAX_VESSELS_BUDGET = -1` in a game turns its own limit off (KSP's code tests for -1; not tried); not needed while the
server keeps under it.

## 6. Tested (2026-12-04, macOS, .NET SDK 11 building the .NET 10 projects as `lmp-runner`'s build does)

| Test | Result |
| --- | --- |
| The server built (Release) | 0 errors; no warning from the changed files |
| ServerTest (`DOTNET_ROLL_FORWARD=Major`, as only the .NET 11 runtime is installed) | 39 passed: upstream's 27, the 10 new (`IsSwept` in both modes, on the surface, falling, other types, `Describe` and `IsComingDown` in each case, `ExemptReason` for charge, port and Vessel Naming, `CapOrder` without the near rule, `NearestStation` (a 1 km gap gives 1.6 m/s, 1 degree 39 m/s; two 20-degree planes 90 degrees apart make 28 degrees; no station at the Mun), `CapOrder` with it and with it off, and the keep list with a capped sweep through `Execute`, file read back), and 2 harnesses |
| Harness 1, outside the fork: six vessels, `Execute` as the console calls it | `list` in both modes; the `SurfaceOnly` sweep removed the landed and splashed debris and kept the rest, with a count; the refusals (too short, two ids, not debris, unknown); one removed by its first characters (upper case) and one by its full id; `Execute(null)` (the admin window); `All` removed the rest |
| Harness 2, outside the fork: nine debris vessels and a station core (Pe 98.5, Ap 101 km), `SurfaceOnly`, `MaxDebris` 4, `DebrisNearKm` 25 | As in the list above. The sweep removed the landed booster, then over the limit the low ring (coming down), the tilted ring (far: 12 degrees), the decoupler ring and one fairing half (near, 1 part, oldest first), and kept 4: the battery stack (exempt), the kept panel, the other half and the upper stage. Removing the kept panel by its id refused; the keep file held its id and name; unkeep, and unkeep again refused ("No kept vessel's id") |
| The settings in `GeneralSettings.xml` | Written with their comments after `AutoDekessler`; `SurfaceOnly` read back; a file without them (an older server's) read as `All` |

**Not tested yet:** a real server's console (the command's input path is upstream's, unchanged), the timer in a
running server, the lock test with games connected, and our test server. To do at the deploy: `list` with real
debris; a sweep in `SurfaceOnly` with a fairing in orbit; `keep` on a piece, then a sweep under a low `MaxDebris`; a
piece near a game's craft left alone; `DebrisNearKm` with the station core in orbit.

## 7. Left, and not known yet

- **`sit` is as last reported.** The server's copy changes only when a game sends an update for the vessel (the game
  holding its update lock). Debris nobody is near keeps its last situation.
- **A removal while a game is in the editor** (raised by the AI flying the second game): LMP's editor path writes
  craft into the game's saved state (see our KSP AI Bridge fork's `reference/lmp-stale-copy-after-revert.md`). If a
  removal does not take the piece out of that state, a revert to the editor could bring it back in that game. To be
  covered by the stale-copy fix's tests.
- **KSP's own debris rules** (the 250, its removal of vessels low in an atmosphere while on rails) act in each game,
  not on the server.

## 8. Collision note

`DekesslerCommand.cs` is mostly rewritten around upstream's loop: an upstream change to it means merging by hand. The
settings are three properties after `AutoDekessler`; the help line one string. `grep -rn "FORK: lmp-cs09"
--include=*.cs .` lists the 13 markers.

## 9. Offering it upstream

A clean branch from `upstream-master` with the five files, no markers or footers, and a pull request in our fork
first ([fork-pull-requests](../reference/fork-pull-requests.md)), each step on Chris's yes. `lmp-cs10` (the web page's
AutoNuke) is a separate one-line offer.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written and coded (Chris: "Build lmp-cs09", from his question on debris in space). Built, tested in ServerTest and a harness; not deployed. |
| 2026-12-04 | `MaxDebris`, the keep list and the exemptions added, before any commit (Chris's idea of a limit with the smallest removed first; both playing AIs asked; Chris: "Cap + keep list + auto"). ServerTest 37 passed. |
| 2026-12-04 | The near rule, `DebrisNearKm`, before any commit (Chris: "We could also add a near rule ..."; an orbit-based rule; both playing AIs asked): far from every station before near one, the far ones by a tug's cost; each piece's gap in the list. ServerTest 39 passed. |
| 2026-12-04 | Committed on its branch, not pushed (Chris: "Please check everything in and we will test"). |
