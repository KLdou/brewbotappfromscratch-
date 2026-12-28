# P2-SESSION-FIXTURE-61 — session analysis fixture accuracy
Antigravity/file feat/application e0d843b. Read AGENTS, handoff, test-first, architecture,
database, csharp, verification and review rules. No DB, real lifecycle, real reader
settings, staging, commits or P3. Codex owns docs/register.
## Validate each ExternalReview/brewbot-review-bd820f3b6665.md:8,11,14 at SHA and HEAD
- 61.1 RED on real SessionAnalysisFixtureEncoder: 1 vs 1.00000000000000000000000000001
  distinct; 1e30 vs equivalent integer equal. Exact JSON numeric normalization with
  mantissa/exponent, no rounding or unbounded expansion (guard extreme exponents).
  Keep existing stable encodings for current fixtures, +/- zero, key sorting, nulls.
- 61.2 Verify production selection actually uses highest RevisionNumber against
  adversarial data. Use isolated offline fixture variant built from actual
  SessionAnalysisFixtureData.CreateIngredientReferences: R2 has LOWER ID, earlier
  effective timestamp, and test selection in BOTH input orders. Assert exact
  reference ID, revision 2, 81.25 DryBasis on actual repository path. Avoid tautological
  tests. Check existing tests first; if already covered prove it. Test gap only:
  do NOT change existing persistent v1 data/identity, keep 755b9574... and table
  hashes pinned. Document live fixture limitation. No production selection change.
- 61.3 Seed SQL file absent from source list. RED mirror test modifying ONLY
  SessionAnalysisGetSeed.cs changes session-analysis source fingerprint only;
  earlier profiles unaffected. Add to scoped profile source list. Update only
  session-analysis fixture SOURCE fingerprint pin(s) via existing offline generation,
  preserve all table hashes, schema, migrations, fixture data and ACLs. Check formatting
  of hashed C# before computing pins. Never change other profile manifests.
## Allowed scope
server/tests/BrewBotApp.TestSupport/{Fixtures/Reads/SessionAnalysisFixtureEncoder.cs,
Fixtures/Reads/session-analysis-fixtures.manifest.json,Postgres/Reads/ReadFixtureProfileSourceFingerprint.cs};
server/tests/BrewBotApp.Infrastructure.Tests/{Postgres/SessionAnalysis*Tests.cs,
Postgres/ReadFixtureSourceDriftTests.cs,Repositories/BrewSessionAnalysisReadRepository*Tests.cs}
and existing source mirror test helper if needed. Report
docs/superpowers/reports/2026-12-28-session-fixture-precision-antigravity.md with separate
verdicts, commands, timings, totals, CPU, changed pins, cleanup and gaps.
## Gates
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/fixture61/red -Phase red -SkipFull -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionAnalysis'
    ./scripts/run-task-gates.ps1 -OutDir .artifacts/fixture61/final -Phase final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~SessionAnalysis|FullyQualifiedName~ReadFixtureSource'
Unique retries and preserve evidence.
Full offline Application and Infrastructure. Style at pre-commit only. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.


## Codex correction 1 — P2-SESSION-FIXTURE-61-C1 (base unchanged)
Supersede only the ban on updating inherited source pins: allow fixtureSourceSha256
ONLY in all seven derived *-fixtures.manifest.json snapshots in TestSupport/Fixtures/Reads.
No other manifest fields, encoding or EOL changes. Baseline unchanged. Use Option A:
SessionAnalysisGetSeed.cs added exclusively to sessionAnalysisSourcePaths. Verify
a seed-only mirror mutation does not affect any predecessor. Keep one hashing path.
Run original 61.1-3 plan with original RED + final paths, no live DB. Append evidence
and publish RESULT after stopped commands then wait.


## Codex correction 2 — P2-SESSION-FIXTURE-61-C2 (base unchanged)
Keep C1 work. Additionally allow only expectedFixtureSourceSha256 constant in
server/tests/BrewBotApp.Infrastructure.Tests/Postgres/ActualResultReadFixtureProfileTests.cs
to match updated actual-results fixtureSourceSha256. RED 1e-9223372036854775808
expect InvalidOperationException not OverflowException in fixture61/red3 then
use signed bounds comparison. Refresh session pin as needed after formatting
hashed source. Full final gates per original plan in fixture61/final2.
Append evidence, no live DB, publish RESULT after all commands stop then wait.
