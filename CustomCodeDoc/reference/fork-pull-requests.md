---
name: fork-pull-requests
description: How a change set goes from this fork to LunaMultiplayer upstream -- a mirror branch of upstream, one clean branch per change, a numbered pull request inside our fork first (reviewed there, its diff exactly what upstream will see), then the same branch offered upstream -- with the commands, the pull request text, what makes upstream more likely to take it, and what needs Chris's yes
metadata:
  status: current -- in use since 2026-12-04 (lmp-cs05, lmp-cs06)
  owner: Chris
  written: 2026-12-04
---

# Pull requests: from our fork to upstream

**What this is.** How a change set ([register](../change-sets/README.md)) is offered to LunaMultiplayer, so that each
offer has a number and a review in our fork first, and reaches upstream in a form it can take. Chris, 2026-12-04:
"let's talk about how we create the PR numbers inside of our forked branch to make it easier for the upstream to
accept them in their upstream code"; then "Can we write this up and store in the CustomCodeDoc/reference/ for us to
keep track".

**What this is not.** How a change is marked in our code is in [code-comments-and-footer](code-comments-and-footer.md).

> **Nothing here is done without Chris's yes for that step:** a commit, a new branch on GitHub, a push, a pull
> request, a comment on upstream's tracker (RULE 0, [README](../README.md)). Before any push, check that no other
> session is about to push to the same repository.

## 1. The branches

| Branch | What it holds | Who writes it |
| --- | --- | --- |
| `master` | Upstream's `master`, plus our change sets as we run them (with `FORK:` markers and footers), plus `CustomCodeDoc/` and `wiki/` | Us |
| `upstream-master` | **Exactly upstream's `master`**, never a commit of ours. The base every offer is made against | A copy of upstream, brought up to date before each offer |
| `upstream-pr/lmp-csNN-<slug>` | One change set's change alone, in upstream's style: no `FORK:` lines, no footer, nothing from `CustomCodeDoc/`, the files' byte-order marks kept | Us, from `upstream-master` |

`master` and an `upstream-pr/` branch carry the same change in two forms: ours with its markers and notes, upstream's
without. When upstream takes the change, the next upstream merge brings upstream's form into `master`, and our
markers and footer entry come out (sec. 5).

## 2. Once: the upstream remote and the mirror branch

```sh
git remote add upstream https://github.com/LunaMultiplayer/LunaMultiplayer.git
git remote set-url --push upstream DISABLE          # fetch only: nothing can be pushed to upstream by mistake
git fetch upstream
git push origin upstream/master:refs/heads/upstream-master
```

Before each offer: `git fetch upstream`, then the same `git push` to bring `upstream-master` up to date (it only ever
moves forward with upstream). **Never use GitHub's "Sync fork" button on `master`:** it merges upstream into our
`master` without a review.

## 3. For each change set

1. **The clean branch.** From `upstream-master`, make `upstream-pr/lmp-csNN-<slug>` and apply the change without our
   markers or footer. When `master` and `upstream-master` are close, the simplest way is to copy the changed files
   from `master` and delete the `// FORK:` pairs and the footer by hand. Then check:
   - `git diff upstream-master --stat` lists only the change set's files;
   - `git diff upstream-master | grep -E "FORK:|Fork Change Notes|CustomCodeDoc"` finds nothing;
   - the first three bytes and the line ends of each file are as on `upstream-master` (`head -c3`, `grep -c $'\r'`);
   - the client builds (`dotnet build LmpClient/LmpClient.csproj -c Release`, against the player's game's libraries).
2. **Push the branch** to our fork (`origin`).
3. **The pull request inside our fork:** base `upstream-master`, head `upstream-pr/lmp-csNN-<slug>`, both in
   `mrchriswanderson/LunaMultiplayer`. GitHub's page offers upstream as the base by default: choose our own repository
   as the base. With the GitHub CLI:

   ```sh
   gh pr create --repo mrchriswanderson/LunaMultiplayer --base upstream-master \
     --head upstream-pr/lmp-cs01-coupling-disconnect --title "..." --body-file <text>
   ```

   Its number (`mrchriswanderson/LunaMultiplayer#1`) goes into the change set's footer entry (`Upstream:`), its
   write-up and the register. Its diff is exactly what upstream will see. Review it there: line comments, a second
   reviewer, changes pushed to the same branch.
