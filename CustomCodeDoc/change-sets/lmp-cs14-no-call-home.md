---
name: lmp-cs14-no-call-home
description: "Change set lmp-cs14 -- the server no longer calls LMP's master servers or GitHub unless its settings ask: no NAT check when RegisterWithMasterServer is off, and a CheckForUpdates setting for the version check (finding lmp-F04)"
metadata:
  status: current
  owner: Chris
  written: 2026-12-05
---

# lmp-cs14 -- No call home from the server unless the settings ask

| | |
| --- | --- |
| **Change set** | `lmp-cs14` |
| **Status** | `TESTED` (2026-12-05): built, upstream's server tests pass, run locally, and running on our Linux test server ("KSP Linux test") and new career server ("KSP Career"). On branch `lmp-cs14-no-call-home` (commit `00376cb1`), from `lmp-cs09-dekessler-surface` (the code our server runs). Not on the co-op server ("KSP Co-op") yet: that waits for Chris's word |
| **Touches** | `Server/Server/LidgrenMasterServer.cs` (1 marker), `Server/Settings/Definition/MasterServerSettingsDefinition.cs` (1), `Server/Utilities/VersionChecker.cs` (2), `Server/Web/Structures/Settings/ServerMasterServerSettings.cs` (1) |
| **Upstream** | Not offered yet: a small pull request, with finding `lmp-F04` as its reason |
| **By** | Claude Opus 5.5 (AI agent), on Chris's word: "Yes, code it as an lmp-cs" (2026-12-05), tried on the Linux test server first, and into the co-op server only on his later word |

## 1. What was seen

Our test server on Linux ("KSP Linux test", started by "KSP AI Bridge Developer2" on 2026-12-05) had
`RegisterWithMasterServer` off, yet its log said `Detected NAT addresses: <its public address>` at start. Reading the
code ([`../reference/call-home-review.md`](../reference/call-home-review.md) sec. 3, finding `lmp-F04` in
[`../review/call-home-findings.md`](../review/call-home-findings.md)) found three things that run whatever the settings
say:

1. **The NAT check.** `MainServer` starts `LidgrenMasterServer.CheckNATTypeAsync` with no settings check. It sends a
   binding request to every master server in the list, so each one learns the server's public address and game port.
2. **The master-server list**, which that check fetches from GitHub (`MasterServerRetriever`, through
   `GetMasterServers`).
3. **The version check.** `VersionChecker.RefreshLatestVersionAsync` asks GitHub's API for the latest LMP release at
   start and every 30 minutes. There is no setting for it.

Under our KSP AI Bridge fork's style guide, RULE 1 (nothing calls beyond our computers and our network unless Chris
asked), each of these is a call home.

## 2. The change

| # | Where | What |
| --- | --- | --- |
| (1) | `LidgrenMasterServer.CheckNATTypeAsync` | Returns at once when `RegisterWithMasterServer` is false, with one line: `NAT check skipped: master server registration is off (RegisterWithMasterServer)`. So neither the NAT check nor the master-server list is used. The check only helps a listed server (the master servers introduce players to it), and `RegisterWithMasterServerAsync` already returns in the same case. A listed server behaves as before |
| (2) | `MasterServerSettingsDefinition` | A new setting, `CheckForUpdates` (true, the default, as before), with its comment. It sits beside `RegisterWithMasterServer` because both are about the server reaching LMP's services, and because `MasterServerSettings.xml` holds no password (`GeneralSettings.xml` does) |
| (3) | `VersionChecker.RefreshLatestVersionAsync` | Returns at once when `CheckForUpdates` is false, with one line: `Version check is off (CheckForUpdates)` |
| (4) | `VersionChecker.DisplayNewVersionMsgAsync` | Returns too, rather than waiting five minutes at a time for a version that never comes |
| (5) | `ServerMasterServerSettings` | `CheckForUpdates` on the web page, beside the other two |

**The defaults stay upstream's**, so a pull request changes nothing for anyone who doesn't set them. **Our servers
set both off.** The server writes a new setting into its file at its next start (`SettingsBase.Load` saves the file),
but that first start would already ask GitHub. So on our servers the line goes in before that start:

```xml
  <CheckForUpdates>false</CheckForUpdates>
```

It goes in `Config/MasterServerSettings.xml`, before `</MasterServerSettingsDefinition>`, with
`RegisterWithMasterServer` already `false`.

