---
name: lmp-rust-runner
description: lmp-runner, a small Rust program that runs the LunaMultiplayer server and looks after it -- a stop that lets the server save, its console on a local socket, restarts after a failure, a copy of the universe before each start, a part allowed on the server (allow-part) -- with what to install (Homebrew on macOS and Linux), how to build, run, start at login on macOS, run in Docker (on Alpine, or on Ubuntu 26.04 LTS), and move a server over to it
metadata:
  status: current -- macOS (Apple Silicon) built and tested natively and in Docker; Linux and Windows are backlog items
  owner: Chris
  written: 2026-12-04
  change-set: lmp-cs05
---

# LmpRustRunner -- lmp-runner

**What this is.** `lmp-runner` runs the LunaMultiplayer (LMP) server and stays in front of it. It was written for
this fork (change set [`lmp-cs05`](../CustomCodeDoc/change-sets/lmp-cs05-rust-runner.md)) to run the server natively
on a Mac, without Docker, and it runs in Docker too. This folder holds its code (`src/`), its builder (`build.sh`), a
launchd agent for macOS (`launchd/`) and its Docker files (`docker/`).

**What this is not.** It changes nothing in the server: `Server/` is built as upstream wrote it. How LMP itself is run
is upstream's [wiki](../wiki/Create-a-server.md).

| | |
| --- | --- |
| macOS, Apple Silicon | Built and tested: by hand, against the real server, and in Docker on Alpine 3.24 and on Ubuntu 26.04 LTS (2026-12-04) |
| macOS, Intel | Should build the same way (`osx-x64`); not tried |
| Linux | Backlog: written for it (same code, Homebrew on Linux), not tried |
| Windows | Backlog: not written yet; on Windows `lmp-runner` says so and exits |

## 1. Why

What the server itself does, read in its code (LMP 0.30.0):

- **It saves the universe only on Ctrl+C.** Ctrl+C (SIGINT) runs its closing save (`BackupSystem.RunBackup`, from
  `MainServer.cs`). Nothing in the server answers SIGTERM, which is how launchd, systemd and `docker stop` stop a
  program, so a plain stop closes it without that save. Upstream's Dockerfile works around this with
  `STOPSIGNAL SIGINT`.
- **Its console reads standard input.** Run as a service, with no input, the console stops ("End of stdin") and
  commands such as `/backup now` or `/say` can no longer be typed.
- **`/restartserver` starts `Server.exe`**, which exists only on Windows.
- **After a failure in its main thread it waits for Enter**, so that a window does not close; as a service it would
  hang there.
- **A settings file it cannot read is replaced by that file's defaults**, which for the master server, UPnP and the
  website mean public.

## 2. What lmp-runner does

- **Stops it so that it saves.** SIGTERM, SIGINT or SIGHUP to the runner reaches the server as one Ctrl+C. The runner
  waits for it to save and close (`--stop-timeout`, 60 s) and kills it only after that. A second stop signal kills at
  once.
- **Keeps its console.** `lmp-runner send /countclients` types a line into the server's console through a local
  socket; lines typed into the runner's own terminal go there too. `/restartserver` is done by the runner, as a
  restart.
- **Allows a part on the server.** `lmp-runner allow-part <name>...` adds part names to `Config/LMPModControl.xml`,
  after a copy, and restarts the server only when nobody is online; otherwise it says who is (sec. 6.1).
- **Starts it again** when it stops by itself, after 5 s, then 10, 20 ... up to 5 min between tries; a run of 10 min
  or more starts the count again. `--no-restart` stops the runner instead, with the server's exit status.
- **Copies the universe before each start** into `backups/runner-<date-time>/Universe` and keeps the newest 10
  (`--backup-keep`). After a failed start it makes no new copy, so a loop of failures cannot push out the good ones.
  Folders in `backups/` that do not start with `runner-` are never touched.
- **Ends a server stuck after a failure** by closing its console, then kills it if it has not closed.
- **Kills a server that cannot read a settings file**, before it can go public with defaults, and stops with exit
  status 1 (fix or remove the file the log names).
- **Acts only on the server's own lines** (`[time][Level]: message`, by their level), so what a player writes in the
  game's chat is not taken for one. The two lines that end a server (a settings file it cannot read, a failure of its
  main thread) are acted on only while it starts, the second also while it closes: at any other time they cannot
  come from the server, and are logged and left.
