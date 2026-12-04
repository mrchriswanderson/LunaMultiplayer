---
name: lmp-cs04-wiki-copy
description: "Change set lmp-cs04 -- LunaMultiplayer's GitHub wiki copied into wiki/ beside the code (41 pages unchanged, wiki commit 998b663a, and a README naming the source) -- why it was done, what is in it, what does not work in the copy, how to refresh it; it changes no upstream file"
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# lmp-cs04 -- The wiki, copied beside the code

| | |
| --- | --- |
| **Change set** | `lmp-cs04` |
| **Status** | `COMMITTED` (commit `b29e9997`, 2026-12-03, pushed to `origin/master`) |
| **Touches** | `wiki/` only: new, 42 files (41 pages and [`wiki/README.md`](../../wiki/README.md)). **No upstream file is changed**, so nothing can collide in a merge. It is numbered so that its reason is written down |
| **Upstream** | Nothing to offer: these are upstream's own pages, from [LunaMultiplayer.wiki.git](https://github.com/LunaMultiplayer/LunaMultiplayer.wiki.git) |
| **By** | Claude Opus 5.5 (AI agent), on Chris's request |

## 1. Why (Chris, 2026-12-03)

"Can we suck down the wiki and place inside the code in wiki/ the link is here.
https://github.com/LunaMultiplayer/LunaMultiplayer/wiki", and later "Can you check in all the code including the
wiki".

A GitHub wiki is a git repository of its own (`LunaMultiplayer.wiki.git`), so a clone of the code doesn't have it.
With the pages beside the code:

- **They can be read offline and by an AI agent working in the clone,** with the same tools as the code. The KSP AI
  Bridge's multiplayer work needed them first: Limitations, Lock-system, Timewarp, Mod-support and
  Parts-syncronization, read against the code that does what they describe.
- **A change can be checked against what the project says its design is.** For example, the Lock-system page says the
  player holding a vessel's update lock is "in charge of sending it's position and definition (parts and so on) to the
  server": the rule behind [lmp-cs01](lmp-cs01-coupling-disconnect.md)'s second problem, where after a dock nobody
  held that lock in the docking game and the joined vessel was never sent.
- **A page that turns out to be wrong** can be corrected here first and offered upstream, written against the page as
  upstream has it (the copy is upstream's text, unchanged).
- **The copy is dated** (the wiki commit is named), so a later change to the wiki shows up as a diff when it is
  refreshed.

## 2. What is in it

| | |
| --- | --- |
| **Source** | `https://github.com/LunaMultiplayer/LunaMultiplayer.wiki.git`, commit `998b663a6d034425e5f54f5ac13c9c806363892b` (2026-11-19, "Add KSP1 Retooled to the list of broken mods") |
| **Copied** | 2026-12-03 |
| **Pages** | 41 Markdown files, unchanged, four of them in Russian. They include GitHub's two special pages, `_Sidebar.md` (the menu GitHub shows beside every wiki page) and `_Footer.md` (shown under every page: the author's contact badge and the licence badge) |
| **Added** | `wiki/README.md` only: where the pages came from, the commit, and how to refresh them |
| **Not copied** | The pictures. They link to the repository's `Documentation/` folder and to outside sites (Discord's media server, Imgur, shields.io), so they show only online |

## 3. What does not work in the copy

The pages' links are written for GitHub's wiki, not for files in a repository:

- **Page links have no `.md`** (`./Create-a-server`, `./Mod-support`): they open on GitHub's wiki, not in a clone, on
  GitHub's code view or in an editor's preview.
- **Links that climb out of the wiki** (`../releases`, `../blob/master/LICENSE`, `../blob/master/External/...` in
  `_Footer.md` and `_Sidebar.md`) are relative to the wiki's web address and lead nowhere from `wiki/`.

Left as they are on purpose: the copy stays upstream's text, byte for byte, so it can be compared and refreshed. If
links that work in the clone are wanted, a second, generated copy with the links naming their files is the way, as our
KSP AI Bridge fork does with its `wiki-orig/`. Not done; only on Chris's word.

## 4. How to refresh it

Clone the wiki again, copy its `.md` files over these, update the commit in `wiki/README.md` and in sec. 2 here, and
add a History row. `git diff wiki/` then shows what upstream changed.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written up as `lmp-cs04` (Chris: "Let's document the change request for the wiki and why we did that"). The copy itself was made and committed on 2026-12-03 (`b29e9997`). |
