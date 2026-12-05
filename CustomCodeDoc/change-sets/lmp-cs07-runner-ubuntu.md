---
name: lmp-cs07-runner-ubuntu
description: "Change set lmp-cs07 -- lmp-runner's Docker image on Ubuntu 26.04 LTS too, beside the Alpine one: Dockerfile.ubuntu, its ignore file and compose.ubuntu.yaml, which switches compose to it; the server published for glibc, the runner built with Ubuntu's Rust. With it, the Alpine image no longer stores the server twice (292 MB to 161 MB). Built and run in Docker on macOS. It changes no upstream file"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# lmp-cs07 -- lmp-runner's image on Ubuntu 26.04 LTS (and a smaller Alpine image)

| | |
| --- | --- |
| **Change set** | `lmp-cs07` |
| **Status** | `AWAITING REVIEW` (2026-12-04): built and run in Docker on macOS (sec. 4). **In use:** the server our two test games join runs in this image since 2026-12-04 (sec. 6). Committed on branch `lmp-cs07-runner-ubuntu`, which is built on `lmp-cs06-docker-alpine` (our pull request #3); not pushed |
| **Touches** | `LmpRustRunner/docker/`: new `Dockerfile.ubuntu`, `Dockerfile.ubuntu.dockerignore`, `compose.ubuntu.yaml`; `Dockerfile` (0.1.2, the Alpine image); a note in `compose.yaml` (0.1.1); `LmpRustRunner/README.md` sec. 8 and 13. **No upstream file is changed** |
| **Upstream** | Not offered: our own tool |
| **By** | Claude Opus 5.5 (AI agent), on Chris's request |

## 1. Why (Chris, 2026-12-04)

"For the Rust runner can you ALSO create a docker container also with Ubuntu 26.04 LTS". The Alpine image
(`lmp-cs05`, on Alpine 3.24 since `lmp-cs06`) stays the default; this one sits beside it, for a computer whose other
containers are Ubuntu, or where glibc is wanted rather than musl.

Making it showed that the Alpine image stores the server twice (sec. 2). Chris: "Commit and make the change for
Alpine image to save space."

## 2. The change

| File | What |
| --- | --- |
| `docker/Dockerfile.ubuntu` | The same three stages as `docker/Dockerfile`, on Ubuntu 26.04 LTS: the server published self-contained for glibc (`linux-x64`, `linux-arm64`) from Microsoft's `mcr.microsoft.com/dotnet/sdk:10.0-resolute`; `lmp-runner` built with Ubuntu's own `cargo` (1.93.1); the image from `ubuntu:26.04` with what .NET needs from apt (`ca-certificates`, `libicu78`, `libssl3t64`, `libstdc++6`, `libgcc-s1`, `tzdata`), run as `lmp` with a home folder |
| `docker/Dockerfile.ubuntu.dockerignore` | The same list as `Dockerfile.dockerignore`: BuildKit reads the ignore file named after the Dockerfile |
| `docker/compose.ubuntu.yaml` | An override for `compose.yaml`: only the Dockerfile and the image's name (`lmp-runner:ubuntu`) change. `docker compose -f compose.yaml -f compose.ubuntu.yaml up -d`, or `COMPOSE_FILE=compose.yaml:compose.ubuntu.yaml` in `docker/.env` |
| `docker/Dockerfile` | 0.1.2, the Alpine image: the server copied in owned by `lmp` (`COPY --chown`), and only the folders changed afterwards, in place of `chown -R`. 292 MB becomes 161 MB |
| `docker/compose.yaml` | 0.1.1: a note pointing to the override |
| `README.md` | Sec. 8 "On Ubuntu 26.04 LTS"; sec. 13 the files; the status table |

**Decisions:**

- **Ubuntu's image has a user `ubuntu` on uid 1000**, the uid `lmp` takes by default (and the usual owner of the data
  folder on a Linux host). It is removed and `lmp` made in its place, with a home folder: without one the server
  stops at its start (`lmp-F07`).
- **The server's files are copied in owned by `lmp`** (`COPY --chown`) and only the folders are changed afterwards,
  in both images. A `chown -R` after the copy writes every file again into a new layer, so the image holds the server
  twice (about 95 MB more): the Ubuntu image was 517 MB that way and is 385 MB; the Alpine image was 292 MB and is
  161 MB (sizes as `docker image ls` gives them).
- **The runner is built with Ubuntu's Rust**, not the `rust` image (Debian): it is linked against the glibc it runs
  with, and the build needs nothing outside Ubuntu.
- **An override file, not a second service:** both images are the same server on the same data folder and port, so
  they must not run together; one service with one container name makes that hold.
- **`libicu78` is named in full:** apt has no name that follows the newest ICU. At the next Ubuntu release,
  `UBUNTU_VERSION`, the SDK image's tag and this number change together (the Dockerfile's header says so).

**Not taken:** Microsoft's `runtime-deps:10.0-resolute` image as the base (it is Ubuntu 26.04 with the same packages
and a user of its own; plain `ubuntu:26.04` keeps the list of packages in our file, as upstream does for Alpine);
reusing the Alpine image's static musl runner (this image would then not be all Ubuntu-built); `linux/arm/v7` (the
runner's images are amd64 and arm64, backlog B6 of `lmp-cs05`).

