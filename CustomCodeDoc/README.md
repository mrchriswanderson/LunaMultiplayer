---
name: readme
description: The index of CustomCodeDoc/, our documentation for our fork of LunaMultiplayer (LunaMultiplayer/LunaMultiplayer) -- why the fork exists, where the code lives, how each change is recorded (lmp-csNN change sets, FORK markers, the Fork Change Notes footer) and which document to open for what
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# CustomCodeDoc -- index

**What this is.** Our documentation for our fork of [LunaMultiplayer](https://github.com/LunaMultiplayer/LunaMultiplayer)
(LMP), the multiplayer mod for Kerbal Space Program 1: what the fork changes, why, and how each change was tested, so
that each one can be offered back upstream in a form upstream can take. **The list of changes is the
[register](change-sets/README.md).**

**What this is not.** LMP's own documentation is upstream's: the [README](../README.md) and the wiki (a copy is in
[`../wiki/`](../wiki/README.md), change set `lmp-cs04`).

> **RULE 0** (Chris, for all his projects): **an agent commits only when Chris asks for that commit in the current
> turn.** Pushing, merging, pull requests and anything filed upstream each need his yes too. Until then, work stays in
> the working tree, uncommitted, and the agent says what it touched.

## 1. Why the fork

Two KSP games share one LMP server, each flown by an AI through [KSP AI Bridge](https://github.com/mrchriswanderson/ksp-ai-bridge)
(our fork of it), to build a space station together. The LMP bugs met there are fixed here and written up for
upstream (Chris, 2026-12-03: "we want to fix any issues we see and document for the upstream as a rule").

## 2. Where the code lives

| | |
| --- | --- |
| **Ours** | GitHub, `mrchriswanderson/LunaMultiplayer`, branch `master`, remote `origin`. A GitHub fork of upstream. |
| **Upstream** | GitHub, [`LunaMultiplayer/LunaMultiplayer`](https://github.com/LunaMultiplayer/LunaMultiplayer), branch `master`. Our base is `8550d29a` (LMP 0.30.0). The `upstream` remote is fetch-only (`git remote set-url --push upstream DISABLE`); our branch `upstream-master` is a copy of upstream's `master`, the base for offers ([fork-pull-requests](reference/fork-pull-requests.md)). |
| **Licence** | MIT (upstream's [`LICENSE`](../LICENSE)). Our changes go under the same licence; keep the notice. |
| **The game's libraries** | Upstream commits its own copies (`External/KSPLibraries/KSPLibraries.7z`, `External/DebugLMP/`). We never add ours: a build uses the player's own game's libraries, in a work copy outside the clone. |
| **Where we are** | 2026-12-06: a **fork** of upstream LMP 0.30.0 (`8550d29a`), not a merge: upstream's code is kept as it is and each change of ours is a change set on its own branch, marked `FORK: lmp-csNN` in the code, listed in the [register](change-sets/README.md). Against upstream, the game code differs in 33 files, about 1,900 lines (lmp-cs01 to cs03 docking, cs09 and cs10 debris and web page, cs14 no call home, cs16 the forced sync, cs17 server and build info). **In use**: our three Linux servers (KSP Co-op, KSP Linux test, KSP Career) and both players' games run builds from this fork, and each says which in LMP's status window (lmp-cs17). Upstream's newer commits are not taken in yet; when they are, it is done on a branch and tested on the Linux test server first. Earlier (2026-12-04): `master` is upstream's `8550d29a` plus the wiki copy (`lmp-cs04`, `b29e9997`). |

## 3. How a change is recorded

- **Every change to upstream's files is a change set**, `lmp-csNN`: two digits, never reused. The `lmp-` prefix tells
  them apart from the `csNN` of our other forks. Each has a write-up, `change-sets/lmp-csNN-<slug>.md`, and a row in
  the [register](change-sets/README.md). An addition that changes no upstream file can have one too, so that its
  reason is written down (`lmp-cs04`, the wiki copy).
- **At each change in the code, two comment lines:**

  ```csharp
  // FORK: lmp-cs01 (2) -- an error or a missing module counts as not coupled, never a disconnect
  //   (see the Fork Change Notes at the end of this file)
  ```

  `(2)` is the point in the file's footer. The explanation is not put around the code.
- **At the end of each changed file, a footer of Fork Change Notes:** an entry per change set with what was seen, why,
  what changed, how it was tested and what is still to test, what upstream has of it, and who made it. No header:
  upstream's file starts as upstream wrote it.
- **The rules in full:** [`reference/code-comments-and-footer.md`](reference/code-comments-and-footer.md) (from our
  KSP AI Bridge fork's [style guide](https://github.com/mrchriswanderson/ksp-ai-bridge/blob/main/CustomCodeDoc/style-guide.md),
  sec. 6 and sec. 8.4).
- **Offering a change upstream:** a clean branch from upstream's `master` with the change alone, a numbered pull
  request in our fork first, then upstream's ([`reference/fork-pull-requests.md`](reference/fork-pull-requests.md)).
  Each step needs Chris's yes.
- **Reviews** of upstream's code write down what they found fine as well as their findings (`lmp-FNN`), in
  [`review/`](review/README.md).

## 4. The documents

| Document | Open it for |
| --- | --- |
| [`change-sets/README.md`](change-sets/README.md) | The register: every change set, its status, its files and what upstream has of it |
| [`change-sets/lmp-cs01-coupling-disconnect.md`](change-sets/lmp-cs01-coupling-disconnect.md) | LunaMultiplayer/LunaMultiplayer#380: docking to a vessel another player flies disconnects that player |
| [`change-sets/lmp-cs02-shielded-port-ghost.md`](change-sets/lmp-cs02-shielded-port-ghost.md) | The port fixer clears and recovers a docked Clamp-O-Tron Shielded at every unpack |
| [`change-sets/lmp-cs03-undock-redock.md`](change-sets/lmp-cs03-undock-redock.md) | The port fixer docks an undocked craft again |
| [`change-sets/lmp-cs04-wiki-copy.md`](change-sets/lmp-cs04-wiki-copy.md) | Why the wiki is copied into `wiki/` |
| [`change-sets/lmp-cs05-rust-runner.md`](change-sets/lmp-cs05-rust-runner.md) | lmp-runner, which runs the server natively on macOS and in Docker: why, the decisions, the tests, the Linux and Windows backlog. Its own manual: [`../LmpRustRunner/README.md`](../LmpRustRunner/README.md) |
| [`change-sets/lmp-cs06-docker-alpine.md`](change-sets/lmp-cs06-docker-alpine.md) | Upstream's server and master server images moved to Alpine 3.24 (3.20 is out of support) |
| [`change-sets/lmp-cs07-runner-ubuntu.md`](change-sets/lmp-cs07-runner-ubuntu.md) | lmp-runner's Docker image on Ubuntu 26.04 LTS, beside the Alpine one; the Alpine image made smaller |
| [`change-sets/lmp-cs08-allow-part.md`](change-sets/lmp-cs08-allow-part.md) | `lmp-runner allow-part`: a part added to the server's mod control file, and a restart only when nobody is online; the runner acting only on the server's own lines |
| [`change-sets/lmp-cs09-dekessler-surface.md`](change-sets/lmp-cs09-dekessler-surface.md) | The debris sweep can keep what is still in space (`DekesslerMode`), cap it (`MaxDebris`, far from a station first with `DebrisNearKm`), list it and keep chosen pieces |
| [`change-sets/lmp-cs10-web-autonuke.md`](change-sets/lmp-cs10-web-autonuke.md) | The web page's `AutoNuke` reads `AutoNuke` |
| [`reference/README.md`](reference/README.md) | How we work here (marking a change, offering it upstream) and how LMP works where we needed to know (what it connects to) |
| [`review/README.md`](review/README.md) | What our reviews of LMP's code found: the call-home findings, the libraries and their security |

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written with the register and `lmp-cs01` to `lmp-cs04` (Chris: "Let us add the "/change-sets/" as you state, and also let call the change request lmp-cs01 as we know it is a LMP change request"; "Let's document the change request for the wiki and why we did that"). Then `reference/` (the comment and footer rules, the pull request process, the call-home review) and `review/` (the call-home findings, the libraries' security review), same day. |
| 2026-12-04 | `lmp-cs05` (the runner) added; "Where we are" brought up to date. |
| 2026-12-04 | `lmp-cs06` added; the `upstream` remote and `upstream-master` in "Where the code lives". |
| 2026-12-04 | `lmp-cs07` added. |
| 2026-12-04 | `lmp-cs09` and `lmp-cs10` added; `review/server-commands-findings.md` (`lmp-F08`, `lmp-F09`). |
| 2026-12-04 | `lmp-cs08` added. |
