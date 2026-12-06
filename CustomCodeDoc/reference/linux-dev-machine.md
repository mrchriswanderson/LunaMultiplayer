---
name: linux-dev-machine
description: What this fork needs on the x86_64 Linux development machine -- .NET SDK 10 (global.json) beside SDK 11, Rust through rustup for LmpRustRunner (lmp-runner), all from our own Homebrew in /opt/ksp/brew -- how to switch a shell to SDK 10, and the build commands. Open it to build LMP or lmp-runner on Linux.
metadata:
  status: current
  owner: Chris
  written: 2026-12-05
---

# The Linux development machine (LMP)

**What this is.** What a developer needs to build this fork on the x86_64 Linux machine: the .NET SDK that
`global.json` asks for, Rust for `lmp-runner`, and how to switch between them. Every tool comes from our own Homebrew
in `/opt/ksp/brew`, which only the `ksp` user can use and which changes nothing outside that folder. Chris,
2026-12-05: "What tools do we need to install for development on Linux ... Like rust and dot net", then "Can you
document this".

**What this is not.** How that Homebrew is set up (the folder, its settings, the shell files, `gh` and the git
identity) is the AI Bridge's
[`CustomCodeDoc/reference/linux-dev-machine.md`](https://github.com/mrchriswanderson/ksp-ai-bridge/blob/cs/35-multiplayer-connect/CustomCodeDoc/reference/linux-dev-machine.md);
its scripts are the bridge's `CustomCodeBuildScripts/ksp-brew/`. How we mark a change is
[`code-comments-and-footer.md`](code-comments-and-footer.md).

| | |
| --- | --- |
| **The Homebrew** | `/opt/ksp/brew`, loaded by `~/.bashrc`; scripts outside a shell source `/opt/ksp/brew/etc/ksp-brew.env` |
| **.NET** | SDK 10 (`dotnet@10`) for this fork; SDK 11 (`dotnet`) is the default on the PATH |
| **Rust** | `rustup`, for `LmpRustRunner/` (on the `lmp-cs05` to `lmp-cs12` branches) |
| **Not needed** | Mono: the client runs in KSP's own Unity Mono, and everything compiles with the .NET SDK |

> **Never run `brew` with sudo or as root.** Homebrew refuses to run as root, and files owned by root inside
> `/opt/ksp/brew` would break the next install.

## 1. What the fork needs, and why

| Tool | Why | Brew formula | Version (2026-12-05) |
| --- | --- | --- | --- |
| **.NET SDK 10** | `global.json` asks for SDK `10.0.100` with `rollForward: latestFeature`: any 10.x SDK from 10.0.100 up, **never 11**. The projects target `net10.0` (server, tests, master server), `netstandard2.0` and `net472` (client, common libraries) | `dotnet@10` (keg-only) | 10.0.404 |
| **Rust** | `LmpRustRunner` (`lmp-runner`): Rust 1.74 or newer, edition 2021, a committed `Cargo.lock`. rustup honours a `rust-toolchain.toml` | `rustup` | 1.29.3 |
| **zip, unzip** | Packing and unpacking builds and the game's installers | `zip`, `unzip` | |

**The client is built against the game's own libraries** (`dotnet build LmpClient/LmpClient.csproj -c Release`, as
[`fork-pull-requests.md`](fork-pull-requests.md) records). On this machine those come from the Linux game unpacked
for the headless master (`/opt/ksp/ksp-headless/KSP/KSP_Data/Managed`), once it is there.

## 2. Install

Installed on the Linux machine (2026-12-05), and listed in the Brewfile, so `brew bundle` puts them back:

```bash
brew install dotnet dotnet@10 rustup zip unzip
rustup default stable      # the toolchain goes to /opt/ksp/brew/var/rustup, not ~/.rustup
```

## 3. Switching a shell to SDK 10

`dotnet@10` is keg-only: brew keeps it off the PATH, so `dotnet` means SDK 11 until a shell switches:

```bash
ksp_dotnet10         # from ksp-brew.env; prints: dotnet is SDK 10.0.404 in this shell
```

**The client needs the .NET Framework 4.7.2 reference assemblies.** `LmpClient.csproj` is an old-style `net472`
project; Linux has no Developer Pack, so without them the build stops with `MSB3644`. Restore Microsoft's
reference-assembly package once, outside the repository, then pass its folder to the build:

```bash
mkdir -p /tmp/refasm && cd /tmp/refasm && cat > refasm.csproj <<'XML'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net472</TargetFramework></PropertyGroup>
  <ItemGroup><PackageReference Include="Microsoft.NETFramework.ReferenceAssemblies.net472" Version="1.0.3" PrivateAssets="all" /></ItemGroup>
</Project>
XML
dotnet restore     # into $NUGET_PACKAGES (/opt/ksp/brew/var/nuget/packages)
FPO=$NUGET_PACKAGES/microsoft.netframework.referenceassemblies.net472/1.0.3/build/.NETFramework/v4.7.2
```

## 4. Building

The client builds against the game's own DLLs in `External/KSPLibraries/` (`*.dll` there is ignored by git; never
commit them). On this machine they come from the Linux game:

```bash
cp /opt/ksp/ksp-headless/KSP/KSP_Data/Managed/*.dll External/KSPLibraries/
```

```bash
# in a shell switched to SDK 10, with FPO set (sec. 3), from the repository's top folder
dotnet build LunaMultiPlayer.sln -c Release -p:FrameworkPathOverride=$FPO
dotnet test  LunaMultiPlayer.sln -c Release --no-build

# lmp-runner, on a branch that has it (lmp-cs05 or later)
cd LmpRustRunner && cargo build --release --locked
```

**Verified on 2026-12-05:** the whole solution builds with 0 errors (37 warnings), the client included; the tests
pass (LmpCommonTest 7, LmpMasterServerTest 1, ServerTest 27). `lmp-runner` from `lmp-cs12-craft-audit` builds
natively on Linux x86_64 (`cargo build --release --locked`, a 556 KB binary) and its 12 tests pass. It has not yet
run a server here: its README still lists Linux as untried.

## History

| When | What |
| --- | --- |
| 2026-12-05 | Verified by building: the solution, the tests and `lmp-runner`; the 4.7.2 reference assemblies for the client; `ksp_dotnet10` (Chris: "You should be able to compile everything here, can you verify?"). |
| 2026-12-05 | Written: the tools this fork needs on the Linux machine, the two .NET SDKs and the build commands (Chris: "Can you document this in the /opt/ksp/ksp-ai-bridge/CustomCodeDoc and /opt/ksp/LunaMultiplayer/CustomCodeDoc"). |
