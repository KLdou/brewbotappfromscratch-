# PREP-PLAN-GET-01C — BrewPlan read fixture profiles

Executor: Luna/native (`gpt-6-luna`, high), session `31577e17-e018-4467-8223-3612192a31a8`.
Checkout: primary `feat/application`, baseline `eb1a1f9c68ffd071a2fdc9b4c47d88c12fe9219d`.
The implementation remained within the assigned fixture profile, settings, verifier, pure manifest
generator and TestSupport documentation/assets scope. Frozen tests and pre-existing user changes
were not edited.

## Implementation

Added closed `baseline-v1` and `brew-plan-v1` profile composition. The baseline remains the default
and uses the existing 16-table expected snapshot and live hasher. The fixed BrewPlan snapshot covers
18 uniquely sorted tables and has its own deterministic fingerprint over the eight assigned source
files plus the current baseline fixture source hash. The candidate loader fails for a missing or
stale asset; live verification cannot rewrite the expected snapshot.

The candidate verifier performs the original 16-table SELECT verification, replacing its three
partial BrewPlan table manifests with complete combined projections, then performs five scalar
projections for plans, revisions, ingredients, steps and sessions. Those queries expose all persisted
19/19/31/20/17 scalar fields, use `AsNoTracking`, and load no navigations. The five extra queries make
21 data SELECTs total during preflight. Its EF context borrows the already-open connection and does
not own it.

Settings now resolve the profile through exact closed IDs, with process/user environment selection,
file validation even when an explicit override is supplied, and baseline defaulting. Publication
keeps the legacy six-key bytes for baseline and adds the recognized seventh key for the candidate.
The database verifier checks profile and expected-manifest pairing before opening a connection and
uses the selected profile for stage 14. The pure `generate-manifest` branch accepts the optional
profile, validates its target before writing, and cannot write candidate output over the baseline or
predecessor snapshots.

## Verification

An initial focused run after implementation discovered 45 cases: 44 passed and one failed because
null source bytes surfaced as `ArgumentNullException` while the frozen contract expects
`ArgumentException`. The fingerprint guard was corrected to report `ArgumentException`; the final
focused cases are included in the passing final Infrastructure selection below.

Final pipeline after source and asset edits, all exit 0:

| Command | Host elapsed | Result |
| --- | ---: | --- |
| `dotnet tool restore` | 1.183 s | Pinned tools restored |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 18.830 s | Clean |
| `dotnet csharpier format .` | 1.697 s | 410 files checked/formatted; no further source changes |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 22.810 s | 410 files checked, clean |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 4.477 s | 0 warnings, 0 errors |

Actual available logical processors: 16. Build used bare `-m`. The independent Release/net10.0
test projects ran concurrently, both with `--no-build --no-restore` and
`-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`:

- Infrastructure selection included the profile/settings/manifest/registry/fingerprint controls,
  all five SQL projection checks, fixture core/composition, recipe/equipment/unified controls:
  351 discovered, 351 passed, 0 failed, 0 skipped; host wall time 10.275 s (reported test duration
  6 s).
- GET selection included all nine existing read scenarios plus `fixture.profile`: 65 discovered,
  65 passed, 0 failed, 0 skipped; host wall time 17.329 s (reported test duration 13 s). The
  negative profile case completed the actual persistent reader preflight and refused the mismatched
  profile. It did not use admin access or a disposable database.

The pure generator was run against the explicit candidate asset path and completed successfully.
The candidate fixed-snapshot, deterministic source fingerprint and complete table expectations were
also exercised by the passing Infrastructure selection. `git diff --check` produced no findings.
All protected source/configuration/manifest hashes and all three frozen test hashes matched the
values in `.agent-exchange/native-task.json`.

## Limits and cleanup

The existing persistent database remains the original 16-table baseline generation. The 18-table
candidate's live materialization and fixed-row hash proof remain deferred until a separately
authorized candidate generation and maintenance step; no candidate-database claim is made here.
No schema, migration, seed, grant, admin connection, database creation/drop, pool cleanup or
mutating/round-trip suite was used. The existing settings, reader role and database were not
modified.

Retained only the two final TRX files in
`.artifacts/read-fixture-profiles/5a0991a7cb35465c8e38834a1ec266e2/` for independent acceptance and
review. They are needed to preserve the selected test evidence. The pure CLI test removed its
owned temporary directory. No other step-owned temporary files were created. Cleanup had no
failures; shared `bin`/`obj`, other-task artifacts, ignored settings and database resources were left
untouched.

All implementation writes and verification commands are stopped. No commit, merge or push was
performed.
