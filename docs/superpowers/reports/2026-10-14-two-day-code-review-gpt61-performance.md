# Independent two-day review — query performance and behavior

Date: 2026-10-14 (Europe/Minsk). Reviewer: GPT-6.1 Sol, independent isolated review.
Scope: `49a7ca7b0d1588608ed648481447395984b954ea..eb1a1f9c68ffd071a2fdc9b4c47d88c12fe9219d`
and the stopped PREP-PLAN-GET-01C working changes/new files. Primary checkout `feat/application`.
The scope inventory and brief were read. The user's pre-existing AGENTS.md working deletions and
untracked infrastructure review were excluded. No credentials or actual environment-file contents
were read. No other reviewer's findings were consulted before this initial report.

## Findings requiring correction

### R1 — P1: candidate preflight copies saved source hashes instead of measuring current baseline sources

Location: `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanReadFixtureProfile.cs:35`
(particularly lines 39–41), with `ReadDatabaseManifest.CreateCurrent` as the existing comparison.

`CreateCurrentManifest` loads the accepted baseline snapshot and copies its
`MigrationSourceSha256`. It also feeds that snapshot's `FixtureSourceSha256` into the new candidate
fingerprint. Thus neither value reflects the current migration files or current seven-file baseline
fixture closure. The candidate fingerprint independently reads only its eight additional paths.

Concrete trigger: change a baseline file such as `ReadFixtureData.cs` or an existing migration's
source bytes without changing the fixed manifests or persisted data. A comment-only edit is enough
to demonstrate the source-drift violation without changing domain facts. The candidate's generated
and live source hashes remain identical to the saved hashes; `LoadExpectedManifest` and stage 14
can still accept the old candidate snapshot. The baseline profile detects this through
`ReadDatabaseManifest.CreateCurrent`, but the candidate does not call that current-source path.
Likewise, edits to a baseline live hasher are outside the actually measured candidate source closure.

This contradicts PREP-PLAN-GET-01C's explicit requirement to use the **CURRENT** baseline seven-file
fingerprint from CreateCurrent and the existing current migration fingerprint. It weakens the
provenance/drift gate whose successful execution is used as verification evidence.

Fix direction: retain the fixed snapshots as expectations, but obtain current baseline source and
migration hashes from the existing current-source computation before composing the candidate
manifest. Preserve live migration-ID checking and unchanged baseline behavior.

Missing test: existing fingerprint tests exercise changes to a supplied baseline hash and supplied
source bytes, while candidate snapshot tests compare against the unchanged saved baseline. They
do not establish that the profile's actual wiring obtains a current baseline hash. Add independent
tests for baseline-source and migration-source drift through that wiring, with no database mutation
and no concurrent edits to shared source files.

### R2 — P2: environment profile values are normalized or discarded instead of rejected exactly

Location: `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadTestDatabaseSettings.cs:137`
and `:459` (`FirstNonBlank`).

The new Load path passes the process/user profile setting through the same helper used for
connection/generation strings. That helper trims nonblank values and ignores whitespace values.
Consequently an environment value ` brew-plan-v1 ` is accepted as `brew-plan-v1`; a whitespace
process value can silently fall through to a user/file/default profile. Direct Resolve/FromSources
calls reject these values, so behavior differs by configuration entry point.

The C contract says every non-null profile must be one of the two exact ordinal IDs and explicitly
rejects empty/whitespace values. `ReadFixtureProfiles.md` also promises blank values fail closed.
Silently selecting another profile after a malformed explicit override violates that promise.

Fix direction: select process/user profile values by presence with explicit precedence, then pass
the raw selected value to the closed selector; preserve the established normalization of other
settings. Test Load with spaced and whitespace process values, including a valid lower-precedence
profile, restoring the process environment after each test and avoiding parallel environment races.

### R3 — P2: failure-log redaction exposes the suffix of quoted passwords containing spaces or semicolons

Location: `artifacts/reusable/verify-get-queries.ps1:43` (and username handling at line 44).

The newly added regex consumes a password only up to whitespace or a semicolon, without accounting
for quoted connection-string values. For the synthetic log fragment
`Password="alpha beta";Database=synthetic`, it replaces only `"alpha`, leaving
`Password=[REDACTED] beta";Database=synthetic`. A quoted value containing a semicolon has the same
partial-value problem. These are deterministic consequences of `[^;\s]+`, not observations of
actual credentials.

This helper prints build/discovery/test logs on failure. If a diagnostic contains a valid quoted
connection string, part of the credential is emitted to the user-facing log. The repository requires
credentials to be redacted from command evidence/reports. The existing pure helper check covers
only simple single-token passwords, so it cannot detect this failure.

