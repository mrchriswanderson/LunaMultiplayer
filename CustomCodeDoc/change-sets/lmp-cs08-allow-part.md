---
name: lmp-cs08-allow-part
description: "Change set lmp-cs08 -- lmp-runner allow-part <name>...: adds part names to the server's Config/LMPModControl.xml after a copy into backups/, written in one step with its format kept, then restarts the server (it saves) only when the server says nobody is online, else says who is. Operator-only, through the runner's control socket (docker exec in Docker). With it, the runner acts only on the server's own output lines. lmp-runner 0.2.0, tested on macOS natively against the real server and in Docker. It changes no upstream file"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# lmp-cs08 -- lmp-runner allow-part: a part allowed on the server

| | |
| --- | --- |
| **Change set** | `lmp-cs08` |
| **Status** | `AWAITING REVIEW` (2026-12-04): built and tested on macOS (Apple Silicon), natively against the real server and in Docker (sec. 4). Committed on branch `lmp-cs08-allow-part` (its own worktree), which is built on `lmp-cs07-runner-ubuntu`; not pushed. **Not deployed: the live server still runs lmp-cs07's image; deploying needs a rebuild of its image and a restart, on Chris's word** (sec. 6) |
| **Touches** | `LmpRustRunner/`: new `src/modcontrol.rs` (0.1.0); `src/main.rs`, `src/control.rs`, `src/supervisor.rs`, `src/backup.rs` (each 0.2.0); `Cargo.toml` (0.2.0) and `Cargo.lock` (lmp-runner 0.2.0); `README.md`. **No upstream file is changed** |
| **Upstream** | Not offered: our own tool |
| **By** | Claude Opus 5.5 (AI agent), on Chris's request |

## 1. Why (Chris, 2026-12-04)

