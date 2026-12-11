# About this fork

This wiki belongs to a fork of [LunaMultiplayer](https://github.com/LunaMultiplayer/LunaMultiplayer) (LMP). This page is for readers who know the original project (upstream): what is different here, how to install it, the server settings it adds, and where to find each change in the code. The other pages are upstream's wiki, copied on 2026-12-03; each says at its top whether this fork changed it.

## The base

- **Upstream:** LunaMultiplayer 0.30.0, master commit `8550d29a` (2026-12-02). The fork started from that commit.
- **Versions:** upstream's version followed by the fork's release, for example `0.30.0r4-pre` for a test build of release r4. LMP's main window shows it in its title, and its status line shows the build's commit.
- **Branches:** `r3` is the release branch (this wiki is published from it), `r4` the work branch; each release has its own branch.
- **With an AI:** the fork is made to work with the [KSP AI Bridge fork](https://github.com/mrchriswanderson/ksp-ai-bridge), whose releases have the same names (r1, r2 ...), so that AI players can share a server with people.

## Installing the fork's client

1. Download the newest zip from the [Releases](https://github.com/mrchriswanderson/LunaMultiplayer/releases) page (test builds are marked pre-release).
2. Quit KSP. Delete `GameData/LunaMultiplayer`, but keep `GameData/LunaMultiplayer/Data/settings.xml` if you want to keep your player name and saved servers (copy it aside, put it back after step 3).
3. Unzip into `GameData/`, so that you get `GameData/LunaMultiplayer/Plugins/LmpClient.dll`.
4. Start KSP: LMP's window title reads "Luna Multiplayer 0.30.0r4-pre" (or the release you installed).

The fork's client joins any server that speaks LMP 0.30. A server of this fork checks the game's release when it joins (`MinimumGameRelease` below).

## Running a server

The server is upstream's, with the fork's changes; [Create a server](./Create-a-server) applies. The fork adds `lmp-runner`, a small program that runs the server and looks after it (a stop that lets the server save, its console), with Docker files for Alpine and Ubuntu: see `LmpRustRunner/README.md` in the repository.

## Server settings the fork adds

| Setting | File | Default | What it does |
| --- | --- | --- | --- |
| `MasterPlayerName` | WarpSettings | empty | The player name of a game that keeps the server's time (a master game). Set, every game that is behind is told to move forward to the master's time, and does at its next safe moment; every game must then run this fork's client. Empty: upstream's behaviour, each player syncs when they choose. |
| `ForceSyncRepeatSeconds` | WarpSettings | 60 | With a master: seconds between two reminders to a game that is still behind. |
| `RefuseJoinWithoutMaster` | WarpSettings | true | With a master: a join is refused while the master is not connected ("try again shortly"); false lets players join without it, for repairs. |
| `AllowSpectators` | GeneralSettings | true | Lets players join as spectators ("Join as spectator" in the connect window): a spectator watches any craft and changes nothing. |
| `MinimumGameRelease` | GeneralSettings | empty | The oldest fork release a game may join with, such as `r4` (`r4-pre` comes before `r4`). Empty: any. A game that does not say its release (upstream LMP, or a fork client older than r4) counts as older than `r4-pre`. |
| `CrewRespawnSeconds` | GameplaySettings | empty | Crew respawn in seconds of game time, in any difficulty: -1 never (a lost kerbal is dead), 0 at once, N after N seconds. Empty: the difficulty's own rule. Set, the server decides when a lost kerbal comes back. |
| `DekesslerMode` | GeneralSettings | All | Which debris `/dekessler` and AutoDekessler remove: All, or SurfaceOnly (only landed or splashed debris; debris in orbit is kept). |
| `MaxDebris` | GeneralSettings | 0 | With SurfaceOnly: the most debris kept in orbit (0: no limit). |
| `DebrisNearKm` | GeneralSettings | 0 | With MaxDebris: debris near a station goes last; the farthest goes first. |
| `CheckForUpdates` | MasterServerSettings | true | False: the server never asks GitHub for the latest LMP release. |
| `AdvertisedAddress` | MasterServerSettings | empty | host:port that players reach this server at, given to the master server in place of the machine's own address (a server in a container or behind a published port). |
| `CustomMasterServer` | DebugSettings | empty | A master server of your own to register with (the client's settings have the same name, for the server list). |

The client's settings add `PhysicsTraceEnabled` (default true): a physics trace in the game's log around EVA, boarding, craft switches and sudden jumps.

## What is different, by area

| Area | What the fork adds or changes |
| --- | --- |
| Co-op career | Contracts, science, funds and reputation shared by every game on the server, with a master game that holds the career's locks; a contract goal met in one game counts in every game and on the server; a contract change received from another game no longer pays out again in the receiving game. |
| Time and warp | A master game keeps the time (forced sync, see the settings), the time keeper's warp request and the warp gate (no-warp windows, one warp at a time); a forced catch-up never lands while a craft is changing sphere of influence. |
| Players | The spectator role; one player id per game, not per machine; the fork's release checked at the join; the fork's version in LMP's window and in the server lists. |
| Kerbals | Kerbal status kept right across joins; crew respawn and each kerbal's lock held by the server; an EVA or a boarding sent once, after the craft. |
| Craft | Docking to a vessel another player flies; manoeuvre nodes sync again; parts lent for a part-test contract no longer break joins. |
| Joining | A joining game holds its contract checks until every craft the server sent has loaded; science shared by another game reaches the archive. |
| Server | `lmp-runner`; the debris sweep can keep what is in orbit; no call home unless asked; a master server of your own; the server's universe as a query point; the incident hold. |

The full list, release by release: `FORK-CHANGES.md` in the repository.

## Finding a change in the code

Every place where the fork changed upstream's code carries a comment that starts with `FORK:`, for example:

```
// FORK: lmp-cs16 (5) -- how often the server tells a client that is still behind again
```

- The name after `FORK:` is the change: `lmp-csNN` is a change set (a planned feature; `(n)` numbers its parts), `R4-NN` an issue found in testing and fixed in release r4 (written `FORK: R4-NN (r4)`).
- A file the fork changed ends with its fork change notes: from which upstream commit, and each change set that touched it, dated.

To list them: `git grep -n "FORK:"` in a clone (or your editor's search). To see every change at once: `git diff 8550d29a origin/r3`.

<!-- fork-markers: filled in when the wiki is published -->

## This wiki compared with upstream's

- The pages are upstream's wiki as copied on 2026-12-03; the copy is kept in the repository's `wiki/` folder with the code.
- Each page says at its top whether it is new in this fork or changed from upstream's page. A page without that note is upstream's page as it was: where the fork behaves differently, this page and `FORK-CHANGES.md` say so.