Fix direction: redact complete connection-setting lines when identifiable and handle quoted/escaped
values conservatively for inline diagnostics; when parsing is ambiguous, redact the remainder rather
than expose a credential suffix. Add synthetic cases for spaces, quoted semicolons and quote escapes.
The review did not execute those cases or inspect real failure logs/secrets.

## Performance and behavior assessment

No concrete client-query N+1 or query-budget defect was found in the reviewed implementations.

- Recipe list shares the same owner/Saved/archive/literal-search predicate for count and page,
  orders UpdatedAt descending/ID ascending, projects before materialization and uses overflow-safe
  HasMore. Current-pointer validation returns InvalidData instead of selecting maximum revision.
  Its reference join uses the configured owner/recipe/version composite FK; it is not an arbitrary
  foreign-owner navigation lookup.
- Recipe detail uses up to four explicit untracked SELECTs. It validates the current pointer even
  for an explicitly requested historical version, separately requires an accepted owner/recipe
  version, and reads immutable-version ingredients/steps with actor predicates. Collection separation
  avoids an ingredients-by-steps product. Raw source/operation graph are excluded. Saved nullable
  targets/properties and declared-versus-canonical identities remain distinguishable.
- Equipment list projects only summary fields and uses at most count/page SELECTs. Detail projects
  root, ordered powers and optional measurement device together; owner/archive predicates exist
  for all three levels before materialization. Optional calibration/capacity fields are preserved,
  and no calculation/default values are manufactured. Single-query power fanout is the intended
  bounded detail shape, not a per-power query.
- Shared query access captures trusted UserId once after cancellation and rejects missing identity
  before persistence. The removal of discretionary basic-read grants follows the accepted Oct13
  decision. Ingredient selection snapshots remain detached and bounded. DI remains scoped and
  interface-based; no new Application dependency on a nested service provider was found.
- Candidate five-table projections enumerate all 19/19/31/20/17 scalars without navigation loading.
  The live candidate path performs the documented 16+5 data SELECTs during preflight, outside client
  budgets, and uses `contextOwnsConnection: false` with the caller's already-open connection.
  Factories/encoders preserve null versus zero, revisions, freeze/session/archive facts and ownership.
  Combined manifests preserve unaffected baseline tables and include each new table once.
- Equipment maintenance/recovery was reviewed for data-state and manifest guards, server/database/
  role OID plus nonce identity checks, exact pre/postimages, login-restoration revalidation and
  retained recovery evidence. No destructive database/role cleanup path was added in this scope.

## Coverage, suggestions and limitations

Review covered the changed production query paths/contracts/DI, their callers and relevant EF
relationships, changed shared validation/access paths, fixture factories/encoders/manifests,
maintenance/recovery tooling, candidate profile wiring/settings/publication/generator, reusable GET
selection/logging scripts and associated behavioral/integration-test coverage. Original requirements,
fresh-start/UI/read-model decisions, collaboration instructions, query designs/tool cards, targeted
integration policy and the current C plan informed acceptance. Tests were inspected for meaningful
expected behavior and the new paths' missing cases; this is not a claim that every unchanged assertion
or historical report was revalidated.

Recipe/equipment GET tests meaningfully cover filtering, owners, paging ties, literal escaping,
archive visibility, accepted historical selection, unknown-versus-zero fields, SQL command budgets,
zero writes and empty tracking. The SQL archive-predicate test protects against hiding fetched
measurement data after materialization. Fixture-core scalar mutation tests cover full encoding; profile
projection tests cover provider SQL translation but do not establish database materialization.

Nonblocking follow-up: the new `fixture.profile` negative guard is not in
`artifacts/reusable/get-test-scenarios.json`, so the reusable runner cannot select it by scenario ID.
The current C assignment excludes those scripts; arrange a bounded catalog update when the guard
is adopted as a routine runner selection rather than expanding this implementation silently.

Root supplied fresh evidence of 351 affected Infrastructure tests, 65 real read-only GET tests and a
Release build with zero warnings/errors. This reviewer did **not** run builds/tests, connect to a
database, mutate data, launch agents, commit or merge. Green counts do not resolve the source-wiring
and missing-input cases above. No library-documentation lookup was performed or claimed; findings
are based on repository contracts and source logic.

The complete candidate BrewPlan dataset has not been provisioned. Current GET evidence establishes
baseline reads plus refusal of the mismatched candidate profile, not successful 18-table candidate
materialization, full live hashes, ACLs or caller-connection lifetime after successful candidate
verification. Those remain pending separately authorized maintenance and subsequent real read-only
verification. No premature runtime BrewPlan Application/API/AI/UI feature claim is made.

