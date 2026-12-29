# Verification and evidence

## Capture and reporting

- Verification & logs: run required checks in full, capture stdout/stderr under ignored
  `.artifacts/`, and save each runner's exit code before summarizing. Never pipe a live run to
  `Select-Object -First`. For each expected child run separately, require exit 0 and current TRX or
  verified counters with `executed > 0` and no failures (wrapper success or totals including skips
  are insufficient).
- Report **one line per test batch**: scope, status, passed/failed/skipped, elapsed, exit code. On
  failure add only the first failing test/setup error and log path (<=3 lines, 500 chars total).
  Same limits for report extracts. Use `?` for unknowns. Diagnose further failures by name without
  dumping logs/TRX.

## Gemini final test handoff

Gemini reports `tests_final=true` only when the assigned final tests ran successfully
after the last relevant edit, with no subsequent change to code, tests, build inputs,
configuration or fixtures. Writing the report or mailbox does not invalidate a run.
Use false for untested, incomplete or uncertain results. Reassess on each correction;
never carry the flag over from another result.

After confirmed stop, Codex reviews the actual diff, tests and retained evidence for the
current task and round. For a completed Gemini handoff with Boolean true, **do not rebuild
or rerun passing batches by default**. Match the selected projects, filters, configuration
and final build to the assignment and changed files; check each runner against
[capture and reporting](#capture-and-reporting). Record which results Gemini ran and Codex
reviewed separately from any Codex runs. Independent acceptance is still required.

For a specific concern, missing or stale evidence, or later edits, run only the affected
tests (rebuild if needed), fix minor test issues after taking review ownership, or request
a bounded correction from Gemini. Recheck changed tests and affected behavior before
acceptance. Without a valid flag use normal verification; never infer it from a green
summary or `commands_stopped`. Integration selection and authorizations are unchanged.

## Integration selection and persistent GET database

- Targeted integration policy (`docs/decisions/2026-10-11-targeted-integration-tests.md`): during
  implementation run only affected GET scenarios on the persistent read-only DB (none if no DB read
  path changed). Mutating/round-trip suites run only on explicit user request or schema change, at
  step end. Task completion/commit/CI alone never authorizes them. Record selection/deferred
  checks.
- Provision or refresh the persistent GET DB separately (see the
  [provisioning guide](../../artifacts/reusable/README.md)). GET verification is `SELECT`-only (check
  identity, schema, fixture version); never migrate, seed, reset, create/drop, use admin creds, or
  fall back to disposable fixtures. Exclude it from cleanup. Fail missing/stale config; disclose
  pending checks. Targeted policy overrides older gates.

## Build and test execution

- Use test runtime for [read-only code review](review-and-cleanup.md#diff-review).
  Finish reviewing the change and checking each batch's results before acceptance.
- Check legacy fixture semantics first. Record logical CPU count, concurrency settings, and elapsed
  time. After final source edit, build the solution once with bare `-m`; run independent test
  projects concurrently with matching config/framework, `--no-build` and
  `-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0` (preserve collection locks; a
  smaller limit needs a diagnosed conflict). Do not inherit the legacy serial API exception.
- **Standard offline step gate runner (`scripts/run-task-gates.ps1`):** use this shared script to
  verify task phases (baseline/RED/focused and final build + focused + concurrent
  `Application.Tests` / `Infrastructure.Tests`) instead of generating ad-hoc inline PowerShell
  wrappers. Run from the repo root with a **new** directory for every attempt, e.g.:
  - Baseline/RED/focused: `./scripts/run-task-gates.ps1 -OutDir .artifacts/my-task/baseline -Phase baseline -SkipFull -FocusedFilter 'FullyQualifiedName~BrewSessionUsage'`.
    `-SkipFull` requires a filter. Choose `-FocusedProject infra` (default), `app` or `both`;
    both projects must independently match tests. A RED run must fail for the intended reason.
  - Final: `./scripts/run-task-gates.ps1 -OutDir .artifacts/my-task/final -Phase final`.
    Add the assigned focus filter/project if needed. Style runs in pre-commit;
    the runner never formats files. Default configuration is Release.
    Use `-SkipBuild` only for diagnostics with matching binaries, never for final evidence.
    The runner checks both unstaged (`diff-check`) and staged (`diff-check-staged`) whitespace,
    polls `.agent-exchange/STOP` before and during steps (including before the second concurrent
    project), enforces a finite `-StepTimeoutSeconds` (default `900`, configurable with
    `-PollIntervalMs`) with bounded owned-process-tree teardown, and records `stopped`, `timed_out`,
    and `interruption_reason` in `summary.json`.
  - **Test-only changes:** when a task modifies **only** test files (no production `src/` code,
    shared `TestSupport`/harness/fixture infrastructure, build config, or package changes), run
    a single full solution build (`-m`), and only the focused tests covering the
    changed test files (`-Phase final -SkipFull -FocusedFilter ... -FocusedProject ...`)
    instead of running the full `Application.Tests` and `Infrastructure.Tests` suites. If shared
    test helpers, fixtures, or harness files used by other tests change, widen the filter to all
    affected tests or run the full affected test project.
  - Inspect the process exit code, `summary.json`, `env.txt`, `git-status.txt`, per-step
    `.log`, `.exit`, `.elapsed` and named TRX under `-OutDir`. The runner validates test runs
    via `scripts/TestRunEvidence.ps1`. A missing result or failed step is not a pass;
    `tests_final_candidate` does not replace the handoff checks above.
- Integration gates require real Npgsql/PostgreSQL (fail missing/invalid config; no in-memory
  fallback). Test-created DBs require exact ownership identity and a measured name <=63 bytes.
  Clean up each owned resource independently on success or failure, including runner cleanup
  of verified remnants after interruption. Clear only owned pools (no global pool clearing);
  never drop application, system or other runs' databases. Preserve evidence and report cleanup failures.
