---
name: lmp-cs10-web-autonuke
description: "Change set lmp-cs10 -- the server's web page reported AutoNuke from the AutoDekessler setting (finding lmp-F08); one line now reads AutoNuke"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# lmp-cs10 -- The web page's AutoNuke reads AutoNuke

| | |
| --- | --- |
| **Change set** | `lmp-cs10` |
| **Status** | `AWAITING REVIEW` (2026-12-04): built. Committed on branch `lmp-cs09-dekessler-surface` with `lmp-cs09`, not pushed |
| **Touches** | `Server/Web/Structures/Settings/ServerGeneralSettings.cs` (1 marker) |
| **Upstream** | Not offered yet: a one-line pull request |
| **By** | Claude Opus 5.5 (AI agent), on Chris's word (asked with `lmp-cs09`) |

## 1. What was seen

Reading the debris sweep's settings for [`lmp-cs09`](lmp-cs09-dekessler-surface.md): in the settings the server's web
page serves as JSON (`ServerGeneralSettings`), `AutoNuke` returned `GeneralSettings.SettingsStore.AutoDekessler`. So
the page showed the debris sweep's minutes (0.5 by default) as those of `/nukeksc`'s timer (0, off, by default).
Finding [`lmp-F08`](../review/server-commands-findings.md).

## 2. The change

`AutoNuke` returns `GeneralSettings.SettingsStore.AutoNuke`, the setting `NukeCommand.CheckTimer` reads.

## 3. Tested

The server built (with `lmp-cs09`). The web page is off on our test server, so the JSON was not seen.

## 4. Offering it upstream

On its own: a clean branch from `upstream-master` with the one line, on Chris's yes. It stands apart from `lmp-cs09`
(one problem, one change set).

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written and coded with `lmp-cs09`. |
| 2026-12-04 | Committed with `lmp-cs09`, not pushed (Chris: "Please check everything in and we will test"). |