## 3. Not in this change set (questions for Chris)

| | What still calls out | Proposal |
| --- | --- | --- |
| Q1 | **The server's clock**: NTP to `time.google.com` at start and every 30 s (`LunaNetworkTime`), whatever the settings | A setting to use the computer's own clock (which the operating system keeps right). The players' games and the server must agree on the time, so test it with both games before it goes onto a server |
| Q2 | **The client**, in both games: the update check to GitHub at every game start, and the same NTP clock (call-home review sec. 1; finding `lmp-F03`) | A client change set with the same two switches, in LMP's client settings. It goes into both games like `lmp-cs01` to `lmp-cs03` (a client build and an install, on Chris's word) |
| Q3 | The default of `CheckForUpdates` | Keep upstream's (on) for the pull request, and set it off on our servers (above). Off by default would be RULE 1's choice, but upstream is unlikely to take it |

## 4. Tested (2026-12-05, macOS, .NET SDK 11 building the .NET 10 server as `lmp-runner`'s build does)

| Test | Result |
| --- | --- |
| The server built (Release, `LmpRustRunner/build.sh --server`) | 0 errors; no warning from the changed files |
| ServerTest (`DOTNET_ROLL_FORWARD=Major`) | 37 passed, 0 failed. None of them covers the changed code. `lmp-cs09`'s write-up counted 39 on the same tests |
| A local run in a scratch folder with our server's own settings, `RegisterWithMasterServer` and `CheckForUpdates` false, on `127.0.0.1:8802` | The log said `NAT check skipped: master server registration is off (RegisterWithMasterServer)` and `Version check is off (CheckForUpdates)`; no `Detected NAT addresses` line. At 12 s the server's only open socket was its own UDP port (`lsof -P -i -a -p <pid>`). The file kept `false` and gained the setting's comment |

**On the Linux test server** ("KSP Linux test", 2026-12-05, by "KSP AI Bridge Developer2", on Chris's word):

| Step | Result |
| --- | --- |
| Backup first | The server's `Universe` and `Config`, in one archive, before the change |
| The settings | `CheckForUpdates` set `false` before the first start, with `RegisterWithMasterServer`, `Upnp` and `EnableWebsite` already `false` |
| The image | `lmp-runner:cs14`, its `Server/` the same as commit `00376cb1` on this branch; started at 07:28:31 UTC |
| The log | `NAT check skipped: master server registration is off (RegisterWithMasterServer)` and `Version check is off (CheckForUpdates)`; no `Detected NAT addresses` line |
| Its sockets, 20 s after start (from `/proc/net` in its container) | The game port (UDP 8800 inside the container) and Docker's own name resolver; nothing established, nothing else. No NTP seen in that window (Q1: it still runs every 30 s) |
| A join | Not tested: the headless master KSP stays on the co-op server |

**The career server** ("KSP Career", new on 2026-12-05, Chris's word to Developer2) started on the same image with the
same two log lines.

**Not tested:**
- **The default-on path.** Running it would have asked GitHub; the code there is upstream's, unchanged.
- **A listed server.** Its path is upstream's, unchanged.
- **A player's join through it.** Nothing in the change touches a join; the first one will be on the career server or
  on the co-op server once it is in.

## 5. To deploy (each step on Chris's word)

1. **Done 2026-12-05 (sec. 4).** The Linux test server ("KSP Linux test"), built from this branch:
   1. add the `CheckForUpdates` line before its start;
   2. read its log for the two lines;
   3. check its connections (`ss -tunp` in its container) for anything beyond the players.
2. **The co-op server ("KSP Co-op")**, only after Chris's later word, in the same way.

## 6. Offering it upstream

As one pull request from a clean branch off `upstream-master`, on Chris's yes, with `lmp-F04` written for upstream.
(1) and (2)–(5) could also go separately; together they read as one idea, "the server calls nothing it wasn't asked
to".

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Tested on the Linux test server by Developer2 (sec. 4): both lines, no NAT check, only the game port open; the new career server runs it too. Status `TESTED`; the co-op server waits for Chris's word. |
| 2026-12-05 | Written and coded (Chris: "Yes, code it as an lmp-cs"; the style guide's RULE 1, new the same day: "That is a key style guide, and want to make sure always this does not happen"). Built; ServerTest passed; a local run showed both switches. |
