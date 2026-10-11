# APP-INV-SELECT-01: initial Codex review

Date: 2026-10-11. Baseline: `74ea55f11a5ed1f9fe9d90dc3a875717f27c806c`.
Disposition: correction required; not accepted or committed.

Gemini published RESULT sequence 19 with commands_stopped=true. The first claim command was
rejected by automatic execution review (`blocked by policy`), without execution. A safer
claim used a fixed absolute project root, an exclusive CreateNew lock with DeleteOnClose,
full session/task/STOP checks and atomic File.Replace, without path-based deletion commands.
It succeeded: REVIEWING sequence 20. Its unique ignored recovery backup is retained.

Inspected current Application handlers, shared validation, InventoryPredicateBuilder,
InventoryRepository changes, Application/Infrastructure test changes, the PostgreSQL fixture
and changed PostgreSQL assertions, both inventory tool documents and the implementer report.
The source consistently nests the new reference in affected response records, snapshots
Application input lists and encloses selection OR predicates within owner constraints.
These findings are source inspection, not independent runtime acceptance.

Corrections required:

1. Both tool documents link to nonexistent
   `docs/superpowers/specs/2026-10-11-inventory-ingredient-selections-spec.md`.
   They also claim Codex already independently accepted APP-INV-SELECT-01. Point to the actual
   implementation plan and describe the task as awaiting independent acceptance. Check every
   changed local link/anchor. Do not invent a spec to satisfy a stale link.
2. The real PostgreSQL reservation fixture seeds only canonical-linked active reservations.
   The newly introduced fallback branch (plan kind when reservation canonical ID is absent)
   and null plan kind are untested. Add deliberate differing plan/package/canonical kinds,
   canonical-only and unmapped reservations, and assert projected identities and matching.
3. The selected PostgreSQL additions cover balance overlap and two kind-only OR branches,
   but not the approved mixed kind-only plus exact other-kind ID matrix across all three
   list operations. Add discriminating foreign-owner matches for each branch, overlap and
   duplicate selections, mismatched pair plus a valid alternative, exact-ID/no-descendant,
   null/empty lists and filtered pagination/count parity. Preserve explicit command counts,
   zero writes, empty tracker and original amount/unit/expiry assertions.
4. Package/reservation snapshot tests mutate the caller list after a call whose fake returns
   completed tasks. This checks the returned snapshot, but not the requested mutation between
   count and list. Suspend count deterministically, mutate while the handler awaits it, then
   complete count and assert both repository calls and echoed query retain the initial list.
5. All plan checkboxes are marked complete, but the report supplies no meaningful red test
   command, failing assertion or retained evidence path; the red-evidence directory is absent.
   Do not fabricate historical red evidence. Record what actually happened and retain new
   correction evidence. The report also says the catalog changed, although its tracked diff
   is empty. Report actual changed files and distinguish gates from unmet criteria.

The implementer run's cleanup JSON was inspected: Findings=[], HasFailures=false. Reported
281 green tests do not replace the missing behavior checks. Codex has not rerun final gates:
they follow the correction's final source edit. No unrelated AGENTS/infrastructure-review or
next-step design files were edited or staged by this review.
