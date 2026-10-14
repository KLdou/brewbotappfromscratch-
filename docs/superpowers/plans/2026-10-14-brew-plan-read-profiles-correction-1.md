# PREP-PLAN-GET-01C correction 1

Original objective and scope remain [read profiles](2026-10-14-brew-plan-read-profiles.md).
Luna/native, `gpt-6-luna`, reasoning `high`; no commits. All reviewers and implementer stopped.

Two independent GPT-6.1 Sol reviewers identified current-source and exact-profile defects:
[security](../reports/2026-10-14-two-day-code-review-gpt61-security.md) and
[performance/use cases](../reports/2026-10-14-two-day-code-review-gpt61-performance.md).
Codex also reproduced an unintended restriction of the legacy baseline generator output path.

## Required correction

1. Candidate current manifests obtain CURRENT baseline seven-file and migration-source hashes
   through the existing `ReadDatabaseManifest.CreateCurrent` computation. Compose the candidate
   eight-file fingerprint from that current baseline source hash. Preserve supplied live migration
   IDs and independent fixed expected snapshots; source drift must not be silently accepted.
2. Profile environment precedence is by null/presence, not whitespace/trim. Pass the exact selected
   process/user profile value to the closed selector. Preserve quoted file profile content when
   validating exact IDs, including validation of malformed file values despite valid overrides.
   Preserve existing normalization of other connection/identity settings.
3. Baseline `generate-manifest [explicit-path]` retains its accepted arbitrary output basename.
   The exact candidate basename/protected baseline and predecessor restrictions remain. Do not
   expand schema, configuration, database provisioning or application behavior.
4. Regenerate ONLY candidate manifest after final source formatting and an intermediate build;
   run final style pipeline and final bare-`-m` solution build after the last source/asset edit.

Only implementation edits: `BrewPlanReadFixtureProfile.cs`, `ReadTestDatabaseSettings.cs` under
TestSupport/Postgres/Reads, TestSupport `Program.cs` generator branch, and candidate snapshot
`Fixtures/Reads/brew-plan-fixtures.manifest.json`. The profile documentation may clarify these
already accepted guarantees. All baseline/protected files remain unchanged. Do not fix the
separate equipment junction/log-redaction findings in this correction; those have distinct source
ownership and will receive one bounded follow-up after acceptance/commit of C.

Codex owns and freezes new Infrastructure/Postgres `ReadFixtureSourceDriftTests.cs` and
`ReadFixtureProfileEnvironmentTests.cs`, plus all original C tests. Source tests run the real pure
generator in unique artifact mirrors and change ONLY copied source bytes. Environment tests use
a nonparallel collection, synthetic identity file and finally-restored process settings. No actual
database, credentials, migrations or shared source mutations occur in these tests.

RED: Release build 0 warnings/errors; 14 new tests discovered, 11 expected behavioral failures,
3 successful controls, 0 skipped. See [evidence](../reports/2026-10-14-brew-plan-read-profiles-c1-red-codex.md).

Run original C Infrastructure selection PLUS both regression classes. Run the same nine baseline
GET readers and `fixture.profile` negative guard because common loading/preflight changed. Separate
projects run concurrently Release/net10.0 `--no-build --no-restore` with
`-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Expected selected totals now
365 Infrastructure / 65 GET; counts are not acceptance substitutes. Preserve all collection locks.
No maintenance/admin/provision/seed/refresh/grants/create/drop, mutating or round-trip tests.

Report `docs/superpowers/reports/2026-10-14-brew-plan-read-profiles-c1-luna.md` with exact commands,
counts/exits/CPU/elapsed time, changed files, cleanup/retained evidence and stopped commands/writes.
Codex independently reviews source and gates, obtains focused reviewer rechecks, cleans verified
step-owned resources and commits C before any new executor assignment. Main/push remain prohibited.
