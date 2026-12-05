---
name: server-commands-findings
description: "What was found reading the server's vessel-clearing commands (/dekessler, /nukeksc, /clearvessels, /vessel) and their settings while making lmp-cs09, upstream 8550d29a -- findings lmp-F08 and lmp-F09, and what was found fine"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# The server's vessel-clearing commands: findings

**What this is.** What was found reading `Server/Command/Command/` (`DekesslerCommand`, `NukeCommand`,
`ClearVesselsCommand`, `VesselCommand`) and the settings they read, while making
[`lmp-cs09`](../change-sets/lmp-cs09-dekessler-surface.md), at upstream's `8550d29a`.

**What this is not.** A full review of the server's commands.

## lmp-F08 -- The web page reports AutoNuke from AutoDekessler

`Server/Web/Structures/Settings/ServerGeneralSettings.cs` line 18:
`public float AutoNuke => GeneralSettings.SettingsStore.AutoDekessler;`. The web page's settings show the debris
sweep's minutes as the KSC clean-up's. Display only: the timers themselves read the right settings. **Fixed by
[`lmp-cs10`](../change-sets/lmp-cs10-web-autonuke.md)**; not offered upstream yet.

## lmp-F09 -- /nukeksc's test groups its conditions differently from what it means

`NukeCommand.RunNuke`:

```csharp
if (landed == "true" && landedAt.Contains("ksc") ||
    landedAt.Contains("runway") ||
    landedAt.Contains("launchpad"))
```

(`landed` and `landedAt` stand for the stored fields, lower-cased.) In C# `&&` binds tighter than `||`, so a vessel
whose `landedAt` names the runway or the launch pad is removed **whether or not it is landed**. In KSP's code
`landedAt` is set when a vessel touches the ground (`Vessel.SetLandedAt`), and nothing read clears it at take-off
(read with our KSP AI Bridge fork's code probe, `uses:Vessel::landedAt`; not yet seen in a flight). If so, a plane just
off the runway, or a rocket just off the pad, can be removed by `/nukeksc` or by `AutoNuke` (off by default). The
intent reads as `landed && (ksc || runway || launchpad)`. **Not fixed**: proposed as a one-line change set, on Chris's
word. Low: `AutoNuke` is 0 by default, and ours is 0.

## Found fine

- **`/clearvessels debris landed * *`** and **`/clearvessels debris splashed * *`** already clean the ground by hand,
  case ignored. Its last argument matches any part of a vessel's name, so a short name can remove several vessels.
- **`/vessel info <name or id>`** shows a vessel's type, situation, body, part count and who controls it.
- **The timers read their minutes live** (`GeneralSettings.SettingsStore`), but the settings file is read only at
  start, so `/changesettings` takes effect at the next start (as it says).
- **`DekesslerCommand`'s removal** takes the vessel out of the store, deletes its file and tells every game; the same
  steps as `/clearvessels`.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written while making `lmp-cs09`: `lmp-F08` (fixed by `lmp-cs10`), `lmp-F09` (proposed). |