- **Refuses a second runner** on the same data folder (its socket answers), and a start while a server from an
  earlier runner still runs, so two servers never share one universe.

## 3. Requirements

### macOS, with Homebrew

```sh
xcode-select --install                    # Apple's command line tools: the C linker Rust needs, and git
# Homebrew, if it is not there yet: https://brew.sh
brew install rustup dotnet@10             # Rust's installer, and the .NET 10 SDK
export PATH="$(brew --prefix rustup)/bin:$PATH"   # Homebrew's rustup is keg-only; put this in ~/.zprofile too
rustup default stable                     # the Rust compiler and cargo
LmpRustRunner/build.sh --check            # PASS / FAIL for each of these
```

- **.NET:** the server needs .NET 10. `dotnet@10` is the .NET 10 SDK. With only a newer SDK (`brew install dotnet`
  once it moves on), `build.sh` still builds the server from a copy whose `global.json` lets the newer SDK do it.
- **rsync** comes with macOS.
- **The server needs no .NET installed to run**: `build.sh` makes it self-contained, carrying its own .NET 10. It
  refuses to run on any other version, so a build that relies on an installed .NET only works where exactly .NET 10
  is installed.

### Linux, with Homebrew (backlog: not tried yet)

```sh
# Homebrew's own needs first (https://docs.brew.sh/Homebrew-on-Linux): build-essential, procps, curl, file, git
brew install rustup gcc rsync             # Rust's installer, a C linker, rsync
brew install dotnet@10                    # if Homebrew has it for Linux; else Microsoft's packages for your system
export PATH="$(brew --prefix rustup)/bin:$PATH"
rustup default stable
sudo apt install libicu-dev               # ICU, which .NET needs on Linux; from the system (dnf: libicu)
LmpRustRunner/build.sh --check
```

### Docker (macOS or Linux)

Docker with Compose v2 and BuildKit: on macOS `brew install --cask docker` (Docker Desktop), on Linux Docker Engine.
No Rust or .NET is needed on the computer: the image builds both.

## 4. Build

```sh
LmpRustRunner/build.sh                    # both, into LmpRustRunner/dist/<rid>/ (osx-arm64 on an Apple Silicon Mac)
LmpRustRunner/build.sh --runner           # lmp-runner only
LmpRustRunner/build.sh --server           # the server only
```

`dist/osx-arm64/` then holds `lmp-runner` and `server/` (the server, about 88 MB with its .NET). The server is built
from a copy of its source in `target/server-src`, never in upstream's folders. `target/` and `dist/` are not
committed. If NuGet hangs while restoring, try `DOTNET_SYSTEM_NET_DISABLEIPV6=1 LmpRustRunner/build.sh`.

## 5. Run it by hand

The data folder holds the server's `Config/`, `Universe/`, `Plugins/` and `logs/` (a new server: sec. 9 first).

```sh
LmpRustRunner/dist/osx-arm64/lmp-runner run --data-dir "$HOME/lmp-server"
```

It runs in the foreground, with the server's output and its own lines (`[lmp-runner ...]`). Ctrl+C stops both, the
server saving first. Options: `lmp-runner --help`. Everything after `--` goes to the server (`-- --memorydiag`).

## 6. The console and the control commands

```sh
export LMP_DATA_DIR="$HOME/lmp-server"     # or give --data-dir to each command
lmp-runner status                          # ok running pid=... up=...s ready=yes starts=1 ...
lmp-runner send /countclients              # a console line; the reply is in the server's log
lmp-runner send /say The server restarts in 5 minutes
lmp-runner send /backup now
lmp-runner restart                         # it saves, closes, starts again
lmp-runner stop                            # it saves, closes; then the runner ends
lmp-runner allow-part aiBridgeComputer     # allows a part; restarts only if nobody is online (sec. 6.1)
```

They talk to the runner through `DATA/runner/control.sock`. A reply starts `ok` (exit status 0) or `error:` (1).

### 6.1 Allowing a part: `allow-part`

The server refuses a vessel with a part that is not in `<AllowedParts>` in `Config/LMPModControl.xml`, and reads that
file only when it starts. `allow-part` adds part names to it, then restarts the server so that it reads them, but
only when nobody is online:

