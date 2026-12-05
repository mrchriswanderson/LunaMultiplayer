#=====================================================================================\
# Project: LunaMultiplayer (fork)
#    Repo: LunaMultiplayer
#    File: LmpRustRunner/docker/Dockerfile
# Version: 0.1.2
# Changed: 2026-12-04 05:54:09 PM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   The LunaMultiplayer server with lmp-runner in front of it, for Docker (Linux,
#   amd64 or arm64). Built from the repository's root (compose.yaml does this):
#     docker build -f LmpRustRunner/docker/Dockerfile -t lmp-runner:local .
#   Next to upstream's Dockerfile_Server, which stays as it is, it differs in:
#   - lmp-runner is the main process: docker stop (SIGTERM) reaches the server as
#     Ctrl+C, so it saves; its console is `docker exec <name> lmp-runner send ...`;
#     a failed server is started again inside the container;
#   - it runs as a user that is not root (lmp, uid LMP_UID, 1000 by default), with
#     a home folder: .NET 10 keeps the server's named lock (LunaTimeMutex) under
#     $HOME/.dotnet, and without one the server stops at its start;
#   - a sixth volume, backups/, for the copy of Universe made before each start;
#   - the server is copied in owned by lmp (COPY --chown) rather than changed
#     afterwards with chown -R, which would store it a second time (about 95 MB);
#   - Alpine 3.24, the release the 10.0-alpine SDK image is built on (upstream's
#     3.20 lost its support on 2026-04-01; lmp-cs06 moves upstream's files too).
#   The data folder is /LMPServer, as in upstream's image, so the same host folders
#   can be mounted. Only the folders the server is built from are sent to Docker
#   (Dockerfile.dockerignore beside this file).
#   FORK: lmp-cs05 -- CustomCodeDoc/change-sets/lmp-cs05-rust-runner.md
#   FORK: lmp-cs06 -- CustomCodeDoc/change-sets/lmp-cs06-docker-alpine.md
#   FORK: lmp-cs07 -- CustomCodeDoc/change-sets/lmp-cs07-runner-ubuntu.md
#-------------------------------------------------------------------------------------/
ARG ALPINE_VERSION=3.24

# 1. The server, self-contained, as upstream's Dockerfile_Server builds it.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0-alpine AS server
ARG TARGETARCH
WORKDIR /src
COPY .nuget ./.nuget
COPY global.json ./
COPY LmpCommon ./LmpCommon
COPY LmpGlobal ./LmpGlobal
COPY Lidgren ./Lidgren
COPY Lidgren.Core ./Lidgren.Core
COPY Lidgren.Net ./Lidgren.Net
COPY uhttpsharp ./uhttpsharp
COPY LmpUpdater ./LmpUpdater
COPY Server ./Server
COPY External/Dependencies ./External/Dependencies
RUN case "$TARGETARCH" in \
      amd64) RID=linux-musl-x64 ;; \
      arm64) RID=linux-musl-arm64 ;; \
      *) echo "unsupported TARGETARCH=$TARGETARCH" >&2; exit 1 ;; \
    esac && \
    DOTNET_CLI_TELEMETRY_OPTOUT=1 dotnet publish Server/Server.csproj -c Release -r "$RID" \
      --self-contained true -o /out/server

# 2. lmp-runner, a static musl program, built for the target platform.
FROM rust:1-alpine AS runner
RUN apk add --no-cache musl-dev
WORKDIR /src
COPY LmpRustRunner/Cargo.toml LmpRustRunner/Cargo.lock ./
COPY LmpRustRunner/src ./src
RUN cargo build --release --locked

# 3. The image.
FROM alpine:${ALPINE_VERSION}
ARG LMP_UID=1000
RUN apk add --no-cache icu-libs libstdc++ libgcc && \
    adduser -D -u "$LMP_UID" lmp
COPY --from=server --chown=lmp:lmp /out/server /LMPServer
COPY --from=runner /src/target/release/lmp-runner /usr/local/bin/lmp-runner
RUN cd /LMPServer && mkdir -p Config Plugins Universe logs backups && \
    chown lmp:lmp . Config Plugins Universe logs backups
USER lmp
ENV LMP_DATA_DIR=/LMPServer
EXPOSE 8800/udp 8900/tcp
VOLUME ["/LMPServer/Config", "/LMPServer/Plugins", "/LMPServer/Universe", "/LMPServer/logs", "/LMPServer/backups"]
STOPSIGNAL SIGTERM
WORKDIR /LMPServer
ENTRYPOINT ["/usr/local/bin/lmp-runner", "run", "--server", "/LMPServer/Server"]
#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-04 - 0.1.0: First version (Chris: "The Rust can also be deployed for Docker
#              container and we can also put in the LmpRustRunner the docker files and
#              compose file").
# 2026-12-04 - 0.1.1: lmp-cs06: Alpine 3.22 -> 3.24, the SDK image's release, as in
#              upstream's Dockerfile_Server under lmp-cs06 (Chris: "Can you create a
#              PR for the docker issue/concern and fix it").
# 2026-12-04 - 0.1.2: lmp-cs07: the server copied in owned by lmp (COPY --chown), not
#              chown -R afterwards, which kept a second copy of it in the image (Chris:
#              "make the change for Alpine image to save space").
#-------------------------------------------------------------------------------------/
