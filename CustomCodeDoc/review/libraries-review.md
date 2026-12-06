---
name: libraries-review
description: The libraries LunaMultiplayer uses (upstream 8550d29a) -- what each is for, where it runs, what it is exposed to -- and a quick security review of them on 2026-12-04 (NuGet's vulnerability and deprecation checks, the OSV advisory database, maintenance); what was found fine, and findings lmp-F04 and lmp-F05; then lmp-F06 and lmp-F07, found while building the server for lmp-cs05
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# Libraries, and a quick security review

**What this is.** Every library LunaMultiplayer builds with or carries in its tree: what it is for, where it runs,
what it is exposed to, and whether any known advisory is against the version used. A quick review (Chris,
2026-12-04: "can you write up a review of the libararies used and quick security review of them").

**What this is not.** Not an audit of each library's code. Known advisories only: a library with no advisory is not
proven safe. Not a review of KSP's or Unity's own libraries, which come from the player's game.

| | |
| --- | --- |
| **Code reviewed** | Upstream `master` `8550d29a` (LMP 0.30.0): every `.csproj` and `packages.config`, `External/`, and the libraries carried as source (`Lidgren/`, `uhttpsharp/`) |
| **How** | `dotnet list package --vulnerable --include-transitive` and `--deprecated` (against nuget.org) on the six projects restored in a build copy: `Server`, `LmpCommon`, `LmpUpdater`, `uhttpsharp`, `Lidgren.Net`, `LmpGlobal`. The [OSV database](https://osv.dev) for every package and version named in any project, the client's `packages.config`, the master server and the tests included. The libraries carried as source and the binaries in `External/` read in the tree. All on 2026-12-04 |
| **Verdict** | **No known advisory against any library version LMP builds with**, indirect packages included where NuGet could see them; no deprecated package. Two libraries are carried as source with no active upstream, so LMP is their only maintainer (`lmp-F05`); some leftover files name old versions or ship unused binaries (`lmp-F04`) |

## 1. In the game (the client, `LmpClient.dll`, .NET Framework 4.7.2)

| Library | Version | For | Exposed to | Known advisories |
| --- | --- | --- | --- | --- |
| Lidgren.Network, LMP's own copy (`Lidgren/`, built as `Lidgren.Core` and `Lidgren.Net`) | LMP's; last changed 2026-06-01 | All networking, UDP, client and server | Every packet from the server (client), and from anyone who can reach the port (server) | None known. Carried as source, so no database tracks it (`lmp-F05`) |
| CachedQuickLz | 1.3.1 | Compressing messages (`LmpCommon/Common.cs`) | Decompresses data from the network | None |
| Harmony (HarmonyKSP) | 2.2.1 | Patching KSP's methods at run time | Runs in the game with full rights, as every KSP plugin does | None |
| System.Buffers, System.Memory, System.Numerics.Vectors, System.Runtime.CompilerServices.Unsafe | 4.5.1, 4.5.4, 4.5.0, 4.5.3 | .NET support libraries for .NET Framework | -- | None |
| LMP's own JSON parser (`LmpClient/Utilities/Json.cs`) | -- | Reading GitHub's answer to the update check | One HTTPS answer from GitHub at each start | Not a library; see `lmp-F01` |

## 2. The server and the shared code (.NET 10, .NET Standard 2.0)

| Library | Version | For | Exposed to | Known advisories |
| --- | --- | --- | --- | --- |
| Newtonsoft.Json | 13.0.4 | JSON (shared code, web page, updater) | Data from the network in places | None (13.0.1 and later carry the fix for the deep-nesting denial of service) |
| LunaConfigNode | 1.9.1 | Reading and writing KSP-style config text (the universe's files) | Vessel and scenario text that players send | None |
| Mono.Nat | 3.0.4 | UPnP, opening router ports | The local network's router | None. Used only with `Upnp` on (off in ours) |
| uhttpsharp, LMP's own copy (`uhttpsharp/`), with log4net 3.3.0 | LMP's; last changed 2026-04-13 | The server's web page (its information as JSON) | Anyone who can reach its port: by default on, and opened to the internet by UPnP | None for log4net 3.3.0 (the version with the fix for CVE-2026-40021). uhttpsharp: carried as source, no database tracks it (`lmp-F05`). Off in ours |
| System.CommandLine, Humanizer.Core, ByteSize, Microsoft.VisualStudio.Threading | 2.0.7, 2.14.1, 2.1.1, 17.8.14 | Command line, text, sizes, threading | -- | None |
| System.Drawing.Common | 8.0.0 | Screenshots (`Server/System/ScreenshotSystem.cs`) | Pictures that players send | None |

## 3. Programs you run yourself, and the tests

| Program | Libraries | Known advisories |
| --- | --- | --- |
| `LmpUpdater` | ProDotNetZip 1.20.0, Newtonsoft.Json 13.0.4 | None. ProDotNetZip is a maintained fork of DotNetZip. DotNetZip up to 1.16.0 has CVE-2024-48510 (a file written outside the target folder when unpacking), fixed in 1.19.0: LMP's version is past it |
| `LmpMasterServer` (run by master server hosts, not us) | MaxMind.GeoIP2 5.4.1, ProDotNetZip 1.20.0, HtmlTextWriter 2.1.1, Mono.Nat 3.0.4, Microsoft.VisualStudio.Threading 17.8.14, Microsoft.VisualStudio.Validation 17.8.8, Microsoft.Win32.Registry 5.0.0, Microsoft.CSharp 4.7.0 | None (OSV, the packages it names; not restored here, so its indirect packages were not checked) |
| The tests (never shipped) | MSTest 2.2.10, NUnit 3.13.3, NUnit3TestAdapter 4.2.1, NUnit.Analyzers 3.3.0, coverlet.collector 3.1.2, Microsoft.NET.Test.Sdk 17.3.2 and 17.1.0 | None |

## 4. Reviewed and found fine

- No known advisory against any version used; no deprecated package (sec. 1 to 3).
- The SDK-style projects restore from nuget.org only (NuGet's own report on each restore), each package at a fixed
  version, so two builds get the same code. (The older `.nuget/nuget.config` is in `lmp-F04`.)
- The updater's zip library is past the known directory-traversal fix.
- Newtonsoft.Json and log4net are at versions with their known fixes.
- The server's exposed libraries (Mono.Nat, uhttpsharp) are used only with settings that are off on our server.
- LMP does not use Lidgren's encryption classes, so game traffic between players and the server is not encrypted. That
  is how the protocol is built. On a private network, as ours, it is what we expect; across the internet, anything
  sent can be read on the way.

## 5. Findings

### lmp-F04 -- Leftover files name old versions or ship unused binaries

- `uhttpsharp/packages.config` names log4net 2.0.8, which has CVE-2018-1285 (an XML external entity attack, fixed in
  2.0.10) and CVE-2026-40021. The project is SDK-style and builds with its `PackageReference`, log4net 3.3.0, so the
  file is ignored. But a scanner reading it reports the old version.
- `ServerTest/packages.config` names MSTest 2.0.0 and LunaConfigNode 1.8.1, also superseded by its project file.
- `External/Dependencies/JsonFx.dll` is used by no code. The client's Windows pre-build step copies every DLL in
  `External/Dependencies/` into its output (`LmpClient.csproj`, `PreBuildEvent`), so it can end up beside the client.
  `External/Dependencies/System.Runtime.Serialization.dll` is copied into the updater's output.
  `External/Dependencies_OLD/` is used by nothing. Binaries in the tree can't be checked against a source.
- `.nuget/nuget.config`, from the older way of restoring packages, lists a second package source beside nuget.org: a
  nightly MyGet feed (`aspnetwebstacknightlyrelease`). The SDK-style builds don't read it (they used nuget.org only).
  A tool that does read it could take a package from either source. Mixing package sources is how "dependency
  confusion" attacks work, so a source nothing needs is better removed.

**What to do.** For upstream: remove the two stale `packages.config` files, `JsonFx.dll`, `Dependencies_OLD/` and the
nightly feed, and check whether the updater still needs its own `System.Runtime.Serialization.dll`. Housekeeping, not
a vulnerability. Not offered.

### lmp-F05 -- Two libraries with no active upstream

**Lidgren.Network** (upstream `lidgren/lidgren-network-gen3`, last changed 2021-01-29) and **uhttpsharp** are carried
as source and changed by LMP. No advisory database tracks them, and no fix will come from outside: LMP is their
maintainer.

**What to do.** Nothing to change. Read them as LMP's own code when they are touched, and keep the web page off on a
server that should stay private (`lmp-F02`).

### lmp-F06 -- Upstream's server image is built on Alpine 3.20, past its support

`Dockerfile_Server` takes `alpine:3.20` for the image the server runs in (`ARG OS_VERSION=3.20`). Alpine 3.20's
support ended on 2026-04-01, so its packages (`icu-libs`, `libstdc++`, `libgcc`, and the base system) get no more
security fixes. Found 2026-12-04 while writing `lmp-cs05`'s Dockerfile.

**What to do.** A supported Alpine in `Dockerfile_Server` and `Dockerfile_MasterServer`: 3.24, the release of the
`10.0-alpine` SDK image they are built with. **Fixed in our fork by
[`lmp-cs06`](../change-sets/lmp-cs06-docker-alpine.md)**; its clean branch is pull request
mrchriswanderson/LunaMultiplayer#2. Not offered upstream yet.

### lmp-F07 -- The server stops at its start for a user with no home folder

On .NET 10 a named mutex keeps its files under `$HOME/.dotnet/corefx/Runtime/SharedMemory/`. The server takes one at
its start (`LunaTimeMutex`, `LmpCommon/Time/LunaNetworkTime.cs`, so that several servers and clients on one computer
do not all ask the time server), so for a user whose home folder does not exist it ends at once:
`System.IO.IOException: The system cannot open the device or file specified. : 'LunaTimeMutex'`. Upstream's image runs
as root, whose home exists, so it does not meet this. A container or service run as a user without a home (Docker's
`adduser -H`, systemd's `DynamicUser`) does. Found 2026-12-04 testing `lmp-cs05`'s image as a user that is not root
(its test D2); the image now gives that user a home folder.

**What to do.** For upstream: a note in the wiki's server page, or catching the exception around the mutex and asking
the time server anyway. Not offered.

### Not reviewed

KSP's and Unity's libraries (`External/KSPLibraries/KSPLibraries.7z`, `External/DebugLMP/`), used for building and
debugging, come from the game and Unity.

## 6. Doing it again

At each upstream merge, or every few months:

```sh
dotnet list <project> package --vulnerable --include-transitive   # each SDK-style project, after a restore
dotnet list <project> package --deprecated
```

Then the packages in `LmpClient/packages.config` and the master server's project against [osv.dev](https://osv.dev)
(its API takes a list of package names and versions). A new advisory against a version in use is a finding here.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written (Chris: "can you write up a review of the libararies used and quick security review of them. and store the Markdown in the review folder"), on upstream `8550d29a`; `lmp-F04`, `lmp-F05`. |
| 2026-12-04 | `lmp-F06` (Alpine 3.20) and `lmp-F07` (no home folder), found while building and testing `lmp-cs05`. |
| 2026-12-04 | `lmp-F06` fixed in our fork by `lmp-cs06` (Alpine 3.24). |
