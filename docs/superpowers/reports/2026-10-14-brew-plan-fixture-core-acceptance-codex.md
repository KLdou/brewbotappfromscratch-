# PREP-PLAN-GET-01A — independent acceptance

2026-10-14; primary `feat/application`, baseline `f968747ac1ec2dda1125755518999b7b08cef483`.
Session `31577e17-e018-4467-8223-3612192a31a8`. Stopped Gemini RESULT112 claimed REVIEWING113.

Accepted only the isolated additional fixture core: 8 plans, 10 revisions, 10 ingredients,
10 steps, 5 sessions, fresh row instances and all106 persisted scalar fields encoded in physical
migration order. Explicit nulls, historical source facts, DateOnly/UTC/zone, owner/context references,
current/frozen pointers and valid parent/ingredient links are preserved. Table hashes derive from
ordinally sorted UTF8 newline-separated row encodings; no constant hash answers or reflection.
Source, exact plan, tests and migration constraints were independently compared by Codex and the
read-only `review_brew_plan_fixture_core` reviewer. No remaining findings after the amendment below.

## Requirement correction owned by Codex

The original frozen plan/tests required I10 Amount0. Gemini complied, and initial independent gates
passed271 tests; that did not prove the fixture could be stored. Review found the additional
`ck_brew_plan_ingredient_positive_quantity` CHECK (`amount > 0`) in the accepted configuration and
initial migration line811. The generic amount>=0 constraint was insufficient.

Codex corrected the requirement to explicit0.125g, amended two exact-value assertions and added a
positive-quantity invariant. With the source still0, a successful Release build followed by the
three selected test methods discovered12 cases:3 expected behavioral failures,9pass,0skip,exit1
(host build+test9.126s). Only then Codex made the trivial one-scalar implementation fix. This is a
requirement correction against the existing schema, not a weakened assertion or schema expansion.
Legal zero revision targets, alpha-acid, temperature and duration cases remain; unknown properties
and canonical identity remain null. Companion usage documentation explains combined-profile hashing.

The original frozen test hash `260671554650538cca03da542366ee564d36f6972069bee8c73aa45e33a45272`
and original lock survive in ignored exchange; the amended lock records reason, hash and RED proof.
Gemini's report describes its original handoff; this acceptance report records Codex's later correction.

## Fresh final gates

After the last source edit, in order, all exit0:

| Command | Host seconds | Result |
| --- | ---: | --- |
| `dotnet tool restore` | 0.475 | Pinned tools restored |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | 16.632 | Clean |
| `dotnet csharpier format .` | 1.271 | Clean |
| `powershell -NoProfile -NonInteractive -File scripts/check-code-style.ps1` | 19.918 | Clean |
| `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m` | 4.758 | 0warnings/0errors |
| Selected Infrastructure pure tests below | 7.922 | 272pass/0fail/0skip |

Test command: `dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj
-c Release -f net10.0 --no-build --no-restore --filter
'FullyQualifiedName~BrewPlanFixtureCoreTests|FullyQualifiedName~ReadDatabaseManifestTests|FullyQualifiedName~RecipeReadFixtureTests|FullyQualifiedName~EquipmentReadFixtureTests|FullyQualifiedName~UnifiedReadFixtureTests'
--logger 'trx;LogFileName=fixture-core-final.trx' --results-directory <owned-final-proof>
-- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`.

Actual logical processors16; build uses bare-m, runner concurrency0/all; existing collection locks
preserved. Other Application/DI/GET/mutating/round-trip suites were not selected: no active persistence
read path, schema or application contract changed. No Context7 question/lookup was needed or claimed.

All protected user/source/manifest/env hashes matched, with only the explicitly recorded Codex test
amendment. `git diff --check` passes. Stage only reviewed task deliverables and reports; exclude
user AGENTS.md deletions and untracked infrastructure review. Commit hash is recorded in exchange.

## Limits and cleanup

This is an unwired candidate fixture utility. It does not implement BrewPlan queries, provision/refresh
the database, grant SELECT, or prove actual PostgreSQL constraints through insertion. Existing active
16-table profile, source fingerprint, raw manifest and settings remain unchanged. All databases survive.
No runtime adapter or client Application contract changed; no artificial tool card was added.

Removed redundant `.log` files only from five verified task-owned proof directories. No recursive
resource deletion, shared bin/obj cleanup, database/role/pool operations or other-task cleanup.
Retained structured TRX/gate records for original RED, the schema-driven correction and final
acceptance audit until feature final acceptance; retained exchange/lock history and next-step drafts.
Cleanup succeeded without failures; exact removed paths are in ignored exchange cleanup record.

All implementer/reviewer/gate commands and source writes stopped. User chose one Gemini task then
Luna; the next handoff is native Luna only after this accepted focused commit. The later user choice
sets Luna reasoning high persistently; it does not widen fixture/database or query scope.
