#!/usr/bin/env bash
#=====================================================================================\
# Project: LunaMultiplayer (fork)
#    Repo: LunaMultiplayer
#    File: LmpRustRunner/build.sh
# Version: 0.1.0
# Changed: 2026-12-04 04:08:25 PM PST
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# Notes:
#   Builds lmp-runner and the LunaMultiplayer server for this computer (macOS or
#   Linux), into LmpRustRunner/dist/<rid>/:
#     lmp-runner      the runner (Rust, from src/)
#     server/Server   the server, self-contained: it carries its own .NET 10, because
#                     the server refuses to run on any other .NET (DotNetRuntimeChecker)
#   The server is built from a copy of its source in target/server-src, so nothing is
#   written into upstream's folders. With a .NET 10 SDK the copy is built as it is;
#   with only a newer SDK the copy's global.json lets that SDK build it (upstream's
#   pins 10.0.x; the repository's file is never changed).
#   What to install first, with Homebrew: README.md, "Requirements" (or --check).
#
#   Usage:
#     LmpRustRunner/build.sh              # the runner and the server
#     LmpRustRunner/build.sh --runner     # the runner only
#     LmpRustRunner/build.sh --server     # the server only
#     LmpRustRunner/build.sh --check      # what is installed and what is missing
#     LmpRustRunner/build.sh --help | --version
#   Variables: CARGO, DOTNET (the programs to use, when not found by themselves);
#     DOTNET_SYSTEM_NET_DISABLEIPV6=1 when NuGet hangs on a network without IPv6.
#   Exit status: 0 built (or --check found nothing missing); 1 a step failed or
#     something is missing; 2 bad option.
#   FORK: lmp-cs05 -- CustomCodeDoc/change-sets/lmp-cs05-rust-runner.md
#-------------------------------------------------------------------------------------/
set -euo pipefail
cd "$(dirname "$0")"
HERE=$(pwd)
REPO=$(cd .. && pwd)

# The folders the server is built from (as in upstream's Dockerfile_Server).
SERVER_SOURCES=(.nuget global.json LmpCommon LmpGlobal Lidgren Lidgren.Core Lidgren.Net
  uhttpsharp LmpUpdater Server External/Dependencies)

# Function usage - Print the header's Notes (the help)
usage() { sed -n '/^# Notes:/,/^#---/p' "$0" | sed -e '1d' -e '$d' -e 's/^#  \{0,1\}//'; }

# Function version - Print the header's Version
version() { sed -n 's/^# Version: //p' "$0" | head -1; }

# Function die - Print an error and stop
die() { echo "error: $*" >&2; exit 1; }

# Function host_rid - Print the .NET runtime identifier of this computer (osx-arm64, ...)
host_rid() {
  local os arch
  case "$(uname -s)" in
    Darwin) os=osx ;;
    Linux) if ldd --version 2>&1 | grep -qi musl; then os=linux-musl; else os=linux; fi ;;
    *) die "this system ($(uname -s)) is not one build.sh knows; Windows is a backlog item (README.md)" ;;
  esac
  case "$(uname -m)" in
    arm64 | aarch64) arch=arm64 ;;
    x86_64 | amd64) arch=x64 ;;
    *) die "this processor ($(uname -m)) is not one build.sh knows" ;;
  esac
  echo "$os-$arch"
}

# Function brew_bin - Print a keg's bin folder if Homebrew has it installed
brew_bin() { command -v brew >/dev/null 2>&1 && brew --prefix "$1" 2>/dev/null | sed 's#$#/bin#'; }

# Function find_cargo - Print a cargo that works (an old rustup link can answer as rustup-init)
find_cargo() {
  local c
  for c in "${CARGO:-}" cargo "$(brew_bin rustup)/cargo" "$(brew_bin rust)/cargo"; do
    [ -n "$c" ] && "$c" --version 2>/dev/null | grep -q '^cargo ' && { echo "$c"; return 0; }
  done
  return 1
}

# Function dotnet_candidates - Print the dotnet programs to try, best first
dotnet_candidates() {
  printf '%s\n' "${DOTNET:-}" "$(brew_bin dotnet@10)/dotnet" "$(brew_bin dotnet)/dotnet" \
    "$(command -v dotnet || true)" | awk 'NF && !seen[$0]++'
}

# Function find_dotnet - Print "<dotnet> <sdk version>": a 10.x SDK if any, else the newest >= 10
find_dotnet() {
  local d sdk best="" best_sdk=""
  while read -r d; do
    [ -x "$d" ] || continue
    while read -r sdk; do
      case "$sdk" in
        10.*) echo "$d $sdk"; return 0 ;;
        [1-9][0-9].*) [ -z "$best" ] && { best=$d; best_sdk=$sdk; } ;;
      esac
    done < <("$d" --list-sdks 2>/dev/null | awk '{print $1}' | sort -t. -k1,1nr -k2,2nr -k3,3nr)
  done < <(dotnet_candidates)
  [ -n "$best" ] && { echo "$best $best_sdk"; return 0; }
  return 1
}

