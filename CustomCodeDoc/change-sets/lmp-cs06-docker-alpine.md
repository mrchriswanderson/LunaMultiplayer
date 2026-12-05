---
name: lmp-cs06-docker-alpine
description: "Change set lmp-cs06 -- upstream's server and master server images move from Alpine 3.20, whose support ended on 2026-04-01, to Alpine 3.24, the release the .NET 10 SDK image they are built with already uses (finding lmp-F06); lmp-runner's image follows. Offered first as a clean branch and a pull request in our fork"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# lmp-cs06 -- The server's image on a supported Alpine (3.24)

| | |
| --- | --- |
| **Change set** | `lmp-cs06` |
| **Status** | `AWAITING REVIEW` (2026-12-04): built and run in Docker on macOS (sec. 4). Our form: pull request [mrchriswanderson/LunaMultiplayer#3](https://github.com/mrchriswanderson/LunaMultiplayer/pull/3), branch `lmp-cs06-docker-alpine`, on top of `lmp-cs05` |
| **Touches** | `Dockerfile_Server` (1 marker), `Dockerfile_MasterServer` (1), and `LmpRustRunner/docker/Dockerfile` (ours, `lmp-cs05`) |
| **Upstream** | The clean branch `upstream-pr/lmp-cs06-docker-alpine` is pull request [mrchriswanderson/LunaMultiplayer#2](https://github.com/mrchriswanderson/LunaMultiplayer/pull/2), base `upstream-master`. **Not offered upstream yet**: that needs Chris's yes |
| **By** | Claude Opus 5.5 (AI agent), on Chris's request |

## 1. What was seen

Upstream's `Dockerfile_Server` and `Dockerfile_MasterServer` build the program with Microsoft's
`mcr.microsoft.com/dotnet/sdk:10.0-alpine` image, then copy it into a small image of their own, `alpine:3.20`
(`ARG OS_BASE=alpine`, `ARG OS_VERSION=3.20`). Alpine 3.20's support ended on 2026-04-01: its packages (`icu-libs`,
`libstdc++`, `libgcc` and the base system, which the server needs at run time) get no more security fixes. The SDK
image, which follows Microsoft's choice, was already on Alpine 3.24 (3.24.4 on 2026-12-04). Finding `lmp-F06` in
[review/libraries-review.md](../review/libraries-review.md), found while writing `lmp-cs05`'s Dockerfile.

## 2. Why (Chris, 2026-12-04)

"Can you create a PR for the docker issue/concern and fix it and write it up in our fork and create PR for this and
fix?"

## 3. The change

| File | Change |
| --- | --- |
| `Dockerfile_Server` | `ARG OS_VERSION=3.20` becomes `3.24`, with one comment line in upstream's style saying why. Our marker and a footer entry |
| `Dockerfile_MasterServer` | The same; its footer points to `Dockerfile_Server`'s entry |
| `LmpRustRunner/docker/Dockerfile` | `ALPINE_VERSION` 3.22 becomes 3.24, so that our image and upstream's agree (0.1.1; the README's sec. 8 too) |

**Why 3.24:** it is the release the SDK image is built on, so the program runs on the system it was built and tested
with by Microsoft, and it is supported until 2028.

**Not taken:**

- **3.25**, the newest: newer than the SDK image, so not what .NET 10 is built on here. Next time, move to whatever the
  SDK image uses then.
- **Taking the SDK image's release by itself** (no `OS_VERSION`, or `alpine:latest`): the image would change under
  upstream without a commit, and a build would not be the same twice.
- **Building on Microsoft's `runtime-deps:10.0-alpine` image:** a bigger change to how upstream builds its images,
  for no gain here.

The markers in the Dockerfiles are `#` comments, so the register's `grep ... --include=*.cs` does not list them:
`grep -n "FORK: lmp-cs" Dockerfile_*`.

## 4. Tested (2026-12-04, Docker Desktop on macOS, Apple Silicon)

| # | Test | Result |
| --- | --- | --- |
| 1 | `docker build -f Dockerfile_Server` and `-f Dockerfile_MasterServer` on the clean branch | Both built; `/etc/alpine-release` 3.24.4 in each (166 MB and 207 MB) |
| 2 | The server's image on a scratch copy of our universe and settings (no password file), its port on `127.0.0.1` only | Up in 2 s ("All systems up and running"); `docker stop` gave the closing save ("Performing backups... Backups done"), exit 130 as with 3.20 (the server ends on SIGINT) |
| 3 | The master server's image, with no network | Started; still running after 4 s |
| 4 | `lmp-runner`'s image (`LmpRustRunner/docker/Dockerfile`) on 3.24, as `lmp-cs05`'s test D2 | Built (292 MB); run as `lmp`: the universe copied, up in 2 s, `status` and `send` answered through `docker exec`, `docker stop` gave the save, exit 0 |
| 5 | Both images for `linux/amd64` and `linux/arm/v7` (`docker buildx build --platform ...`), the platforms upstream's check builds besides `linux/arm64` | Both built; the program published for `linux-musl-x64` and `linux-musl-arm`, `apk add` done on Alpine 3.24 for each |

The scratch folders were deleted after the tests. Nothing ran on port 8800, and the server in use was not touched.
No game joined a server in these images.

## 5. Upstream and merges

- The clean branch changes the two lines and nothing else: no `FORK:` lines, no footer, nothing from `CustomCodeDoc/`
  ([fork-pull-requests](../reference/fork-pull-requests.md) sec. 3). Its pull request text uses LMP's template.
- Upstream's own check, `.github/workflows/docker-build.yml`, builds both images for `linux/amd64`, `linux/arm64` and
  `linux/arm/v7` on every pull request; `docker-push.yml` publishes them from `master` and from version tags. Alpine
  3.24 is published for all three (test 5). In our fork no workflow has run: GitHub keeps a fork's workflows off until
  they are switched on in its Actions tab. Switching them on would also publish images from our `master` to GitHub's
  registry (`docker-push.yml`), so switch that one off first.
- An upstream merge that changes `OS_VERSION` collides with our marker: take upstream's line, and drop our marker and
  footer entry if upstream's release is supported.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written with the change, built and run in Docker (sec. 4); the clean branch and our form each in a pull request in our fork (Chris: "Can you create a PR for the docker issue/concern and fix it and write it up in our fork and create PR for this and fix?"). |
