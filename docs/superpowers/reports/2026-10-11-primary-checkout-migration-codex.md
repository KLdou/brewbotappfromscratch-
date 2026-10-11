# Primary-checkout migration — Codex report

Date: 2026-10-11. User explicitly requested ordinary branches in the primary project and
removal of secondary worktrees. No implementer task was running: all three source mailboxes
were DONE, no writer locks/STOP files were present, and the previous Gemini watcher had stopped.

## History and preserved changes

- Primary checkout: `D:/Projects/brewbotappfromscratch`, now on ordinary branch `feat/application`.
- Original main HEAD remains `085b3c725ba38635cde34d70345b277ad6d2fc8a`.
- Created the branch from main and fast-forwarded it to the existing Application HEAD
  `d01f9e9ed75dfbbfac3cfb0ab443a36f53cf1416`. No merge into main, push or remote change occurred.
- Removed registered secondary worktrees application-inventory, full-persistence and repositories.
  Their HEADs were respectively d01f9e9, 209f335 and 8d127d4; each was verified to be an ancestor
  of the new primary branch. Their Git branches remain as recovery references.
- Existing primary AGENTS.md edits and the untracked infrastructure review were preserved in
  stash `3947ed75e5a5a01f9a25fdb889c2591fe07ec826` and reapplied successfully without conflicts.
  The stash remains for recovery. These pre-existing edits are excluded from the focused workflow
  commit; only the new ordinary-branch instruction in AGENTS.md is staged.
- Both pending canonical search documents were copied and hash-verified. Their source drafts
  remain archived; the destination plan now names the primary checkout and feat/application.
  They remain pending work, not an implemented search or a published READY assignment.

## Backup and removal checks

Ignored recovery archive:
`.artifacts/workspace-migration/20261011T103133Z-2fcb8485/`.
The manifest records 5,659 extra files from the three worktrees, their original relative paths,
flattened archive paths, lengths and SHA-256 values. Every final archived copy was compared
against its source hash before removal. Primary local files/session were backed up separately.

The first archive attempt encountered a hidden Visual Studio .suo file; using hidden-aware
file access resolved it. The hierarchical destination then exceeded Windows path limits for a
generated MSBuild file. A flattened archive with a path manifest resolved that failure. The final
archive completed successfully; no source worktree was removed before this completion.
Partial initial archive copies remain in the same ignored recovery directory, alongside the
verified final archive. They are retained with the migration backup rather than deleted blindly.

Before each `git worktree remove --force -- <exact-path>`, verified absolute containment under
the explicitly authorized .worktrees directory, no nested reparse points, no tracked/staged edits,
reachable commits and archived unchanged untracked files. Removed the empty .worktrees parent.
Git now registers only the primary checkout. Application C# source/behavior did not change.

## Coordination and instructions

Migrated stopped Gemini/file session and acceptance ledgers to the primary .agent-exchange.
Published the relocated DONE mailbox atomically under an exclusive owned lock, sequence 9 → 10;
updated current paths and preserved the original assignment path separately as history. Session
ID/executor choice and accepted commit hashes remain intact. Historical watchers remain archived;
no model or CLI/API agent was launched. The prior IDE must be reopened at the primary project
before future implementation; mailbox migration does not wake that IDE.

AGENTS.md, GEMINI.md, collaboration policy and file protocol now reference ordinary branches in
the primary checkout and prohibit new linked worktrees without an explicit user request.
The [workflow decision](../../decisions/2026-10-11-primary-checkout-workflow.md) records the rule.
Existing completed design/report paths remain historical provenance. Class consolidation remains
cancelled; the existing Packages/Reservations Application classes were preserved.

## Verification

Ran from the primary checkout:

`powershell -NoProfile -ExecutionPolicy Bypass -File artifacts/reusable/verify-inventory-queries.ps1 -EnvFile D:/Projects/brewbotappfromscratch/.env`

Exit 0. The runner passed code style, one Release solution build with bare `-m`, then concurrent
net10.0 test projects with `--no-build --no-restore -- RunConfiguration.MaxCpuCount=0
xUnit.MaxParallelThreads=0`. Host and worker logical processor counts: 16. Elapsed: 90.365 s.

Inspected actual TRX counters: Application 116/116, Infrastructure 156/156, real PostgreSQL 6/6;
278 passed, zero failed/skipped. The package/reservation PostgreSQL case actually ran and passed.
Owned database cleanup exit 0; cleanup JSON Findings=[], HasFailures=false.
Evidence run: `.artifacts/application-inventory/807effe2b11c451299655a7cf7834b61/`.

Verified 19 local documentation link targets, git diff --check and staged whitespace checks.
Compared implementation/SDK/tool configuration paths against d01f9e9: unchanged.
The original untracked infrastructure review still has its original backup hash.
Only the primary checkout remains registered; main's original commit remains unchanged.

## Retention

Keep the ignored migration archive/manifest, original stash and old branch references for recovery
after the workspace relocation. Keep the current gate logs/TRX with migration evidence for
review of the relocation; no disposable test databases remain. No credentials were printed or
staged; the primary .env was left in place.
Original user changes, the infrastructure review and pending canonical search drafts remain local
and are not silently committed with the workflow change.