# Function check - Print PASS / WARN / FAIL / INFO for each requirement and a total
check() {
  local fails=0 warns=0 c d
  line() { echo "$1: $2"; case "$1" in FAIL) fails=$((fails + 1)) ;; WARN) warns=$((warns + 1)) ;; esac; }
  line INFO "this computer: $(uname -s) $(uname -m), .NET runtime id $(host_rid)"
  if command -v brew >/dev/null 2>&1; then line PASS "Homebrew: $(brew --version 2>/dev/null | head -1)"
  else line WARN "Homebrew not found (README.md says how to install it; other ways work too)"; fi
  if c=$(find_cargo); then line PASS "Rust: $("$c" --version) ($c)"
  else line FAIL "Rust (cargo) not found: brew install rustup, then rustup default stable"; fi
  if command -v cc >/dev/null 2>&1; then line PASS "C linker (cc), which Rust links with"
  elif [ "$(uname -s)" = Darwin ]; then line FAIL "no C linker: xcode-select --install"
  else line FAIL "no C linker: brew install gcc (or your system's build-essential)"; fi
  if d=$(find_dotnet); then
    case "${d#* }" in
      10.*) line PASS ".NET SDK ${d#* } (${d%% *})" ;;
      *) line PASS ".NET SDK ${d#* } (${d%% *}); no 10.x SDK, so the server's copy is built with this one" ;;
    esac
  else line FAIL ".NET SDK 10 or newer not found: brew install dotnet@10"; fi
  if command -v rsync >/dev/null 2>&1; then line PASS "rsync"; else line FAIL "rsync not found: brew install rsync"; fi
  if [ "$(uname -s)" = Linux ]; then
    if ldconfig -p 2>/dev/null | grep -q libicuuc || ls /usr/lib/libicuuc* /usr/lib/*/libicuuc* >/dev/null 2>&1; then
      line PASS "ICU (libicu), which the server needs on Linux"
    else line FAIL "ICU (libicu) not found: install your system's libicu package"; fi
  fi
  echo "total: $fails FAIL, $warns WARN"
  [ "$fails" -eq 0 ]
}

# Function build_runner - Build lmp-runner into dist/<rid>/
build_runner() {
  local cargo out=$1
  cargo=$(find_cargo) || die "Rust (cargo) not found (brew install rustup, then rustup default stable)"
  echo "== lmp-runner, with $("$cargo" --version)"
  "$cargo" build --release --locked
  mkdir -p "$out"
  cp target/release/lmp-runner "$out/lmp-runner"
  echo "ok: $out/lmp-runner"
}

# Function build_server - Build the server, self-contained, into dist/<rid>/server/
build_server() {
  local found dotnet sdk rid=$1 out=$2 src="$HERE/target/server-src" s
  found=$(find_dotnet) || die ".NET SDK 10 or newer not found (brew install dotnet@10)"
  dotnet=${found%% *}; sdk=${found#* }
  command -v rsync >/dev/null 2>&1 || die "rsync not found (brew install rsync)"
  echo "== the server, with .NET SDK $sdk ($dotnet), for $rid"
  mkdir -p "$src"
  for s in "${SERVER_SOURCES[@]}"; do
    [ -e "$REPO/$s" ] || die "$s is missing from the repository"
    mkdir -p "$src/$(dirname "$s")"
    rsync -a --delete --exclude bin/ --exclude obj/ "$REPO/$s" "$src/$(dirname "$s")/"
  done
  case "$sdk" in
    10.*) ;;
    *) echo "   (no 10.x SDK: the copy's global.json lets SDK $sdk build it)"
       printf '{\n  "sdk": {\n    "version": "10.0.100",\n    "rollForward": "latestMajor"\n  }\n}\n' > "$src/global.json" ;;
  esac
  rm -rf "$out/server"
  (cd "$src" && DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 \
    "$dotnet" publish Server/Server.csproj -c Release -r "$rid" --self-contained true -o "$out/server")
  [ -x "$out/server/Server" ] || die "the build made no $out/server/Server"
  echo "ok: $out/server/Server"
}

want_runner=1; want_server=1
case "${1:-}" in
  "") ;;
  --runner) want_server=0 ;;
  --server) want_runner=0 ;;
  --check) check; exit $? ;;
  -h | --help) usage; exit 0 ;;
  --version) version; exit 0 ;;
  *) echo "error: unknown option '$1' (build.sh --help)" >&2; exit 2 ;;
esac
[ $# -le 1 ] || { echo "error: one option at a time (build.sh --help)" >&2; exit 2; }

RID=$(host_rid)
OUT="$HERE/dist/$RID"
[ "$want_runner" = 1 ] && build_runner "$OUT"
[ "$want_server" = 1 ] && build_server "$RID" "$OUT"
echo "ok: built $OUT"
#=====================================================================================\
# Change Log (oldest first; add new entries at the end)
#+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
# 2026-12-04 - 0.1.0: First version (Chris: "Let us put the code and builder and
#              README.md in .../LunaMultiplayer/LmpRustRunner").
#-------------------------------------------------------------------------------------/
