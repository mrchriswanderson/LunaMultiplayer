---
name: lmp-F17-warnings-before-release
description: "Issue lmp-F17 -- every warning and error to clear before a full release of the fork: first the game's 'ADDON BINDER: Cannot resolve assembly: LmpCommon' at every start (how it comes about, where it is seen, what it could be, how to find it), then the other warnings in the game's log, the servers' logs and the build"
metadata:
  status: open
  owner: Chris
  written: 2026-12-06
---

# lmp-F17 -- No warnings or errors before a release

| | |
| --- | --- |
| **Issue** | `lmp-F17` |
| **Status** | `OPEN`, parked (Chris, 2026-12-06): to be worked on after the code is merged into one line and a stable test release exists |
| **Goal** | Chris: "I want no warnings or errors as we move towards a full release of a new version" |
| **Affects** | The client (every game, Mac and Linux) and the server; the build |
| **Related** | lmp-F14 ([`lmp-F14-mac-start-crash.md`](lmp-F14-mac-start-crash.md)), where the binder errors were first noticed; [`game-log-findings.md`](game-log-findings.md) |

## 1. The main one: "ADDON BINDER: Cannot resolve assembly: LmpCommon"

### 1.1 What is seen

Two identical error lines in `KSP.log` at every start of every game with LMP:

```
[ERR 16:00:14.851] ADDON BINDER: Cannot resolve assembly: LmpCommon, Culture=neutral, PublicKeyToken=null
[ERR 16:00:14.852] ADDON BINDER: Cannot resolve assembly: LmpCommon, Culture=neutral, PublicKeyToken=null
```

LMP works regardless: it starts, connects and syncs normally.

### 1.2 Where it is seen

| Where | Builds | Seen |
| --- | --- | --- |
| Player1's and Player2's Macs | lmp-cs17 (Linux- and Mac-built), lmp-cs18 | Every run kept since 2026-12-06 07:06 |
| The headless master (Linux) | lmp-cs17, lmp-cs18 | Every start |
| The servers | — | Not seen (the server does not use KSP's add-on loader); but see sec. 2.2 |

### 1.3 How it comes about (what the log shows)

KSP's start has two steps for mods:

1. **Load**: KSP loads every DLL under `GameData`, one by one (`AssemblyLoader: Loading assembly at .../LmpCommon.dll` at
   16:00:14.724, with the rest of LMP's DLLs around it).
2. **Scan**: `AssemblyLoader: Loading assemblies` (16:00:14.728): KSP goes through the loaded DLLs' types to find part
   modules, vessel modules, scenarios and add-ons.

**The errors come in step 2**, 0.12 s after `LmpCommon.dll` was loaded. So it is **not** a load-order problem
(renaming the files to change their order would not help; an earlier note said otherwise and was corrected).
Something asks .NET for `LmpCommon` by a name with **no version** (`LmpCommon, Culture=neutral, PublicKeyToken=null`),
.NET calls KSP's resolver ("ADDON BINDER"), and KSP's resolver does not match that name to the `LmpCommon` already
loaded, so it reports a failure. Whatever asked then carries on (or finds it another way), since LMP works.

The bridge (`AIBridge.dll`) does not reference `LmpCommon` and is not involved.

### 1.4 What it could be (in order of likelihood)

| # | Candidate | Why it fits | How to check |
| --- | --- | --- | --- |
| a | **A type named by a string** without a version: an attribute argument, a serialized type name, or a `Type.GetType("..., LmpCommon")` in LMP's code or a static constructor KSP's scan triggers | Version-less names are what strings like these produce; a compiled reference would carry the version | Search LMP's code for `", LmpCommon"` and `Type.GetType`; list the attributes on `LmpClient`'s types that take a `Type` |
| b | **`XmlSerializer`'s pre-built serializers**: `LmpCommon.dll` names an assembly `LmpCommon.XmlSerializers`, which does not ship. When a serializer is first made, .NET looks for that assembly | It is in the DLL; the lookup is normal .NET behaviour | Does the error stop if the scan runs with no `XmlSerializer` made yet; or ship `LmpCommon.XmlSerializers.dll` (sgen) and see |
| c | **KSP's scan** calling `GetTypes()` on `LmpClient.dll` or `Lidgren.Network.dll`, hitting a type whose dependency is asked for in a way KSP's resolver mishandles | The timing (during the scan) | Mono's own trace: `MONO_LOG_LEVEL=debug MONO_LOG_MASK=asm` on the headless master gives every assembly request and who made it |

### 1.5 How to find it (when there is time)

1. On the headless master (touches no player): start KSP with `MONO_LOG_LEVEL=debug MONO_LOG_MASK=asm` and read the
   lines just before the two errors: they name the request and its caller.
2. Fix that one cause in LMP (likely a small change: a full assembly name, a resolve handler that matches by name, or
   the serializer assembly shipped).
3. Check on the master and one Mac: no binder line; LMP unchanged.
4. If the cause is upstream code, offer the fix upstream as well (as with lmp-F14).

## 2. The other warnings to clear before a release

Counted on 2026-12-06 (the master's `KSP.log` after one start and join; the four servers' whole logs; a full rebuild of
the solution).

### 2.1 The game (`KSP.log`, the master)

| Count | Line | Whose | Note |
| --- | --- | --- | --- |
| 2 | `ADDON BINDER: Cannot resolve assembly: LmpCommon` | LMP | Sec. 1 |
| 24 | `WheelCollider requires an attached Rigidbody to function.` | KSP (stock) | Wheels on craft that are not loaded physically; stock KSP logs it too. To confirm it appears without LMP; if so, out of scope |
| 6 | `[ProtoCrewMember Warning]: ... found assigned but no vessels reference him ... set as missing` / `found inside a part but status is set as missing` | LMP order at the join (lmp-F10) | The crew applied before the vessels holding them; fix with lmp-F10 |

### 2.2 The servers

| Count | Line | Fix |
| --- | --- | --- |
| 1 or 2 per start, every server | `[Warning]: Default server description detected! Consider changing it in GeneralSettings.xml.` | Configuration: give each server a description (`Description` in `GeneralSettings.xml`). A minute's work per server; on Chris's word |
| 0 | Our own master server (`lmp-master`) | — |

### 2.3 The build (a full rebuild of the solution)

| Count | Warning | What | Likely action |
| --- | --- | --- | --- |
| 46 | CA1416 | Windows-only API used where the analyzer cannot see it is guarded | Guard or suppress with a reason, per place |
| 34 | NU1701 | A package restored for .NET Framework into a newer target | Update or pin the packages |
| 24 | NU1510 | A package reference not needed (provided by the framework) | Remove the references |
| 8 | MSB3245 | A reference not found at build time | Find which; may be the KSP libraries' paths |
| 8 | VSTHRD110, VSTHRD200, VSTHRD002 | Threading analyzer: an unobserved task, an async name, a synchronous wait | Fix per place |
| 2 | CS0169 | A field never used | Remove |
| 2 | CS0114 | A member hides an inherited one without `new` or `override` | Add the keyword |

Most are upstream's and long-standing; clearing them in the fork widens the difference from upstream, so each group is
best offered upstream too.

## 3. Done when

- A start of a game with LMP, and its join, log no `ERR` or `EXC` line from LMP, and no LMP warning.
- Every server starts with no `[Warning]` or `[Error]`.
- The solution builds with no warnings (or each one left is listed here with its reason).

## History

| When | What |
| --- | --- |
| 2026-12-06 08:32 AM | Written (Chris: "write this up as an issue that we need to resolve ... I want no warnings or errors as we move towards a full release"). Parked until the code is in one line and a test release exists. |
