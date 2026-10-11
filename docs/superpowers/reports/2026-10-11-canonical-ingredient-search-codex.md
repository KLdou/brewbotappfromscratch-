# Codex acceptance — APP-CAN-01, 2026-10-11

## Assignment and ownership

Baseline `f265492e2d3cde212004df9c2bc92bf1eae7f1a8`, branch `feat/application`.
Gemini published RESULT sequence 28 with commands_stopped=true at 14:32:46 UTC.
Codex atomically claimed REVIEWING sequence 29 before reading task source/report.
No parallel source review or build was performed while the implementer owned RUNNING.

## Review outcome

Accepted implementation of shared Common IngredientIdentity and input selection validation,
plus authenticated exact canonical name/alias search. Inventory behavior/wire field names
remain unchanged. Reviewed the mechanical promotion consumers, actor/validation/cancellation
handler, repository projection/predicate, scoped registration, unit/registration tests,
PostgreSQL fixture/assertions and affected future tool cards.

Repository uses scoped IUnitOfWork, literal-escaped parameterized ILIKE on name/alias array,
active/text AND selection filtering, ordered projected paging and separate count/list.
No arbitrary SQL tool, actor assignment, schema changes or client filtering were added.
Candidate/parent references use the shared identity. Global lookup is authenticated and
CanonicalRead-gated; stock follow-up remains independently scoped to the trusted actor.
Ambiguity uses TotalRows, including a one-row page; ID-only stock selection preserves
stored/canonical kind distinctions.

Codex corrected documentation only: premature verification wording, omitted query errors/
selection rules/live count-page caveat, and the legacy runner's status under the new policy.
No production or test source changes were necessary during acceptance.

## Evidence inspected and checks actually performed

Inspected real TRX files, executable test source and cleanup JSON under
`.artifacts/application-inventory/bd4fd9ec4a794121a996febea60c9d54/`:

- Application: 134 total/passed, 0 failed/not executed.
- Infrastructure: 164 total/passed, 0 failed/not executed.
- PostgreSQL: 7 total/passed, 0 failed/not executed, including
  Canonical_ingredient_search_executes_on_real_postgresql.
- Cleanup: Findings=[], HasFailures=false.

The implementer ran the previously assigned legacy runner. Its report records Release
bare `-m` build 2.85 s, 16 logical processors, independent projects in parallel with
net10.0 --no-build --no-restore and VSTest/xUnit limits 0, total 86.289 s. These are
implementer execution results independently inspected by Codex, not a new Codex test run.
The old runner creates/seeds disposable fixtures even though its measured scenarios read.

The user adopted targeted integration selection during this implementation. Codex did not
repeat that mutating fixture runner or execute unrelated write/round-trip integration tests.
Existing passing evidence and stopped unchanged source were reviewed rather than rerun.
The forthcoming persistent GET task will exercise these reads through the new reader fixture.

Codex checks after documentation edits:

- `dotnet csharpier check .`: exit 0, 299 files, 1294 ms.
- `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/check-code-style.ps1`:
  exit 0, 299 files, 1183 ms (also restored pinned tools).
- `git diff --check`: exit 0.
- Local documentation target check: 9 documents, 74 local links, 0 missing paths.

No extra build/test run was selected: no source changed after the implementer's final
successful build/tests, and the user's policy calls for minimizing repeated integration runs.

## Limitations and cleanup/retention

- Claimed historical red log `.artifacts/canonical-ingredient-search/red/red-application-tests.log`
  does not exist. The implementer report's red-proof claim is unverified; the corresponding
  plan checkbox is not accepted as demonstrated. No historical red evidence was fabricated.
- Runtime agent adapter remains deferred; tool cards describe future tools only.
- No permanent read store exists yet. TEST-GET-01 is the authorized follow-up, with explicit
  preparation and SELECT-only normal execution. The new policy is already documented.
- Preserve raw acceptance TRX/logs and this task's mailbox recovery backup until the
  already-requested independent Application reviews and read-fixture migration have been
  reconciled. They remain ignored and are not committed. Ready reusable read-store resources
  will have separate retention/ownership; none were created during this acceptance.
- Existing user AGENTS deletions and unrelated infrastructure review remain outside this
  feature commit. Unified exact exports remain retained for the authorized transfer task.
- No main merge or remote publication. The feature commit hash is recorded in the ignored
  acceptance ledger/mailbox before the next handoff; final user feature acceptance is pending.