```sh
lmp-runner allow-part aiBridgeComputer                 # one part
lmp-runner allow-part partA partB.v2                   # several
lmp-runner allow-part --no-restart partA               # the file only; the server reads it at its next start
```

1. **The names are checked:** letters, digits, `.`, `_` and `-` (not first), at most 128 each, as KSP names its parts
   (the `name =` in a part's `.cfg`). Anything else is refused and nothing is changed.
2. **Names already listed** (exactly: `<string>name</string>`, outside a comment) are left. If every name is, nothing
   is written and the server is not restarted.
3. **The file is copied** to `backups/LMPModControl-<date-time>-before-allow-part.xml`, the new names go right after
   `<AllowedParts>`, one per line, and the file is replaced in one step (written beside it, then renamed over it), so
   the server never finds half a file. Its byte-order mark, line ends and indent stay as they were. A file with no
   `<AllowedParts>`, with two, or not in UTF-8 is refused and left as it is. These copies are never removed.
4. **Who is online:** the runner types `/countclients` and `/listclients` into the server's console. Only if both say
   nobody (`Online Players: 0`, then `No Clients connected`) does it restart the server: Ctrl+C, the server's save,
   the copy of the universe, the start (sec. 2). Otherwise it says who is online and does not restart; the parts are
   allowed from the next restart (`lmp-runner restart` once nobody is playing). No clear answer within 6 s counts as
   someone online.

The reply is one line (exit status 0 for `ok`, 1 for `error:`, 2 for a bad command line):

| Case | Reply |
| --- | --- |
| Added, nobody online | `ok added: partA; copy before: backups/LMPModControl-20261204-193849-before-allow-part.xml; nobody online: restarting (the server saves, closes and starts again)` |
| Added, players online | `ok added: partA; copy before: backups/...; not restarted: online now: playerA, playerB (2); the parts are allowed from the next restart (lmp-runner restart once nobody is playing)` |
| Listed already | `ok nothing to change: already allowed: partA; not restarted` |
| Some new, some listed | `ok added: partB (already allowed: partA); copy before: ...` and the rest as above |
| `--no-restart` | `ok added: partA; copy before: ...; not restarted (--no-restart): the server reads the file at its next start` |
| The server not running (between tries) | `ok added: ...; the server is not running: it reads the file when it starts` |
| The server starting, stopping or restarting | `ok added: ...; not restarted: the server is still starting; ...`, `the server is stopping: ...` or `a restart is under way: ...` |
| No answer from the server | `ok added: ...; not restarted: the server did not say who is online within 6 s; lmp-runner restart once nobody is playing` |
| A second `allow-part` while the first waits | `error: an allow-part is still waiting for the server to say who is online; try again in a few seconds` |
| The file missing | `error: Config/LMPModControl.xml is not in the data folder (the server writes it at its first start); nothing changed` |
| A name refused | `error: "a b" is not a part name (letters, digits, '.', '_' and '-', not first; at most 128)` |

**Who runs it:** the operator, at the server: natively as the user the runner runs as, in Docker with `docker exec`
(sec. 8). Players cannot reach it (sec. 11): a player, or an AI flying for one, who needs a part asks in the game's
chat, and the operator runs it. The file counts only when mod control is on (`ModControl` in `GeneralSettings.xml`,
on by default).

## 7. Start at login (macOS)

`launchd/local.lmp-runner.plist` is a template for a launchd agent: it starts the runner at login and again if it
fails, and gives it 90 s to stop. Put the runner somewhere that stays (not `dist/`, which a build replaces):

```sh
mkdir -p "$HOME/lmp-runner" && cp -R LmpRustRunner/dist/osx-arm64/* "$HOME/lmp-runner/"
sed -e "s#@RUNNER@#$HOME/lmp-runner/lmp-runner#" -e "s#@DATA_DIR@#$HOME/lmp-server#g" \
  LmpRustRunner/launchd/local.lmp-runner.plist > "$HOME/Library/LaunchAgents/local.lmp-runner.plist"
launchctl bootstrap "gui/$(id -u)" "$HOME/Library/LaunchAgents/local.lmp-runner.plist"   # start now and at login
launchctl print "gui/$(id -u)/local.lmp-runner" | grep -E "state|pid"                     # is it running?
launchctl bootout "gui/$(id -u)/local.lmp-runner"         # stop it (the server saves) and not at login
```

Its log is `DATA/logs/lmp-runner.out.log` (the server's output) and `lmp-runner.err.log` (the runner's lines).
`launchctl kickstart -k "gui/$(id -u)/local.lmp-runner"` restarts the runner and the server with it;
`lmp-runner restart` restarts only the server.

## 8. Docker

`docker/Dockerfile` builds the server and `lmp-runner` into one image; `docker/compose.yaml` runs it.

```sh
cd LmpRustRunner/docker
LMP_DATA_DIR="$HOME/lmp-server" docker compose up -d --build
docker compose exec lmp-server lmp-runner status
docker compose exec lmp-server lmp-runner send /countclients
docker compose exec lmp-server lmp-runner allow-part aiBridgeComputer    # sec. 6.1
docker compose logs -f
LMP_DATA_DIR="$HOME/lmp-server" docker compose stop       # the server saves, then the container stops
```

- **The data folder** is mounted as five folders: `Config/`, `Universe/`, `Plugins/`, `logs/` and `backups/` (the
  copies made before each start). In the container it is `/LMPServer`, as in upstream's image.
- **The game port** is published on `127.0.0.1` (this computer only) unless `LMP_BIND=0.0.0.0` (every network the
  computer is on, for games on other computers). `LMP_PORT` changes the host's port. The web page (TCP 8900) is not
  published.
- **The server runs as `lmp`** (uid 1000, `LMP_UID` to change), not root. On Linux the data folder must belong to
  that uid; make the five folders before the first start, or Docker makes them owned by root.
- **`docker stop`** sends SIGTERM; the runner turns it into the server's Ctrl+C. Compose allows 90 s.
- **`allow-part`** (sec. 6.1) runs as `lmp` inside the container: `docker exec lmp-server lmp-runner allow-part
  <name>...`. It changes the mounted `Config/LMPModControl.xml` and puts its copy in the mounted `backups/`. In the
  container the date and time in the copies' names are UTC, as in the universe copies'.
- Next to upstream's `Dockerfile_Server`, this image also runs on Alpine 3.24, the release the .NET 10 SDK image is
  built on (upstream's file used 3.20, past its support, until `lmp-cs06`), and sends Docker only the folders it
  builds from (`docker/Dockerfile.dockerignore`).

**On Ubuntu 26.04 LTS.** `docker/Dockerfile.ubuntu` builds the same image on Ubuntu 26.04 LTS instead of Alpine, for
a computer whose other containers are Ubuntu, or when glibc is wanted rather than musl. `docker/compose.ubuntu.yaml`
switches compose to it and changes nothing else:

```sh
cd LmpRustRunner/docker
LMP_DATA_DIR="$HOME/lmp-server" docker compose -f compose.yaml -f compose.ubuntu.yaml up -d --build
docker compose exec lmp-server lmp-runner status                 # the other commands as above
```

To make it the default, put `COMPOSE_FILE=compose.yaml:compose.ubuntu.yaml` in `docker/.env`. The image is
`lmp-runner:ubuntu` (the Alpine one `lmp-runner:local`); both use the container name `lmp-server` and the same data
folder, so run one at a time. In it the server is published for glibc (`linux-x64`, `linux-arm64`) from Microsoft's
`sdk:10.0-resolute` image, `lmp-runner` is built with Ubuntu's own Rust, and .NET's needs come from apt
(`libicu78`, `libssl3t64`, `ca-certificates`, `tzdata`). Ubuntu's image has a user `ubuntu` on uid 1000; it is
removed so that `lmp` can have that uid. At the next Ubuntu release, change `UBUNTU_VERSION`, the SDK image's tag
and the `libicu` number together.

## 9. A new server's settings

A server that starts with no `Config/` writes upstream's defaults, and with them **lists itself publicly** on LMP's
master servers with its address, **opens the router** (UPnP) and serves a web page. For a private server, write these
three before its first start (or start it once with no network, then change them):

| File in `Config/` | Setting |
| --- | --- |
| `MasterServerSettings.xml` | `<RegisterWithMasterServer>false</RegisterWithMasterServer>` |
| `ConnectionSettings.xml` | `<Upnp>false</Upnp>` |
| `WebsiteSettings.xml` | `<EnableWebsite>false</EnableWebsite>` |

Set a password in `GeneralSettings.xml` too. More: [`CustomCodeDoc/review/call-home-findings.md`](../CustomCodeDoc/review/call-home-findings.md)
(`lmp-F02`).

## 10. Moving a server from upstream's container

Done for our own server on 2026-12-04, to the Ubuntu image: the steps and what was seen are in
[`lmp-cs07`](../CustomCodeDoc/change-sets/lmp-cs07-runner-ubuntu.md) sec. 6.

The same data folder works: upstream's image and this one both keep it in `/LMPServer`.

1. Only when nobody is playing: every game off the server.
2. Copy `Universe/` aside (`backups/` is a good place).
3. Stop the old container: `docker stop <name>`. Its `STOPSIGNAL SIGINT` lets the server save.
4. Start the runner on the same folder: by hand (sec. 5), at login (sec. 7) or in Docker (sec. 8), on the same port.
5. Join from a game; check the log for "All systems up and running" and the game for the universe as it was.
6. Keep the old container (stopped) until the new server has run for a while; `docker start <name>` goes back (stop
   the runner first: both cannot hold the port).

## 11. Security

- **Natively, the server runs as you** and can read what you can; in Docker it sees only its five folders and runs as
  `lmp`. Natively, keep it on a network you trust, as with any LMP server.
- **The control socket** is in a folder only you can open (0700), the socket itself 0600, and each caller is checked
  to be the same user (or root). Whoever can use it can type any console command (`/kick`, `/ban`, `/clearvessels`,
  `/nukeksc`), as at the server's own console. A request is one line of at most 1024 bytes, read within 5 s.
- **`allow-part` is for the operator only.** It works through the control socket alone (in Docker, only by `docker
  exec` into the container), never over the game's network or its chat. It changes one file, after a copy. The names
  are checked by the command and again by the runner (letters, digits, `.`, `_`, `-`), so nothing but
  `<string>name</string>` lines can be written into it. It restarts the server only when the server itself says
  nobody is online.
- **Only the server's own lines are acted on** (sec. 2): text a player writes in chat is not taken for the server's,
  and the lines that end a server count only while it starts (or closes).
- **LMP's game traffic is not encrypted** (upstream's design): keep it to your own network. The Docker setup
  publishes on `127.0.0.1` by default.
- **One dependency**, `libc` (the Rust project's own), with `Cargo.lock` committed and every build `--locked`.
- **A settings file the server cannot read** gets it killed before it can go public with defaults (sec. 2).

## 12. Troubleshooting

| What you see | What to do |
| --- | --- |
| `cargo --version` answers `rustup-init` | Old links in `~/.cargo/bin` point at Homebrew's `rustup-init`, which no longer forwards commands. Put `$(brew --prefix rustup)/bin` first in `PATH`; `build.sh` finds it by itself |
| NuGet hangs while restoring | `DOTNET_SYSTEM_NET_DISABLEIPV6=1 LmpRustRunner/build.sh` |
| The server says "Incorrect .NET runtime detected" | It was built to use an installed .NET that is not 10. Use `build.sh`'s server (self-contained) |
| `another lmp-runner is answering on ...` | A runner already looks after this data folder: `lmp-runner status`, or stop it |
| `a server started by an earlier lmp-runner (pid N) is still running` | Stop it (`kill -INT N`: it saves), then start again |
| `cannot make the socket ... under 104 bytes` | The data folder's path is too long for a Unix socket: `--socket` with a shorter path |
| The server fails to bind its port | Another server holds it (an old container?): `lsof -nP -iUDP:8800` |
| In Docker: an error about `LunaTimeMutex` at start | The image's user has no home folder (.NET 10 keeps the lock under `$HOME/.dotnet`); this Dockerfile makes one, keep it if you change the image |
| In Docker on Linux: permission denied in a data folder | It belongs to another uid: `chown -R 1000:1000` the five folders, or set `LMP_UID` |
| `allow-part` says `not restarted: online now: ...` | Players are on. The parts are in the file already: `lmp-runner restart` once they have left |
| `allow-part` says `... is not in the data folder` | The server has not started once on this data folder (it writes the file then): start it, then run `allow-part` again |
| `warning: the line above says the server failed, but it came while the server was up and running` | Not from the server: it reads its settings only at its start. The runner leaves the server running; nothing to do |

## 13. Files

| File | What |
| --- | --- |
| `Cargo.toml`, `Cargo.lock` | The crate and its one dependency, locked |
| `src/main.rs` | The command line |
| `src/supervisor.rs` | `run`: starts the server, handles stops, restarts, the console, the output it acts on |
| `src/control.rs` | The control socket and the client commands |
| `src/modcontrol.rs` | `allow-part`: the check of part names and the edit of `Config/LMPModControl.xml` |
| `src/backup.rs` | The copy of the universe before each start, and of a file before a change |
| `src/unix.rs` | The system calls: signals, the caller check, the local time |
| `build.sh` | Builds both for this computer; `--check` lists what is missing |
| `launchd/local.lmp-runner.plist` | The macOS launchd agent template |
| `docker/Dockerfile`, `docker/Dockerfile.dockerignore`, `docker/compose.yaml` | The Docker image and how to run it |
| `docker/Dockerfile.ubuntu`, `docker/Dockerfile.ubuntu.dockerignore`, `docker/compose.ubuntu.yaml` | The same image on Ubuntu 26.04 LTS, and the compose file that picks it |

## 14. Backlog

| # | Item |
| --- | --- |
| B1 | **Linux**: build and run natively with Homebrew on Linux (sec. 3), the same tests as on macOS (lmp-cs05 sec. 4); a systemd unit to match the launchd agent; on Linux, `PR_SET_PDEATHSIG` so that the server gets Ctrl+C if the runner is killed |
| B2 | **Windows**: the runner has no Windows code yet. Needs: a console Ctrl+C sent to the server (`GenerateConsoleCtrlEvent`, which upstream's `WinExitSignal` answers), a named pipe in place of the Unix socket, a service or a scheduled task in place of launchd, `build.ps1` in place of `build.sh` |
| B3 | The launchd agent tried on the Mac that runs the games, at the switch from the container (sec. 10) |
| B4 | Two games on the server under the runner: join, play, `lmp-runner restart` with both connected |
| B5 | A stop in the first second of a start: what the server's save writes before its universe has loaded (the copy made before the start covers it meanwhile) |
| B6 | Intel Mac (`osx-x64`) and the arm64 Docker image on a Linux arm64 computer |
| B7 | `allow-part --restart-when-empty`: keep asking, and restart once the last player has left (now: the operator runs `lmp-runner restart` later) |
| B8 | `allow-part` with two games joined: the "online now" reply and no restart, with real clients (tried only with a stand-in server, `lmp-cs08` sec. 4) |

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written with lmp-runner 0.1.0 (Chris: "Can you make a cs for a rust runner and we will work on the OSX version for now and document the requirements. Let us put the code and builder and README.md in .../LmpRustRunner. Document what is needed for a OSX brew install and everything else in the README.md file, and we will test it also in Linux and Window as a Backlog item in the cs"; then "The Rust can also be deployed for Docker container and we can also put in the LmpRustRunner the docker files and compose file"; "we use brew for the Linux and OSX install of needed files, if we can"). |
| 2026-12-04 | Sec. 8: the image on Alpine 3.24 (`docker/Dockerfile` 0.1.1), with `lmp-cs06` (Chris: "Can you create a PR for the docker issue/concern and fix it"). |
| 2026-12-04 | Sec. 8 and 13: the image on Ubuntu 26.04 LTS too, with `lmp-cs07` (Chris: "For the Rust runner can you ALSO create a docker container also with Ubuntu 26.04 LTS"). The Alpine image no longer stores the server twice (`docker/Dockerfile` 0.1.2). |
| 2026-12-04 | Sec. 2, 6.1, 8, 11 to 14: `allow-part`, with `lmp-cs08`, lmp-runner 0.2.0 (Chris: "'lmp-runner allow-part <name>...' backs up LMPModControl.xml, adds the parts, and restarts the server only when nobody is online (otherwise it says who is). Operator-only (docker exec / the runner's local socket)"). The runner acts only on the server's own lines. |