## 3. Requirements

Docker with Compose v2 and BuildKit, as for the Alpine image (`LmpRustRunner/README.md` sec. 3). Images pulled:
`ubuntu:26.04` (26.04.1 LTS on 2026-12-04) and `mcr.microsoft.com/dotnet/sdk:10.0-resolute`.

## 4. Tested (2026-12-04, Docker Desktop on macOS, Apple Silicon)

| # | Test | Result |
| --- | --- | --- |
| 1 | `docker build -f LmpRustRunner/docker/Dockerfile.ubuntu` (arm64) | Built in 35 s; 3 MB sent to Docker (the ignore file works). First 517 MB, then 385 MB with `COPY --chown` |
| 2 | The image's insides | Ubuntu 26.04.1 LTS; runs as `lmp` (uid 1000) with `/home/lmp`; the server's files owned by `lmp`; `lmp-runner` linked to Ubuntu's glibc |
| 3 | The image on a scratch copy of our universe and settings (no password file), its port on `127.0.0.1` only | Universe copied, up in 2 s; `docker exec ... lmp-runner status`, `send /countclients` and `restart` answered (the server saved, the universe was copied again, it started again); `docker stop` gave the server's save; the runner's exit status 0 |
| 4 | `docker buildx build --platform linux/amd64 ... --load`, then run under emulation, as test 3 | Built in 55 s (363 MB); `x86_64`; up in 2 s, `status` answered, `docker stop` gave the save, exit 0 |
| 5 | `--build-arg LMP_UID=1234` | Built; `lmp` is uid and gid 1234 |
| 6 | `docker compose -f compose.yaml -f compose.ubuntu.yaml config` | Dockerfile `LmpRustRunner/docker/Dockerfile.ubuntu`, image `lmp-runner:ubuntu`; the rest as `compose.yaml` |
| 7 | The Alpine image (`docker/Dockerfile` 0.1.2) rebuilt, then run as test 3 | 161 MB (was 292 MB); Alpine 3.24.4, `lmp` uid 1000 with its home folder, the server's files owned by `lmp`; universe copied, up in 2 s, `status` and `send` answered, `docker stop` gave the save, exit 0 |

The scratch folders were deleted after the tests. Nothing ran on port 8800, and the server in use was not touched.
No game joined a server in this image.

## 5. Upstream and merges

No upstream file is changed. If upstream's server comes to need another native library, or moves off .NET 10, the
apt list and the SDK image's tag follow, in both runner images.

## 6. In use (2026-12-04)

Chris: "can we bring up the rust runner version in ubuntu as the server we use for the testing. Can you turn off the
other docker container with backup and deploy the files on the new rust runner in the ubuntu docker container, then
we will do the testing of the KSP clients."

| Step | What was done | Seen |
| --- | --- | --- |
| 1 | Checked that neither game was running, and that no player had joined since the old server's last start | No game process; the old server's universe on disk was its last save |
| 2 | The universe and the settings copied into `backups/` (`universe-<time>-before-runner-switch`, `config-<time>-before-runner-switch`), as the earlier hand-made copies there are named | 440 KB; 13 settings files |
| 3 | The old server (upstream's image, run by hand) stopped with `docker stop`; the container kept, not removed, so it can be started again | Its closing save ("Performing backups... Backups done"); the universe unchanged from the copy |
| 4 | `docker/.env` (not committed) set to the same data folder, `LMP_BIND=127.0.0.1`, `LMP_PORT=8800` and `COMPOSE_FILE=compose.yaml:compose.ubuntu.yaml`; then `docker compose up -d --build` | Container `lmp-server`, image `lmp-runner:ubuntu`; the universe copied to `backups/runner-<time>`; "All systems up and running" in 1 s; `lmp-runner status` ready |

**Same as before:** the data folder, its settings (password included) and universe, UDP port 8800. Both games are
set to `127.0.0.1:8800`, so the port is published on this computer only; the old container published it on every
network. **Different:** the container's name (`lmp-server`); `docker stop` (or `docker compose stop`) now always lets
the server save; the console is `docker exec lmp-server lmp-runner send <command>`; a copy of the universe is made
at each start; the container starts again with Docker (`restart: unless-stopped`).

**Going back:** `docker compose stop` in `LmpRustRunner/docker/`, then `docker start` on the old container.

**Still to test:** both games joining it (Chris: "then we will do the testing of the KSP clients").

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written with the Ubuntu 26.04 LTS image, built and run in Docker (sec. 4) (Chris: "For the Rust runner can you ALSO create a docker container also with Ubuntu 26.04 LTS"). Left uncommitted for review. |
| 2026-12-04 | The Alpine image without its second copy of the server (test 7); committed on the branch (Chris: "Commit and make the change for Alpine image to save space"). |
| 2026-12-04 | Sec. 6: in use, the server for our test games (Chris: "can we bring up the rust runner version in ubuntu as the server we use for the testing"). |