Cleanup: no temporary review artifacts were created. Only this assigned durable report was written.
All reviewer writes and commands have stopped; no subprocess or background task remains running.

## Focused C1 recheck — 2026-10-14

Reviewed the stopped implementation against
`docs/superpowers/plans/2026-10-14-brew-plan-read-profiles-correction-1.md`, the current candidate
manifest wiring, exact profile parsing/precedence, generator compatibility and the frozen
`ReadFixtureSourceDriftTests.cs` / `ReadFixtureProfileEnvironmentTests.cs` regression tests.
Original findings above remain as the initial audit record.

- **R1 corrected in source.** `BrewPlanReadFixtureProfile.CreateCurrentManifest` now calls the
  existing `ReadDatabaseManifest.CreateCurrent` computation and takes both current baseline
  fixture-source and migration-source hashes from its result. Candidate source composition uses
  that measured baseline fingerprint, while the supplied live migration IDs and independently
  loaded expected snapshots remain separate. Baseline/candidate/migration byte-drift regression
  cases exercise the real pure generator inside owned source mirrors, changing only copied bytes
  and checking unchanged domain-table hashes alongside changed provenance hashes.
- **R2 corrected in source.** Load selects the raw process/user profile by `processProfile ??
  userProfile`; malformed present values reach the exact closed selector. File parsing preserves
  padding inside quoted profile values and validates the file value even when an explicit valid
  override exists. Other connection/identity normalization retains its existing helper. The new
  nonparallel environment tests cover whitespace/padded process inputs, valid controls and padded
  quoted file inputs with a valid override; they restore process settings in finally. User-level
  fallback uses the same raw path in source, though these tests intentionally do not mutate the
  user's persisted environment settings.
- **Baseline generator compatibility restored.** Explicit baseline output paths can use legacy
  custom basenames. Candidate selection still requires its exact candidate basename, and baseline
  generation cannot overwrite candidate or predecessor assets. The isolated custom-basename
  regression protects the restored behavior.

No concrete remaining defect was found in this bounded C1 correction. **R3 remains unresolved**
and belongs to the separately planned `AUDIT-GET-SAFETY-01`; this recheck does not mark log redaction
fixed. The previously documented candidate PostgreSQL-materialization limitation also remains.

Root supplied C1 RED evidence of 14 discovered regression cases (11 behavioral failures and three
controls) and a fresh style/build result of zero warnings/errors. At this recheck, root's independent
365 Infrastructure / 65 GET verification was pending; this reviewer did not execute or claim those
gates. Review activity was read-only except this report append: no builds/tests, database operations,
source edits, environment mutation or subprocess launch were performed.

Cleanup: no temporary review artifacts created. All reviewer writes and commands have stopped;
no background task remains running.

## AUDIT-GET-SAFETY-01 focused recheck — 2026-10-14

Reviewed the stopped actual helper/evidence-guard diff, bounded audit plan, RED record, frozen
PowerShell/filesystem tests and implementer report. **R3 is only partially corrected and remains
open.** The helper now handles the frozen 13 cases, doubled quote escapes and ordinary multiline
quoted password/username values, but the following concrete source paths still disclose suffixes.

### R3a — P2: a closed quote is accepted without validating the following credential boundary

Location: `artifacts/reusable/verify-get-queries.ps1:112`; equivalent continuation behavior at `:66`.

Synthetic single-line trigger: `Password="syntheticAlpha"syntheticBeta;Database=synthetic`.
The scanner treats the first nondoubled quote as a completed value, then copies the remaining text
because it contains no second password/username key. The resulting output contains
`Password=[REDACTED]syntheticBeta;Database=synthetic`. Although this is malformed connection-string
syntax, the accepted audit requirement explicitly says ambiguous credential diagnostics must hide
the remainder conservatively. The current implementation instead assumes an arbitrary suffix is
ordinary diagnostic text. The same issue occurs when the closing quote appears on a continuation
line. A backslash-escaped quote in an ambiguously formatted diagnostic reaches this same problem.

Validate the boundary after a closed credential quote before returning to ordinary diagnostic
printing; where syntax is ambiguous, suppress the remainder. Add single-line and multiline
closed-quote-plus-nondelimiter synthetic cases. These findings come from source tracing, not from
running a test or examining a real password.

### R3b — P2: masking named connection lines erases information needed to hide later lines

Location: `artifacts/reusable/verify-get-queries.ps1:69`–`:73`.

Synthetic two-line diagnostic:

```text
BREWBOT_TEST_READ_CONNECTION="Host=synthetic;Password='syntheticAlpha
syntheticBeta';Database=synthetic"
```

