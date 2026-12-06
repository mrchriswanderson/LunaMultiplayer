---
name: review
description: The index of CustomCodeDoc/review/ -- what our reviews of LunaMultiplayer's code found, finding by finding (lmp-FNN), with evidence, what to do and where each stands with upstream
metadata:
  status: current
  owner: Chris
  written: 2026-12-04
---

# Reviews: findings

**What this is.** What our reviews of LunaMultiplayer's code found: one page per review, one section per finding,
numbered `lmp-FNN` across all pages and never reused. A finding that is fixed becomes a change set
([register](../change-sets/README.md)); one offered upstream says where.

**What this is not.** How LMP works (the reviews themselves) is in [`../reference/`](../reference/README.md). A
weakness in upstream's code is not written here until upstream has been told: it is kept in our private notes, and
the page says only that it exists.

| Page | Review | Findings |
| --- | --- | --- |
| [`call-home-findings.md`](call-home-findings.md) | [Call-home review](../reference/call-home-review.md), 2026-12-04, upstream `8550d29a` | `lmp-F01` to `lmp-F03`; what was found fine; one reviewed and kept privately |
| [`libraries-review.md`](libraries-review.md) | The libraries, and a quick security review of them, 2026-12-04, upstream `8550d29a` | `lmp-F04`, `lmp-F05`; what was found fine; `lmp-F06`, `lmp-F07`, found while making `lmp-cs05` (`lmp-F06` fixed by `lmp-cs06`) |
| [`server-commands-findings.md`](server-commands-findings.md) | The server's vessel-clearing commands, read while making `lmp-cs09`, 2026-12-04, upstream `8550d29a` | `lmp-F08` (fixed by `lmp-cs10`), `lmp-F09` (proposed); what was found fine |

Every review writes down what it found fine as well as its findings, so that "reviewed, nothing wrong" is on record
too (Chris, 2026-12-04: "Even if the finding is a good finding, just that we reviewed and documented").

## History

| Date | Change |
| --- | --- |
| 2026-12-04 | Written with the call-home findings (Chris: "Can you put any of your findings for the call home in the CustomCodeDoc/review folder?"). |
| 2026-12-04 | `server-commands-findings.md` (`lmp-F08`, `lmp-F09`). |
