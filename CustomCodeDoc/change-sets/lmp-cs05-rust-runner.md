---
name: lmp-cs05-rust-runner
description: "Change set lmp-cs05 -- LmpRustRunner/, lmp-runner, a small Rust program that runs the LunaMultiplayer server natively on macOS (and in Docker): a stop that lets the server save, its console on a local socket, restarts, a copy of the universe before each start; with its builder, a launchd agent, Docker files and a README; the tests made on macOS, and Linux and Windows as backlog items. It changes no upstream file"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# lmp-cs05 -- lmp-runner, a runner for the LMP server

| | |
| --- | --- |
| **Change set** | `lmp-cs05` |
| **Status** | `AWAITING REVIEW` (2026-12-04): built and tested on macOS (Apple Silicon), natively and in Docker (sec. 4). In pull request [mrchriswanderson/LunaMultiplayer#1](https://github.com/mrchriswanderson/LunaMultiplayer/pull/1), branch `lmp-cs05-rust-runner`. Not in use yet: the server still runs in upstream's container. Linux and Windows: backlog (sec. 5) |
| **Touches** | `LmpRustRunner/` only: new, 14 files ([`LmpRustRunner/README.md`](../../LmpRustRunner/README.md) lists them). **No upstream file is changed**, so nothing can collide in a merge |
| **Upstream** | Not offered: our own tool, written for how we run the server. Two things found while making it are upstream findings (`lmp-F06`, `lmp-F07` in [review/libraries-review.md](../review/libraries-review.md)) |
| **By** | Claude Opus 5.5 (AI agent), on Chris's request |

## 1. Why (Chris, 2026-12-04)

The LMP server for our two games runs in Docker, from upstream's `Dockerfile_Server`. Asked whether it could run on
the Mac without Docker, the development session built the server natively for Apple Silicon (it builds and starts)
and found what a service would be missing (the README's sec. 1, from the server's code). Chris: "Can you make a cs
for a rust runner and we will work on the OSX version for now and document the requirements. Let us put the code and
builder and README.md in .../LunaMultiplayer/LmpRustRunner. Document what is needed for a OSX brew install and
everything else in the README.md file, and we will test it also in Linux and Window as a Backlog item in the cs."
Then: "The Rust can also be deployed for Docker container and we can also put in the LmpRustRunner the docker files
and compose file"; "Note we use brew for the Linux and OSX install of needed files, if we can"; "Let us create a PR in
our repo for this request."

## 2. The change

All in `LmpRustRunner/`, each file with our header and Change Log footer:

| File | What |
| --- | --- |
| `Cargo.toml`, `Cargo.lock` | The `lmp-runner` crate, 0.1.0; one dependency, `libc` 0.2.191, locked |
| `src/main.rs`, `supervisor.rs`, `control.rs`, `backup.rs`, `unix.rs` | The runner: the command line; the loop that runs the server; the control socket; the copy of the universe; the system calls |
| `build.sh` | Builds the runner and a self-contained server for this computer into `dist/<rid>/`; `--check` lists what is missing |
| `launchd/local.lmp-runner.plist` | A launchd agent template for macOS (start at login, 90 s to stop) |
| `docker/Dockerfile`, `docker/Dockerfile.dockerignore`, `docker/compose.yaml` | The server and the runner in one image, run as a user that is not root |
| `README.md`, `.gitignore` | Requirements (Homebrew on macOS and Linux), build, run, console, launchd, Docker, a new server's settings, moving a server, security, troubleshooting, backlog |

**How it works**, in short (the code's headers say more): one loop owns all state and takes events from threads (stop
signals through `sigwait`, control requests, terminal lines, marks in the server's output). The server runs in its own
process group with stdin, stdout and stderr piped through the runner. A stop is sent to it as SIGINT; it is killed
only after `--stop-timeout`. The control socket is a Unix socket in a 0700 folder, with the caller's user checked.

**Decisions:**

- **Rust with only `libc`.** No `clap`, `signal-hook`, `tokio` or `nix`: the command line is read by hand, signals
  are taken with `sigwait` in one thread. One dependency to review, maintained by the Rust project.
- **SIGINT, never SIGTERM, to the server**: the server's only save on closing hangs off Ctrl+C.
- **The server's signal state is cleared before it starts** (no blocked signals, default actions). Testing showed that
  Rust's spawning passes the runner's blocked stop signals on to the child (macOS, Rust 1.92), and that a shell's
  background job starts with SIGINT ignored, which .NET keeps. Either way the server would never have seen Ctrl+C.
- **A settings file the server cannot read stops it at once**, because the server would carry on with that file's
  defaults, which are public (`lmp-F02`).
- **The server is built from a copy** (`target/server-src`) so that `build.sh` never writes into upstream's folders,
  and so that a newer .NET SDK can build it without changing upstream's `global.json`.
- **Docker: Alpine 3.22, a user that is not root, with a home folder** (sec. 4, test D2). Alpine 3.24 since
  [`lmp-cs06`](lmp-cs06-docker-alpine.md), the release of the SDK image. The same image on Ubuntu 26.04 LTS, beside
  it, since [`lmp-cs07`](lmp-cs07-runner-ubuntu.md).

**Not taken:** a shell script with `trap` and launchd (stops and restarts, but no console and no output marks);
launchd alone (it can only send SIGTERM); `signal-hook` (a second and third crate for what `sigwait` does); changing
the server so that it saves on SIGTERM (an upstream change, a separate change set if wanted, and the runner would
still be needed for the console).

## 3. Requirements

In [`LmpRustRunner/README.md`](../../LmpRustRunner/README.md) sec. 3. On this Mac (2026-12-04): Homebrew's `rustup`
(Rust 1.92.0), Apple's command line tools (the linker), Homebrew's `dotnet` (only the .NET 11 SDK, so `build.sh` built
the server's copy with a loosened `global.json`), rsync from macOS; Docker Desktop for the image.

## 4. Tested (2026-12-04, macOS 26.6 on Apple Silicon)

| # | Test | Result |
| --- | --- | --- |
| U | `cargo test`: the command line, requests, output marks, the universe copy and pruning, the local time; `cargo clippy -D warnings` | 12 passed; no warnings |
| B | `build.sh --check`, then `build.sh` | All PASS; `dist/osx-arm64/lmp-runner` and `server/Server`, both arm64, 89 MB |
| F1 | A stand-in server (a script that answers SIGINT as LMP does): console line, `/restartserver`, `restart` then SIGTERM during it | Line reached its console; restart saved and started again; SIGTERM during a restart became a stop; universe copied before each start |
| F2 | Stand-in: failure in its main thread | Console closed, the server ended, started again after 5 s; `stop` during the pause ended the runner |
| F3 | Stand-in that ignores SIGINT; then two stop signals | Killed after `--stop-timeout`; the second signal killed at once |
| F4 | `--no-restart` | The runner ended with the server's exit status (3) |
| F5 | A second runner on the same folder | Refused: "another lmp-runner is answering" |
| F6 | The runner started in the background by a shell | First failed (the server never saw SIGINT: blocked and ignored signals inherited); fixed (sec. 2); passed |
| R1 | **The real server** (LMP 0.30.0 built by `build.sh`), a copy of our universe and settings without the password file, `127.0.0.1:8801` | Up in 2 s; `/countclients` answered through the socket; SIGTERM to the runner, then the server's "Exiting... Performing backups... Backups done"; runner exit 0 |
| D1 | `docker build` of `docker/Dockerfile` | Built (292 MB); 110 KB sent to Docker (the ignore file works) |
| D2 | The image on a scratch folder, `127.0.0.1:8802` | First failed: the server stopped at its start as user `lmp` ("LunaTimeMutex"), because .NET 10 keeps named locks under `$HOME` and the user had none; root was fine. Fixed (the user gets a home folder); then up in 2 s, `docker exec ... status` and `send` answered, `docker stop` gave the server's save, exit 0 |
| C | `docker compose config` with and without `LMP_DATA_DIR` | Valid; refuses to run without it |

The scratch folders (copies of the settings and universe) were deleted after the tests. Nothing ran on port 8800,
and the server in use was not touched.

**Still to test** (before it replaces the container): the launchd agent on this Mac; two games joined to a server
under the runner (README backlog B3, B4).

## 5. Backlog

From [`LmpRustRunner/README.md`](../../LmpRustRunner/README.md) sec. 14:

| # | Item |
| --- | --- |
| B1 | **Linux** (Chris: "we will test it also in Linux ... as a Backlog item"): build and run natively with Homebrew on Linux, the tests of sec. 4, a systemd unit, `PR_SET_PDEATHSIG` |
| B2 | **Windows** (Chris: "... and Window as a Backlog item"): not written yet. A console Ctrl+C to the server, a named pipe for control, a service or scheduled task, `build.ps1` |
| B3 | The launchd agent on the Mac that runs the games, at the switch from the container |
| B4 | Two games on the server under the runner |
| B5 | A stop in the first second of a start: what the server's save writes before its universe has loaded |
| B6 | Intel Mac (`osx-x64`); the arm64 image on a Linux arm64 computer |

## 6. Upstream and merges

No upstream file is changed: an upstream merge cannot collide with it. If upstream changes what the runner relies on
(the "[Fatal]: " and "All systems up and running" lines, SIGINT for the save, `--data-directory`, the folders the
server is built from), `supervisor.rs`, `build.sh` and the Dockerfile must follow; their headers list it.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written with lmp-runner 0.1.0, built and tested on macOS (sec. 4), on branch `lmp-cs05-rust-runner` for a pull request in our fork (Chris: "Let us create a PR in our repo for this request"). |
| 2026-12-04 | The image on Alpine 3.24 (`docker/Dockerfile` 0.1.1), with `lmp-cs06`. |
| 2026-12-04 | An image on Ubuntu 26.04 LTS too, and the Alpine image without its second copy of the server (292 MB to 161 MB; test D1's size is from before), with `lmp-cs07`. |
| 2026-12-04 | In use: our test games' server runs under lmp-runner, in `lmp-cs07`'s Ubuntu image ([lmp-cs07](lmp-cs07-runner-ubuntu.md) sec. 6). |
