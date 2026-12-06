---
name: call-home-review
description: Which parts of LunaMultiplayer (upstream's code at 8550d29a) talk to anything off the player's computer, when, and to whom -- the client in the game, the server, the updater, the master server -- and what our own server has switched off. Reviewed 2026-12-04 by reading the code; widened 2026-12-05 to Lidgren, our own change sets, the Rust runner, the crash paths and the running games' connections (sec. 4.1). Open it before trusting a new upstream release, or when asked "does it call home?".
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# Call-home review

**What this is.** A review, by reading the code, of every place where LunaMultiplayer opens a network connection or
starts a program: what it talks to, and when. It follows the review our KSP AI Bridge fork keeps for its own code
(its `CustomCodeDoc/reference/call-home-review.md`, Chris, 2026-12-01: "Can you check the code for any call back to a
site?"); Chris asked for the same here on 2026-12-04.

**What this is not.** A multiplayer mod talks to its server by design: that traffic is listed, not questioned. Not a
review of KSP, Steam, the .NET runtime or Lidgren's own code (the network library, kept as upstream has it), and not
a watch of the live network (no traffic was captured).

| | |
| --- | --- |
| **Code reviewed** | Upstream `master` `8550d29a` (LMP 0.30.0): `LmpClient/`, `LmpCommon/`, `LmpGlobal/`, `Server/`, `LmpUpdater/`, `LmpMasterServer/`, `MasterServer/`, `uhttpsharp/`, and the lists in `MasterServersList/`. Not `Lidgren*/` or the test projects. **Widened 2026-12-05** (sec. 4.1): `Lidgren/` (the network library, shared by `Lidgren.Core` and `Lidgren.Net`), our branches `lmp-cs05` to `lmp-cs13` (`git diff 8550d29a <branch>`), `LmpRustRunner/`, the server images, the crash and error paths, our server's `Plugins/` folder, and the connections two running games held open |
| **How** | A search for network and process APIs (`WebClient`, `HttpClient`, `UnityWebRequest`, `WWW`, `WebRequest`, `TcpClient`, `UdpClient`, `Socket`, `Dns`, Lidgren's `NetClient`/`NetServer`/`NetPeer`, `Process.Start`, `Application.OpenURL`) and for every URL in the code; then each hit read in place, with its callers |
| **Verdict** | **While you play, the client talks to the game server, and also to GitHub once at each game start (an update check) and to Google's time server every 30 s.** The master servers, GitHub's server list and four public-IP services are used only from the in-game server list. The server, by default, registers itself with LMP's public master servers, opens router ports with UPnP and serves a web page; **ours has all three off** (sec. 3). **Corrected 2026-12-05:** three more server connections run whatever the settings: a NAT check to every master server at each start (so they learn the server's public address), the master-server list from GitHub, and a version check to GitHub every 30 min (sec. 3, `lmp-F04`; the fix is `lmp-cs14`, coming). **Checked again 2026-12-05, nothing more:** Lidgren's UPnP and discovery run only when LMP asks, and it never asks for UPnP; our change sets add no connection; there is no crash reporter (sec. 4.1) |

## 1. The client, while you play (in the game, `LmpClient.dll`)

| What | Connects to | When |
| --- | --- | --- |
| The game | The LMP server you join, Lidgren over UDP | While connected. Everything the multiplayer game shares (vessels, positions, chat, screenshots, crafts, flags) goes there and nowhere else |
| The update check (`Utilities/UpdateHandler.cs`) | GitHub's API, `api.github.com/repos/LunaMultiplayer/LunaMultiplayer/releases/latest`; when a newer version is out, a second request to the release's own API address | **At every game start**, once the disclaimer has been accepted (`MainSystem.cs`, `DisclaimerDialog.cs`). No setting turns it off. It sends nothing of the player's beyond what any web request carries |
| The clock (`LmpCommon/Time/LunaNetworkTime.cs`) | NTP to `time.google.com` (UDP 123) | **Every 30 s** from the first use (a timer), to measure the computer clock's error: all players and the server share one clock. The other providers in `TimeRetriever.cs` (`time-a.nist.gov`, `time.windows.com`, `pool.ntp.org`) are not used |
| Links | The player's browser (`Application.OpenURL`) | Only when the player clicks: a mod's or part's link in the mod window, a server's website in the server list, the release page in the update window |

## 2. The client, only from the server list

| What | Connects to | When |
| --- | --- | --- |
| The master server list (`LmpCommon/RepoRetrievers/MasterServerRetriever.cs`) | `raw.githubusercontent.com/LunaMultiplayer/LunaMultiplayer/master/MasterServersList/MasterServersList.txt` | The first time the master servers are needed, then at most every 15 minutes. Skipped when the player sets a custom master server |
| The server list (`Network/NetworkServerList.cs`, `NetworkSender.cs`) | The master servers in that list (run by LMP's maintainers and volunteers), over UDP | When the server list window asks for servers |
| Joining from the list (NAT introduction) | The master servers, with the player's internal IPv4 and IPv6 addresses and port | When the player joins a server picked from the list |
| "Is this server on my network?" (`LunaNetUtils.GetOwnExternalIpAddress`) | `ip.42.pl`, then `api.ipify.org`, `httpbin.org`, `checkip.dyndns.org` until one answers: the player's public IP address is asked for | When joining from the list a server reached over IPv4 |

**Joining by address** (the server's address typed in, as our games do) uses none of sec. 2.

## 3. The server (`Server/`)

| What | Connects to | Default | Ours (checked 2026-12-04) |
| --- | --- | --- | --- |
| The game | The players, Lidgren over UDP | On | On, on our network only |
| Master server registration (`Server/LidgrenMasterServer.cs`) | The master servers listed on GitHub (and that list itself, as in sec. 2), every `MasterServerRegistrationMsInterval` (5 s). It sends the server's name, description, country, website, player count and limit, game mode, settings, and its internal IPv4 and IPv6 addresses; the master servers list it publicly, with its address, in every player's server browser | **On** (`RegisterWithMasterServer`) | **Off** |
| UPnP (`Server/Upnp/LmpPortMapper.cs`) | The router: opens the game's port, and the web page's, and renews them every minute | **On** (`Upnp`) | **Off** |
| The web page (`Server/Web/WebServer.cs`, uhttpsharp) | Listens (it does not call out): the server's information as JSON, on its own port | **On** (`EnableWebsite`) | **Off** |
| The clock | NTP to `time.google.com`, as the client | On | On |
| The NAT check (`Server/Server/LidgrenMasterServer.cs`, `CheckNATTypeAsync`, started in `MainServer.cs` with no settings check; found by our Linux test server, 2026-12-05) | Every master server in the list, one STUN-like binding request each over UDP, at every start; their answers give the server's public address, logged as "Detected NAT addresses: ...". The master servers see that address and the game port as the packet's sender | **On**, no setting (`RegisterWithMasterServer` does not stop it; `DebugSettings` `CustomMasterServer` only changes where it goes) | **On** (`lmp-F04`) |
| The master-server list (`LmpCommon/RepoRetrievers/MasterServerRetriever.cs`, through `GetMasterServers`) | `raw.githubusercontent.com` (the list in `MasterServersList/`), for the NAT check and the registration | **On**, no setting | **On** |
| The version check (`Server/Utilities/VersionChecker.cs`, `GithubUpdateChecker.GetLatestVersion`) | GitHub's API, the latest release, at start and every 30 min; a console line when a newer one exists | **On**, no setting | **On** |
| Programs | `dotnet --list-runtimes` (the runtime check at start); `Server.exe` again on a restart command | -- | -- |

The server's settings are the files in its `Config/` folder (`MasterServerSettings.xml`, `ConnectionSettings.xml`,
`WebsiteSettings.xml`). **A new server starts with all three on**, so set them before its first start on a network
that should stay private.

## 4. Programs you run yourself

| Program | Connects to |
| --- | --- |
| `LmpUpdater` | GitHub's API (the latest release) or AppVeyor's (the latest build), then downloads that zip and unpacks it over the client or server |
| `LmpMasterServer` / `MasterServer` | Run by those who host a master server (not us): GitHub's lists (master servers, dedicated servers, banned addresses), `ipapi.co` and `iplocate.io` to place servers by country, and the public-IP services of sec. 2 |

## 4.1 Also checked (2026-12-05)

Chris, 2026-12-05: "Can you verify the code for anything else like that, like a crash or anything." The search of
the table above, on what the first review left out:

| What | Finding |
| --- | --- |
| Lidgren (`Lidgren/`) | **UPnP** (`NetUPnP`: a discovery broadcast on the local network, then HTTP to the router) only when `NetPeerConfiguration.EnableUPnP` is set; Lidgren's default is off and LMP never sets it (the server's UPnP is Mono.Nat's, sec. 3). **Discovery and NAT introduction** only when LMP calls them (sec. 2). **`Dns`** only for names LMP passes in |
| Our change sets, `lmp-cs05` to `lmp-cs13` | None adds an address, a network call or a program, except the Rust runner's below |
| `LmpRustRunner` (from `lmp-cs05`) | One dependency, `libc`. It starts `ps` and the server; `lmp-runner send` and the others reach it through a local control socket (`runner/control.sock`) |
| The server images (`LmpRustRunner/docker/`) | Downloads at build time only: the base images (Microsoft's .NET SDK, Ubuntu or Alpine, Rust), Ubuntu's packages and the NuGet packages; `dotnet publish` runs with `DOTNET_CLI_TELEMETRY_OPTOUT=1`. Nothing at run time beyond sec. 3 |
| Crashes and errors | **No crash reporter, webhook or upload** in the client, the server or the libraries they ship. `LunaLog` writes to the log (the server's `logs/`, the game's `KSP.log`); the server's main loop catches a fatal error, logs it and waits at the console; no `UnhandledException` handler sends anything |
| Server plugins | Our server's `Plugins/` is empty. A plugin is code the server runs, with its own connections: each is checked before it goes in |
| The client, seen | At 10:15 PM two running games held no connection of LMP's open (its update check and clock come and go). The one they did hold is the game's own, to Unity's analytics: our KSP AI Bridge fork's call-home review, sec. 6 |

## 5. Findings

In [`../review/call-home-findings.md`](../review/call-home-findings.md): `lmp-F01`, the update check reads an HTTP
error as a release (a small bug, for upstream); `lmp-F02`, a new server publishes itself by default (sec. 3);
`lmp-F03`, the update check and the clock run in every game with LMP installed. One more finding is kept in our
private notes until upstream has been told.

## 6. At each upstream merge

Run the same search on the merge's diff (`git diff <old> <new>`), and read every new hit. A new URL, a new network or
process call, or a changed default in `MasterServerSettingsDefinition.cs`, `ConnectionSettingsDefinition.cs` or
`WebsiteSettingsDefinition.cs` is a line in the merge's notes and a question for Chris.

## History

| Date | Change |
| --- | --- |
| 2026-12-05 | Sec. 4.1 (new): Lidgren, our change sets `lmp-cs05` to `lmp-cs13`, the Rust runner, the server images, the crash and error paths, server plugins and two running games' connections checked; nothing more calls home. The fix for `lmp-F04` named `lmp-cs14` (Chris: "Can you verify the code for anything else like that, like a crash or anything"; our KSP AI Bridge fork's style guide, RULE 1, new the same day, which this fork follows). |
| 2026-12-05 | Sec. 3 corrected: the NAT check (found by "KSP AI Bridge Developer2" on our Linux test server: the server's log showed its public address detected with `RegisterWithMasterServer` off), the master-server list and the version check run whatever the settings; the verdict amended (`lmp-F04`). |
| 2026-12-04 | Written (Chris: "grab the call home refernce ... and review"), on upstream `8550d29a`, after our KSP AI Bridge fork's review of its own code. Our server's three settings read from its `Config/` files. |
