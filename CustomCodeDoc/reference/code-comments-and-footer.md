---
name: code-comments-and-footer
description: How a change to LunaMultiplayer's files is marked in this fork -- the change set number (lmp-csNN), the two-line FORK comment at each change, the Fork Change Notes footer at the end of the file, the write-up, the file's encoding -- with examples and a checklist. The rules of our KSP AI Bridge fork's style guide (sec. 6 and sec. 8.4), written out here for this fork's developers.
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# Code comments and the Fork Change Notes footer

**What this is.** The rules for marking a change in one of upstream's files, so that anyone can see what the fork
changed, why, and how it was tested, without the code growing. They are our KSP AI Bridge fork's style guide, sec. 6
and sec. 8.4 ([on GitHub](https://github.com/mrchriswanderson/ksp-ai-bridge/blob/main/CustomCodeDoc/style-guide.md)),
written out here so this fork's developers have them at hand. If the two differ, the style guide wins; bring this page
into step.

**Why** (Chris, 2026-12-04): "going forward I think it make sense to add change notes in the foot for forked code
also, just the footer as we do not need to create a header at this time." The aim is to give back to the projects we
fork in a way that helps them, and to keep a full record of each change (an agent made it, for a reason, and tested it
a certain way) where it does not push the code down: "Trying to keep the comments around the code to one or two lines
and then reference the footer". And: "let call the change request lmp-cs01 as we know it is a LMP change request";
"keep the "(see the Fork Change Notes at the end of this file)" as that helps".

## 1. The change set

- Every change to upstream's files belongs to a change set, **`lmp-csNN`**: two digits, the next free number in the
  [register](../change-sets/README.md), never reused. The `lmp-` prefix tells them apart from our other forks' `csNN`.
- Each has a **write-up**, `CustomCodeDoc/change-sets/lmp-csNN-<slug>.md` (front matter, a summary table, what was
  seen, why, the change, the tests, a collision note, History), and a **row in the register**.
- One problem, one change set. Two changes that will be offered upstream separately are two change sets.

## 2. At each change in the code: two lines

```csharp
// FORK: lmp-cs01 (2) -- an error or a missing module counts as not coupled, never a disconnect
//   (see the Fork Change Notes at the end of this file)
var coupled = false;
```

- **Line 1, the marker**, on the line above the changed lines: `// FORK: lmp-csNN (n) -- <what changed, in a few
  words>`. `(n)` is the point in the footer's entry; leave it out when the change set has one point in the file.
- **Line 2, the pointer**: `//   (see the Fork Change Notes at the end of this file)`.
- **Nothing more.** The reason, the evidence and the tests go in the footer and the write-up, not around the code.
- A `using` added for the change gets no marker; the footer names it.
- **Upstream's own comment styles stay as they are:** `//Comment` (no space) for a note in the code, and
  `/// <summary>` for what a class or method does. A `/// <summary>` is a C# documentation comment: editors show it
  when you hover over the name, and documentation tools collect it. A new method of ours gets one, kept to a line or
  two, in upstream's form; it says what the method does, never its history.
- Every marked spot: `grep -rn "FORK: lmp-cs" --include=*.cs .`

## 3. At the end of the file: the Fork Change Notes footer

No header: upstream's file starts as upstream wrote it. After upstream's last line (for C#, the namespace's closing
brace) comes the footer, and nothing ever goes below it.

```csharp
}
//=====================================================================================\
// Fork Change Notes (oldest first; add new entries at the end)
//   Fork: mrchriswanderson/LunaMultiplayer, from LunaMultiplayer/LunaMultiplayer
//   master 8550d29a. Each change is marked in the code with a "FORK: lmp-csNN (n)"
//   comment; what it does, why, and how it was tested are here. Each change set's
//   full write-up is in CustomCodeDoc/change-sets/lmp-csNN-<slug>.md.
//+++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++++|
// 2026-12-04 - lmp-cs01: LunaMultiplayer/LunaMultiplayer#380, "Docking with other
//              player leads to one player getting kicked".
//   Write-up: CustomCodeDoc/change-sets/lmp-cs01-coupling-disconnect.md
//   Seen:    what happened, in the log's words.
//   Why:     the cause, read in the code.
//   Changes: (1) ... (2) ... -- numbered as the markers' (n).
//   Not taken: what was looked at and left out, and why.
//   Tested:  the build, the reviews, the game tests done, and those still to do.
//   Upstream: not offered yet / the issue or pull request, in full.
//   By:      who made the change; an agent names its model.
//-------------------------------------------------------------------------------------/
```

- **The three rule lines** are `//` and 85 characters (`=`, `+` or `-`), then `\`, `|` or `/`: 88 in all. Copy them
  from a file that has them.
- **The top** names the fork, the upstream commit the file was changed from, and where the write-ups are. It is
  written once per file.
- **Entries are oldest first**, appended above the closing line: `YYYY-MM-DD - lmp-csNN:` and a title naming
  upstream's issue in full where there is one. Continuation lines line up under the title. A field that does not apply
  is left out.
- **One change set across several files:** one file holds the full entry; the others give their own points, say where
  the full entry is, and name the write-up.
- **Bring it up to date** when tests are done, a review is made, or a pull request is opened (the `Tested:` and
  `Upstream:` lines), with a new dated entry if the change itself changes.
- **ASCII only, lines up to 88 characters.**
- **The fork is public:** nothing private in a footer or a write-up. No local paths, addresses, or players' or people's
  names beyond what a public issue already says ("player A", "a station's port"). A weakness in upstream's code is
  kept in our private notes until upstream has been told.

## 4. The file itself

- **Keep the encoding as found.** Many of LMP's files start with a UTF-8 byte-order mark and some do not; all use LF
  line ends. An editor or script must not add, drop or change either (an upstream pull request that dropped the marks
  could not be taken as it was). Check with `head -c3 <file> | xxd -p` (`efbbbf` is the mark) and
  `grep -c $'\r' <file>` (0).
- **Change nothing else in the file:** no reformatting, no reordering of `using`s, no whitespace changes outside the
  change.

## 5. Never upstream

A branch offered upstream carries the change alone: no `FORK:` lines, no footer, nothing from `CustomCodeDoc/`
([fork-pull-requests](fork-pull-requests.md)). Upstream's own comment styles (sec. 2) are what stays.

## 6. Checklist for a change

1. Next number from the register; a row in it (`AWAITING REVIEW`).
2. The change, in upstream's style; the encoding kept.
3. The two-line marker at each changed spot.
4. The footer entry (the footer's top too, if the file had none).
5. The write-up in `change-sets/`.
6. Build the client; note the result in the footer and the write-up.
7. Leave it uncommitted for Chris's review.

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written (Chris: "can you add the style guide reference for the 1 and 2 line code comment and the footer to the /reference/"), from our KSP AI Bridge fork's style guide sec. 6 and sec. 8.4 as they stood that day. |