4. **The tests the write-up asks for**, with their results added to the pull request text.
5. **The upstream pull request**, on Chris's word: the same branch, base `LunaMultiplayer/LunaMultiplayer` `master`.
   Its text links the issue (`Fixes #380`) and nothing of ours that upstream does not need. Then close our pull
   request with a link to upstream's, and put upstream's number in the footer, the write-up and the register.
6. **Follow it:** answer upstream's review on the same branch (pushes update upstream's pull request too); copy each
   change back into `master`, with its marker and a footer line.

## 4. The pull request text

LMP's template (`.github/PULL_REQUEST_TEMPLATE.md`) asks for two headings; we add how it was tested:

```markdown
### Fixes included in this PR:
- Fixes #380: <the issue's title>

### Changes proposed in this PR:
- <one line per change, in upstream's words: what and why>

### How it was tested:
- Built the client (`dotnet build LmpClient/LmpClient.csproj -c Release`): 0 errors.
- <each game test: what was done, what was seen>
```

Written from the change set's write-up, in upstream's voice: what was seen, the cause in their code, the change, the
tests. No `lmp-csNN` numbers, no `FORK:`, no links into `CustomCodeDoc/` unless they help upstream.

## 5. After upstream takes it

- The register's row: `IN UPSTREAM` with upstream's commit.
- At the next upstream merge into `master`, take upstream's form of the change; the `FORK:` pairs and the footer entry
  come out. A footer with no entries left is removed. The write-up stays, with a History line.

## 6. What makes upstream more likely to take it

- **Small and single:** one problem per pull request. `lmp-cs01` is one; `lmp-cs02` and `lmp-cs03` together are
  another (the same method and the same cause).
- **Their style:** `//Comment` and `/// <summary>` as they write them; no reformatting, no unrelated changes; the
  files' byte-order marks kept (a pull request that dropped them could not be taken as it was).
- **Built and tested, and said so.** LMP's own check (`.github/workflows/build.yml`, on every pull request) builds and
  tests the server, the master server and the shared code, not the client, so a client change must say how it was
  built and tried. In our fork the check runs only if GitHub Actions is switched on for the fork.
- **Their rules:** CONTRIBUTING.md asks for code "clean and documented so in case someone leaves, another programmer
  could take and maintain it".
- **Against their latest `master`**, brought up to date before the offer and again if they ask.
- **Patience:** an open pull request may be taken by hand rather than merged. Answer questions on the pull request
  itself.

## 7. Our own additions: a pull request into our `master`

A change set that is ours alone (a tool, a document; not for upstream) is reviewed the same way, inside our fork:

1. A branch from `master`, named after the change set: `lmp-csNN-<slug>` (the first: `lmp-cs05-rust-runner`).
2. The change, its write-up and its register row, committed on that branch (on Chris's word).
3. Push the branch; a pull request in `mrchriswanderson/LunaMultiplayer`, base `master`. Its number goes into the
   write-up and the register.
4. Review on the pull request; changes pushed to the same branch; Chris merges it (or says to).

`master` must already hold everything the branch is built on, or the pull request shows those commits too: push
`master` first (with its own yes).

**A change set offered upstream has two pull requests in our fork:** the clean branch against `upstream-master`
(sec. 3), and our form, with its markers, footer and write-up, as `lmp-csNN-<slug>` into `master` (this section).
One that needs another still open is built on that one's branch, and its pull request takes that branch as its
base: `lmp-cs06` on `lmp-cs05-rust-runner`. When the first is merged with a merge commit and its branch deleted,
GitHub moves the second's base to `master`. A squash or rebase merge of the first would put its commits into the
second's diff again.

## 8. The plan

| Change set | Offer | Our pull request | Upstream | Before offering |
| --- | --- | --- | --- | --- |
| `lmp-cs01` | One pull request, plus a comment on #380 | -- | -- | Test T1 |
| `lmp-cs02` and `lmp-cs03` | One pull request | -- | -- | Tests T4 and T5; a review |
| `lmp-cs04` | Nothing: upstream's own wiki | -- | -- | -- |
| `lmp-cs05` | Nothing upstream: our own tool (sec. 7) | mrchriswanderson/LunaMultiplayer#1 (2026-12-04) | -- | Chris's review |
| `lmp-cs06` | One pull request | Clean branch mrchriswanderson/LunaMultiplayer#2; our form #3 (on `lmp-cs05`), 2026-12-04 | -- | Chris's review and yes |
| `lmp-cs07` | Nothing upstream: our own tool (sec. 7) | -- (branch `lmp-cs07-runner-ubuntu`, on `lmp-cs06`; on Chris's word) | -- | Chris's review |
| `lmp-cs08` | Nothing upstream: our own tool (sec. 7) | -- (branch `lmp-cs08-allow-part`, on `lmp-cs07`, committed, not pushed; on Chris's word) | -- | Chris's review |
| `lmp-cs09` and `lmp-cs10` | Offered separately (server only) | -- | -- | Chris's review |
| `lmp-cs14` | One pull request: the NAT check and the version check only when the settings ask | -- | -- | Chris's review |
| `lmp-cs17` | One pull request: the server's name in the handshake reply (without the fork build line) | -- | -- | Chris's review |
| `lmp-cs18` change 6 | **One pull request: the Mac (Apple silicon) start crash** (lmp-F14). Ready: branch `upstream-pr/lmp-cs18-mac-start-crash` (`f3765ddb`), on `upstream-master`, one file; the text in sec. 9 | -- | -- | Chris's yes; better after Player2's Mac starts too, so it can quote two Macs |
| `lmp-cs18` (`AdvertisedAddress`) | Possibly one pull request: a server behind NAT or in Docker can give the address to register | -- | -- | Chris's review |
| `lmp-cs19` | Nothing: fork-specific | -- | -- | -- |

## 9. Ready to open: the Mac start crash (lmp-cs18 change 6)

Branch `upstream-pr/lmp-cs18-mac-start-crash` (`f3765ddb`), from `upstream-master` (`8550d29a`); one file,
`LmpClient/ModuleStore/Patching/PartModuleRunner.cs`. The full account: [lmp-F14](../review/lmp-F14-mac-start-crash.md).
No upstream issue mentions it (searched 2026-12-06: "rosetta", "M1", "PartModuleRunner", "mac crash"). Title and text:

**Fix intermittent startup crash on Apple silicon Macs: patch part modules on the main thread**

```markdown
### Fixes included in this PR:
- No existing issue. On Apple silicon Macs, KSP with LMP crashes 15 to 26 seconds after starting, on the loading
  screen. Mono prints the stack into Player.log: mono_codegen -> _platform_memmove$VARIANT$Rosetta, and another
  thread inside Harmony.Patch -> Memory.DetourMethod, called from PartModuleRunner.Awake's Parallel.ForEach.

### Changes proposed in this PR:
- PartModuleRunner.Awake applied the Harmony patches for every PartModule from thread-pool workers (Task.Run +
  Parallel.ForEach) while Unity's main thread kept loading and JIT-compiling. KSP 1.12.5 for macOS is x86_64, so on
  Apple silicon it runs under Rosetta 2, which must re-translate code that is rewritten; detours written on several
  threads while another thread generates code crash Mono intermittently.
- The modules are now patched on the calling (main) thread, one at a time. PartModuleRunner.Ready is true as soon as
  Awake returns, so the wait in NetworkConnection ends at once. The time taken is logged.
- Cost: about one second of the loading screen for ~150 part modules.

### How it was tested:
- Built the client (dotnet build LmpClient/LmpClient.csproj -c Release): 0 errors.
- One Apple silicon Mac (macOS 26, KSP 1.12.5 under Rosetta 2): without this change 4 crashes in 4 starts; the same
  build process with this change 3 clean starts in 3 (patching took 958 to 1179 ms), then joined a server and played.
- Linux (native): unaffected; patching took 926 ms.
```

Before opening: Chris's yes; then a pull request inside our fork first (sec. 7) if he wants it reviewed there.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written (Chris: "Can we write this up and store in the CustomCodeDoc/reference/ for us to keep track"), from the plan put to him that day. Nothing done yet. |
| 2026-12-04 | Sec. 7: our own additions reviewed by a pull request into our `master` (the first, `lmp-cs05`; Chris: "Let us create a PR in our repo for this request"). |
| 2026-12-04 | The `upstream` remote added (fetch-only) and `upstream-master` pushed for `lmp-cs06`, the first offer made ready; sec. 7: two pull requests for a change set offered upstream, and one built on another. |
| 2026-12-04 | Sec. 8: `lmp-cs08`. |