"Runner: allow-part command -- Yes - now would be nice - LMP fork, lmp-cs08: 'lmp-runner allow-part <name>...'
backs up LMPModControl.xml, adds the parts, and restarts the server only when nobody is online (otherwise it says who
is). Operator-only (docker exec / the runner's local socket). A player agent asks in chat"; the operator runs it.

The server refuses a vessel holding a part that is not in `<AllowedParts>` in `Config/LMPModControl.xml`
(`Server/System/Vessel/VesselDataUpdater.cs`; the client checks too), and reads that file only when it starts
(`MainServer.cs`, `LoadSettingsAndGroups`). A new part, such as a mod's, meant: open the file in the data folder, add
a line in its form, and restart the server at a moment when nobody plays. `allow-part` does those steps, and checks
the moment with the server itself.

## 2. The change

| File | What |
| --- | --- |
| `src/modcontrol.rs` | New (0.1.0). The check of part names; the edit of `<AllowedParts>` as text; the copy before and the write in one step |
| `src/main.rs` | 0.2.0: the command `allow-part [--no-restart] <part name>...`; the names checked before anything is sent (a bad one: exit status 2); the help |
| `src/control.rs` | 0.2.0: the request `allow-part [--no-restart] <name>...`, its names checked again, whoever sent it |
| `src/supervisor.rs` | 0.2.0: the change, the question who is online (`/countclients`, `/listclients`), the restart or the reason there is none; the output marks only from the server's own lines (sec. 2.2) |
| `src/backup.rs` | 0.2.0: `backup_file`, the copy of a file into `backups/` before a change |
| `Cargo.toml`, `Cargo.lock` | lmp-runner 0.2.0; still one dependency, `libc` |
| `README.md` | Sec. 2, sec. 6.1 (new: the command, its steps and every reply), sec. 8 (Docker), 11 (security), 12, 13, 14 (backlog B7, B8), History |

### 2.1 How it works

`lmp-runner allow-part partA partB` sends one request on the control socket; the supervisor, which owns the server's
console, does the rest in its loop:

1. The names are checked (letters, digits, `.`, `_`, `-`, not `-` first, at most 128), each kept once.
2. The file is read. Names it lists already (exactly `<string>name</string>`, outside a comment) are left; if that is
   all of them, the reply says so, and nothing is written or restarted.
3. The file is copied to `backups/LMPModControl-<local time>-before-allow-part.xml`; the new names go right after
   `<AllowedParts>`, one per line, with the indent of the names below and the file's line end and byte-order mark;
   the result is read back the same way to check every name is in it; then it is written beside the file under a
   hidden name, with the old file's owner and permissions, and renamed over it.
4. If the server is up and nothing else is under way, `/countclients` and `/listclients` are typed into its console.
   Only if they answer `Online Players: 0` and `No Clients connected` is the server restarted, by the runner's own
   restart (Ctrl+C, its save, the copy of the universe, the start). Otherwise the reply names who is online, or why
   it is not known, and the server keeps running; the parts count from its next start.

The reply is one line: README sec. 6.1 lists each case.

### 2.2 Found while making it: the output marks

The runner acts on a few of the server's output lines (`lmp-cs05`). It looked for them anywhere in a line, and the
server prints each chat message as a line of its own ("[time][Chat]: name: text"). So a chat message holding the
words of a server failure line was taken for one: tried with a stand-in server (sec. 4, S6), lmp-runner 0.1.0 killed
the server at once, without its save, and stopped. The client marks this change adds (`Online Players: ...`) would
have had the same weakness. Now:

1. **A line counts only if it starts as the server's own** (`[HH:mm:ss][Level]: `, from `LmpCommon/BaseLogger.cs`)
   **and only for its level:** `LMP` (upstream's `LunaLog.Normal`) for "up and running" and the client answers,
   `Fatal` for failures. Colour codes before it are skipped.
2. **The two marks that end a server count only when the server can print them:** "cannot read a settings file"
   only before "up and running" (the server reads its settings only at its start, before it takes any player), and
   "error in the main server thread" before it or while the server closes (once up, its main thread only waits for
   the Ctrl+C that closes it). At any other time the runner logs a warning and leaves the server running.

**Decisions:**

- **A runner command, not a script beside it:** the runner already owns the server's console (needed to ask who is
  online) and the restart that lets the server save; its socket admits only its own user or root, which makes the
  command operator-only natively and, in Docker, reachable only by `docker exec`.
- **The file is edited as text**, with no XML library: the runner keeps its one dependency, and an XML library would
  write the whole file again (its order, comments and byte-order mark). The server writes this file in one fixed form
  (`LunaXmlSerializer`); anything else (no `<AllowedParts>`, two of them, a short empty form, a comment left open,
  UTF-16) is refused and the file left as it was.
- **Exact match**, as the server compares the names (`List<string>.Contains`, `Except`): case and spaces count, so
  ` partA ` or `parta` does not list `partA`.
- **New names right after `<AllowedParts>`**, as Chris put it, in the order given.
- **Names checked twice:** by the command (exit status 2, nothing sent) and by the runner, whatever sends the request,
  so only `<string>name</string>` lines can ever be written. Not `-` first, so a name is never taken for an option.
- **A copy before each change**, in `backups/` beside the universe copies and named in their style (with `-1`, `-2`
  for two in one second). They are files, and the pruning touches only `runner-*` folders, so they are kept.
- **Written in one step:** the new text goes into `Config/` itself under a hidden name, is flushed, gets the old
  file's owner and permissions, and is renamed over the file. In Docker `Config/` is a mount of its own; a file
  written anywhere else could not be renamed into it.
- **Who is online, from both answers, in order:** nobody only when `/countclients` says 0 and `/listclients` says
  no clients. Players, a pair that disagrees (someone joined in between), answers in another order, or no answer
  within 6 s: no restart. The 6 s: the server's console takes one line every 500 ms, and the control socket waits
  10 s for the supervisor's reply.
- **No restart when the server is starting, stopping, restarting or not running:** the reply says when it will read
  the file.
- **`--no-restart`** (the file only) was simple and is in. **`--restart-when-empty`** (keep asking, restart once the
  last player has left) is backlog B7.
- **One `allow-part` at a time:** a second while the first waits for the server is refused.
- **Exit status 0 when the file was changed**, restarted or not; the reply says which.

**Not taken:** an XML library (above); `allow-part` with the runner stopped (the runner is what asks who is online
and restarts safely; with it stopped the file can be edited by hand); a `/say` warning or a countdown before the
restart (it restarts only with nobody online); removing a part (not asked for); reading `GeneralSettings.xml` to see
whether mod control is on (that file holds the server's password; the README says the file counts only when it is
on, the default); tying each answer to the echo of its command (`Command input: ...`): the answers in order, and
"nobody" only when both agree, are enough for a restart that saves first.

## 3. Requirements

As `lmp-cs05` ([`LmpRustRunner/README.md`](../../LmpRustRunner/README.md) sec. 3). On this Mac: Homebrew's `rustup`,
Rust 1.92.0. The Ubuntu image builds the runner with Ubuntu's `cargo` (1.93.1). The crate still says
`rust-version = "1.74"`; nothing newer is used as far as read, but no 1.74 build was made.

## 4. Tested (2026-12-04, macOS 26.6 on Apple Silicon)

| # | Test | Result |
| --- | --- | --- |
| U | `cargo test`: part names; the edit (added after the tag, listed already, exact match, byte-order mark and CRLF, an empty list, every refusal); the file copied, replaced with its permissions, nothing written twice; the copy's name and that pruning keeps it; requests and command lines; the output marks, and chat lines that hold their words; who is online from the answers. `cargo clippy --all-targets -- -D warnings`; `cargo fmt --check` | 24 passed (12 new); no warnings; formatted |
| R1 | **The real server** (LMP 0.30.0, `build.sh`'s build), a new scratch data folder on `127.0.0.1:8803`, the master server, UPnP and the website off before its first start; `allow-part aiBridgeComputer` | Reply in 0.5 s: added, copy made. The copy is the file as it was; the only difference is the one new line after `<AllowedParts>`. The server answered `Online Players: 0` and `No Clients connected`; then Ctrl+C, its save ("Backups done"), the universe copied, start 2, up in 1 s; it read the file without an error |
| R2 | The same again | `ok nothing to change: already allowed: aiBridgeComputer; not restarted`; no copy, still start 2 |
| R3 | `--no-restart` with two new names, one listed and one twice | The two new added in their order, the listed one reported, no restart |
| R4 | The file turned into a byte-order mark and CRLF, then `allow-part partD` | Both kept (573 CR for 573 lines); restarted; the server read the file without an error |
| R5 | Names refused: by the command (`"bad name"`, none, `-x`) and on the socket itself (`a</string><string>b`, none) | Exit status 2 and `error:` replies; the file unchanged |
| R6 | `lmp-runner stop` | The server saved; the runner's exit status 0; no process or port left |
| S1 | A stand-in server (a script with the server's line format and answers) saying two players are online | `not restarted: online now: PlayerA, PlayerB (2); the parts are allowed from the next restart ...`; the file changed, no restart |
| S2 | A stand-in that does not answer | After 6.2 s: `not restarted: the server did not say who is online within 6 s ...` |
| S3 | A second `allow-part` during S2 | Refused; its part not added |
| S4 | A stand-in that ends at once (the runner between tries) | `the server is not running: it reads the file when it starts` |
| S5 | The file moved away | `error: Config/LMPModControl.xml is not in the data folder ...; nothing changed`; no copy made |
| S6 | A stand-in: chat lines holding the words of the server's failure lines | lmp-runner 0.1.0: killed the server (SIGKILL, no save) and stopped with exit status 1. 0.2.0: not acted on; the server kept running, its console open |
| S7 | A stand-in printing the server's failure lines after "up and running" | Logged as a warning, not acted on; the server kept running; then `stop`, saved |
| S8 | A stand-in that cannot read a settings file at its start | Killed at once and the runner stopped (exit status 1), as before |
| D1 | `docker build -f LmpRustRunner/docker/Dockerfile.ubuntu` under a test tag; a scratch container (not compose), `127.0.0.1:8804`, the server on port 8804, scratch folders | lmp-runner 0.2.0 inside; `docker exec ... lmp-runner allow-part aiBridgeComputer`: added, the copy in the mounted `backups/`, the file in the mounted `Config/` still owned by uid 1000, restarted through the save; again: nothing to change; `docker stop`: the save, exit status 0. The container and the test image removed |

R1, R2, R6 and D1 were run again with the final build (after point 2 of sec. 2.2): the same results. The scratch
folders were deleted after the tests. Nothing ran on port 8800, and the server in use was not touched.

**Still to test:** the "online now" reply and no restart with real games joined (only a stand-in said players were
online; README backlog B8); Linux natively (`lmp-cs05` backlog B1); a build with Rust 1.74.

## 5. Upstream and merges

No upstream file is changed. The runner now relies on: the server's line format `[HH:mm:ss][Level]: ` with the levels
`LMP` and `Fatal` (`LmpCommon/BaseLogger.cs`); the answers `Online Players: ...` and `No Clients connected`
(`Server/Command/Command/CountClientsCommand.cs`, `ListClientsCommand.cs`); `Config/LMPModControl.xml` with
`<AllowedParts>` of `<string>` lines (`ModControlStructure`, written by `LunaXmlSerializer`); the settings read only at
the start (`MainServer.LoadSettingsAndGroups`). If upstream changes one of these, `supervisor.rs` and `modcontrol.rs`
follow; their headers list it.

## 6. Deployment

Not deployed: the live server still runs lmp-cs07's image; deploying needs a rebuild of its image and a restart, on
Chris's word. Until then `allow-part` is not in that image, and its runner is 0.1.0, without sec. 2.2. The restart
for the new image is best made when nobody is playing, as any restart.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written with lmp-runner 0.2.0, built and tested on macOS natively and in Docker (sec. 4), in its own worktree on branch `lmp-cs08-allow-part` (Chris: "Runner: allow-part command -- Yes - now would be nice"). Left uncommitted for review; not pushed, not deployed. |
| 2026-12-04 | Committed on its branch, not pushed (Chris: "Please check everything in and we will test"). |
