---
name: call-home-findings
description: What the call-home review of LunaMultiplayer (upstream 8550d29a, 2026-12-04) found -- a bug in the client's update check (lmp-F01), the settings a new server publishes itself with (lmp-F02), and what runs in every game with LMP installed (lmp-F03) -- each with its evidence, what to do, and where it stands with upstream
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# Call-home review: findings

**What this is.** The findings of the [call-home review](../reference/call-home-review.md), one per section, each
with where it is in the code, the evidence, what we would do, and where it stands with upstream. Numbers are
`lmp-FNN`, never reused.

**What this is not.** The review itself (what talks to what, and when) is in the reference document. A finding about
a weakness in upstream's code is not written here until upstream has been told: until then it is in our private notes,
and this page says only that it exists (Chris, 2026-12-03: "Anything we need to be private let us place in the other
repo").

| # | Finding | Kind | Status |
| --- | --- | --- | --- |
| `lmp-F01` | The client's update check reads an HTTP error as a release and throws | Bug, small | Found; not fixed here; not offered |
| `lmp-F02` | A new server registers itself publicly, opens router ports and serves a web page, by default | Defaults to know; our server has them off | Recorded; nothing to fix |
| `lmp-F03` | The update check (every start) and the clock (every 30 s) run in every game with LMP installed | To know | Recorded; a question for upstream at most |
| `lmp-F04` | The server sends a NAT check to every master server at each start, and checks GitHub for a new version every 30 min, whatever its settings: the master servers learn its public address | To know; a small fix possible | Found 2026-12-05 on our Linux test server; fix `lmp-cs14` coded 2026-12-05 (branch `lmp-cs14-no-call-home`, not deployed); not offered |
| -- | One finding about the downloads | Reviewed and documented; kept privately until upstream has been told | -- |

**Reviewed and found fine** (written down as much as the findings):

- No telemetry, analytics, crash reporting or advertising in the client, the server or the updater: no such code.
- The client sends game data (vessels, positions, chat, screenshots, crafts, flags) only to the server it joins.
- The update check is a plain request that sends nothing of the player's, and only shows a window.
- Links open in the browser only when the player clicks one.
- Lidgren's own UPnP is not switched on, in the client or the server.
- Every outside connection the server makes (registration, UPnP, the web page) has its own setting, and ours are off
  (`lmp-F02`). **Corrected 2026-12-05:** not every one: the NAT check, the master-server list and the version check
  have no setting (`lmp-F04`).
- The master server and the updater connect only when someone runs them.
- Joining a server by its address, as our games do, uses no master server and no public-IP service.

## lmp-F01 -- The update check reads an HTTP error as a release

**Where.** `LmpClient/Utilities/UpdateHandler.cs`, `CheckForUpdates`, at `8550d29a`:

```csharp
yield return www.SendWebRequest();
if (!www.isNetworkError || !www.isHttpError)
{
    if (!(Json.Deserialize(www.downloadHandler.text) is Dictionary<string, object> data))
        yield break;

    var latestVersion = new Version(data["tag_name"].ToString());
```

**What is wrong.** `!isNetworkError || !isHttpError` is true unless both are set; "no error" is
`!isNetworkError && !isHttpError`. With an HTTP error the body is read as release data. GitHub's API limits requests
without a sign-in per address per hour and answers the limit with 403 (or 429) and a JSON body (`message`,
`documentation_url`): that parses as a dictionary, has no `tag_name`, and `data["tag_name"]` throws
`KeyNotFoundException` in the coroutine. The player sees an error in `KSP.log` instead of the "Could not check for
latest version" line written for this case. Several games behind one address (two on one computer, as ours) reach the
limit sooner.

**How it was found.** Reading the code (call-home review, 2026-12-04). Not seen in our logs yet.

**What to do.** `&&` in place of `||`, and the release fields read with `TryGetValue`, so that an unexpected body
logs and stops. Small enough to offer as a pull request on its own. A change set (`lmp-cs05`) when Chris says.

**Upstream.** Not offered. No matching issue found yet (to search before offering).

## lmp-F02 -- A new server publishes itself by default

**Where.** `Server/Settings/Definition/MasterServerSettingsDefinition.cs` (`RegisterWithMasterServer = true`),
`ConnectionSettingsDefinition.cs` (`Upnp = true`), `WebsiteSettingsDefinition.cs` (`EnableWebsite = true`).

**What it means.** At its first start, a server with the default settings: sends its name, description, player count,
settings and internal addresses to LMP's master servers every 5 s, which list it, with its address, in every player's
server browser; asks the router (UPnP) to open its game port and its web page's port to the internet, renewed every
minute; and serves its information as JSON on that page. For a public server that is the point. For a server meant for
a private network it has to be switched off before the first start.

**Ours.** All three off in the server's `Config/` files (checked 2026-12-04): not registered, no UPnP, no web page.

**What to do.** Nothing in the code. Kept here so that a new server of ours is set up the same way: the three
settings before the first start.

## lmp-F03 -- What runs in every game with LMP installed

**What.** Two outside connections run whether or not a server is joined:

- the update check, to GitHub's API, at every game start once the disclaimer is accepted; no setting turns it off;
- the clock, NTP to `time.google.com`, every 30 s from its first use, in the client and the server.

**What to do.** Nothing needed for our use: both are small, read-only and documented here. If a player wanted LMP to
stay off the internet when no server is joined, a setting for the update check and starting the clock only on connect
would be the questions for upstream. Not raised.

## lmp-F04 -- The server's NAT check and version check run whatever the settings

**Where.** `Server/MainServer.cs` starts `LidgrenMasterServer.CheckNATTypeAsync` and `VersionChecker.RefreshLatestVersionAsync`
with every other task, with no settings check. `Server/Server/LidgrenMasterServer.cs` `CheckNATTypeAsync` sends an
`MsSTUNBindingRequestMsgData` to each master server from `GetMasterServers()` (the list fetched from GitHub by
`MasterServerRetriever`, unless `DebugSettings` `CustomMasterServer` names one) and logs the addresses they report back.
`Server/Utilities/VersionChecker.cs` asks GitHub's API for the latest release at start and every 30 min.

**Evidence.** Our Linux test server (2026-12-05, "KSP AI Bridge Developer2"), with `RegisterWithMasterServer` false:
its log at start has "Detected NAT addresses: " followed by its public address. The live server on the Mac runs the
same code and does the same at each start. Not copied here: the address is the network's own.

**What it means.** The registration is off, so the server is not listed anywhere; but at every start each master
server receives a packet from the server's public address and game port, and answers with that address. The
version check sends nothing of the server's beyond the request itself. Neither changes the game.

**What we would do.** In our fork (an lmp-cs, on Chris's word): skip `CheckNATTypeAsync` when
`RegisterWithMasterServer` is false (the check only serves the registration's NAT advice), and give the version check
a setting, on by default as upstream has it. Then offer upstream the first, which keeps its behaviour for public
servers. Until then: nothing to change in our settings, since no setting stops either.

**Fix.** `lmp-cs14` (Chris, 2026-12-05: "Yes, code it as an lmp-cs"), on branch `lmp-cs14-no-call-home`: the NAT check
returns when `RegisterWithMasterServer` is false, and the version check obeys a new `CheckForUpdates` in
`MasterServerSettings.xml`. Built, tested locally (both skipped, nothing open but the game port), then on the Linux
test server on 2026-12-05 (the same two lines, only the game port and Docker's resolver open), and running on the new
career server; the co-op server on Chris's later word. Its write-up is on that branch,
`CustomCodeDoc/change-sets/lmp-cs14-no-call-home.md`. The server's clock (NTP) and the client's update check and clock
are its questions Q1 and Q2.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | `lmp-F04`: `lmp-cs14` tested on the Linux test server and running on the career server. |
| 2026-12-05 | `lmp-F04`: the fix, `lmp-cs14`, coded on its own branch (Chris: "Yes, code it as an lmp-cs"). |
| 2026-12-05 | `lmp-F04`: the server's NAT check (found by "KSP AI Bridge Developer2" on our Linux test server) and version check run whatever the settings; the "found fine" line corrected. |
| 2026-12-04 | Written from the call-home review (Chris: "Can you put any of your findings for the call home in the CustomCodeDoc/review folder?"): `lmp-F01` to `lmp-F03`, and one finding held privately. |