The whole-setting replacement removes the first line's entire value before credential scanning.
No continuation state is established, so the second line is printed unchanged, including
`syntheticBeta`. ADMIN/RUNTIME use the same path. Inline quoted credentials can establish
continuation state, but named connection-setting lines cannot. This defeats full hiding of a
quoted multiline connection diagnostic despite the implementation report's general multiline
claim. A connection assignment whose value starts on a following line has the analogous issue.

Retain enough original-line parsing state before whole-setting replacement to suppress the complete
multiline value, or use a conservative multiline policy when the assignment is incomplete. Add
synthetic multiline READ/ADMIN/RUNTIME connection-setting cases; current durable 13 cases are all
single-line and do not cover this branch interaction.

### Evidence guard and verification limits

The evidence guard now walks existing components from the trusted repository root, checks attributes
before descending, rejects a target link or non-directory target, and inspects every existing tree
child before recursion. Fresh missing paths remain valid without creating anything. This satisfies
the bounded requirement to reject pre-existing links before reading recovery evidence; no concrete
remaining guard defect was found. Synchronous inspection is appropriate for this small, explicitly
scoped admin-evidence tree. This does not establish protection against concurrent filesystem changes,
which the accepted plan explicitly excludes.

The implementer reports 194 Infrastructure tests, 13 synthetic redaction cases, 18 selection cases
and an additional ordinary multiline control passing. Root's independent fresh gates were still
pending at this recheck. Those cases do not protect the two suffix scenarios above, so acceptance
should wait for correction and meaningful synthetic regressions. No database read path changed;
the plan correctly selects no integration suite.

No tests/builds/database operations or source edits were performed by this reviewer. Only this
assigned report was appended; no temporary artifacts were created. All reviewer writes and commands
have stopped; no background task remains running.

## AUDIT-GET-SAFETY-01 C1 final R3 disposition — 2026-10-14

Reviewed the stopped corrected helper against the audit correction plan and expanded frozen
20-case synthetic test. **R3, including R3a and R3b, is corrected in the reviewed source.**

Named READ/ADMIN/RUNTIME connection assignments are now recognized before masking their value;
the helper determines unmatched quote state from the original value rather than the redacted
replacement. Continuation lines remain suppressed until the quote closes. An assignment with no
same-line value separately suppresses its next value line and establishes any required quote state.
Single/double quotes and doubled quote escapes remain handled. Existing credential parsing resumes
only after an acceptable closing boundary.

Both the ordinary quoted-value branch and the multiline continuation branch now require whitespace
followed by a semicolon or end of line after the closing quote. Ambiguous suffixes are discarded
instead of printed. This directly closes the previously reported single-line and continuation
suffix disclosures while preserving the valid two-field multiline control and ordinary diagnostics.
Source inspection also covers the interaction of an outer quoted named connection value and a
multiline inner credential: the outer continuation remains hidden through its closing quote.

The frozen expansion adds READ/ADMIN/RUNTIME multiline cases, password/username ambiguous suffixes,
a multiline ambiguous suffix and a valid multiline two-field control. Root supplied independent
RED evidence of six failures and 14 controls before this correction, then fresh GREEN evidence:
194 Infrastructure / 20 synthetic redaction / 18 selection cases, plus Release build with zero
warnings/errors. These results are root's verification, not this reviewer's execution. The protected
evidence guard is unchanged from the prior focused review.

No concrete remaining defect was found in this bounded correction. Historical findings remain in
this report as the audit record; this disposition supersedes their pending status. Candidate
BrewPlan real-database materialization remains a separate previously documented rollout limitation.

Review was read-only except this report append. No source edits, builds/tests, database operations
or temporary review artifacts. All reviewer writes and commands have stopped; no background task
remains running.

## Final named-setting prefix recheck — 2026-10-14

Inspected the root's final two-line helper amendment and four additional frozen synthetic cases.
The named-setting branch now prints only the matched public setting key plus `[REDACTED]`, so an
earlier password/username diagnostic prefix is not emitted. Quote continuation state is computed
from the entire suppressed original line, including any opening quote preceding a setting-like
token. This closes the security reviewer's F6 prefix disclosure and protects the multiline case
where the named token occurs inside a credential. The four new cases cover password, username,
multiple credential prefixes and that multiline embedded-token interaction.

No concrete remaining defect was found in this final bounded amendment; R3's corrected disposition
stands. Root supplied fresh 24/24 redaction, 194 Infrastructure and 18 selection passes plus Release
zero warnings/errors, after independently reproduced RED stages of 3/24 and then 1/24 failures.
This reviewer performed source inspection only and did not execute those checks.

Only this assigned report append was written. No source edits, builds/tests, database operations
or temporary artifacts. All reviewer writes and commands have stopped; no background task remains.
