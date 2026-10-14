# Independent two-day code review — security and operational safety

Reviewer: GPT-6.1 Sol, independent review requested by the user. Date: 2026-10-14 (Europe/Minsk).

Scope: committed changes `49a7ca7b0d1588608ed648481447395984b954ea..eb1a1f9c68ffd071a2fdc9b4c47d88c12fe9219d`, plus the stopped PREP-PLAN-GET-01C working changes and new files. Primary checkout, `feat/application`. Excluded the pre-existing user AGENTS.md deletions and untracked infrastructure review. No other reviewer's findings were read before this report.

## Actual findings

### F1 — P2: candidate preflight does not detect baseline or migration source drift

Location: `server/tests/BrewBotApp.TestSupport/Postgres/Reads/BrewPlanReadFixtureProfile.cs:35` (especially lines 39–41).

`CreateCurrentManifest` calls `ReadDatabaseManifest.LoadDefault()` and copies `baseline.MigrationSourceSha256`; it also passes the snapshot's `baseline.FixtureSourceSha256` to `ReadFixtureProfileSourceFingerprint.ComputeCurrent`. `LoadDefault` only deserializes a fixed manifest. It does not compute either current source fingerprint. In contrast, `ReadDatabaseManifest.CreateCurrent` reads and hashes the current migration files and seven baseline fixture files. The baseline profile uses that method, but the candidate profile never does.

Concrete trigger: change any baseline source file outside the candidate eight-file closure, or change a migration source file, without regenerating the fixed manifests. A comment-only byte change is sufficient and leaves schema/fixture rows unchanged. Candidate `LoadExpectedManifest`, expected generation and live `CreateCurrentManifest` continue using the old baseline/migration fingerprint. Their comparison can pass even though required current-source verification should reject the drift. A migration source change need not change the existing live catalog, so catalog checking does not close this gap.

Requirement: PREP-PLAN-GET-01C explicitly requires the CURRENT baseline seven-file fingerprint from `CreateCurrent`, and the existing current migration fingerprint. This weakens a verification gate, not runtime owner isolation. Fix by deriving both current source fingerprints from the existing current-manifest computation before composing the candidate fingerprint, retaining the fixed snapshot as the independent expected value. Add behavioral tests for current baseline-file and migration-source byte drift; the present fingerprint test exercises supplied dictionary bytes, not this integration of source closures. Do not regenerate the snapshot merely to make the tests pass.

### F2 — P2: profile configuration is normalized before the closed selector can reject it

Location: `server/tests/BrewBotApp.TestSupport/Postgres/Reads/ReadTestDatabaseSettings.cs:137`; related file parsing at line 334 and `FirstNonBlank` at line 459.

`Load` uses `FirstNonBlank(processProfile, userProfile)`. This silently discards a present whitespace-only environment value and trims surrounding whitespace from a nonblank value. Consequently `BREWBOT_TEST_READ_FIXTURE_PROFILE=" brew-plan-v1 "` becomes an accepted candidate ID, and a whitespace-only process value silently falls through to the user/file/default profile. Quoted file values are also trimmed inside their quotes before selection, so a file value `" brew-plan-v1 "` is accepted.

Concrete consequence: a malformed explicit profile can select another configured/default profile and open its database rather than fail before DB access. `Resolve`, `Create` and direct `FromSources` correctly reject these inputs, so current pure tests of those entry points do not establish the production loading path's fail-closed behavior.

Requirement: C's closed selector accepts only exact ordinal names; every non-null empty/whitespace/case variant or unknown ID rejects. Use null-based environment precedence for this new key, preserving the supplied value until `Resolve`, and preserve quoted profile value contents for exact validation. Keep existing connection/generation normalization where its contracts require it. Test process/user/file loading paths as well as direct selector calls. No database mutation or live environment inspection is needed to reproduce the selector behavior.

### F3 — P2: evidence path validation permits a junction escape outside the owned artifact directory

Location: `server/tests/BrewBotApp.TestSupport/Postgres/Reads/EquipmentFixtureUpdateGuard.cs:616`; write consumer `EquipmentReadFixtureUpdater.cs:299`.

`ValidateEvidenceDirectory` checks rooted paths and lexical containment with `Path.GetFullPath`/`StartsWith`, but never checks reparse points in the evidence path or its parents. The updater separately validates the registry path through `ReadSettingsPublisher`, which does reject reparse escapes, but that is a different directory and does not protect the evidence destination.

Concrete trigger: `.artifacts/equipment-fixtures-01` (or one of its child directories) is a directory junction to a location outside the repository. Choose a nonexistent child beneath it as the evidence directory. Lexical validation passes; `ValidateFreshEvidenceDirectory` also passes because that child does not exist. `Directory.CreateDirectory(preimagesDir)` and subsequent preimage/marker writes then create files outside the task-owned location. Recovery also follows existing evidence/preimage paths without checking their physical containment.

Requirement: equipment maintenance confines evidence to the ignored repository-owned `.artifacts/equipment-fixtures-01/` location and refuses outside paths. The defect permits out-of-scope filesystem writes and undermines durable evidence ownership; it does not by itself authorize a different database or expose passwords. Apply the same ancestor/target reparse rejection principle used by the settings/registry guard, including recovery evidence before reading/writing it. Add a filesystem guard test using an owned synthetic link or an equivalent injectable path-attribute boundary. No junction was created during this review.

## Reviewed behavior and evidence

Read-only commands used: `git status --short`, `git diff --stat`, committed and working `git diff` by path, `rg`/`rg --files`, and `Get-Content` with bounded selections. Reviewed actual production query and repository code; common access/validation and DI changes; equipment fixture SQL/encoding/maintenance and metadata recovery; manifest/current-source hashing; candidate fixture composition, full scalar projections and selected profile/settings/CLI paths; GET fixture wiring; reusable selection runner; and relevant unit/GET tests and contracts. Findings above are code-path deductions with concrete inputs, not assertions that unrun tests failed.

Authority read included AGENTS.md, GEMINI.md and collaboration policy; original specification and fresh-start/UI decisions/read models; basic authenticated-read decision; recipe/equipment designs and tool cards; equipment maintenance plan; BrewPlan core and current C profile plan. No library documentation question required an external lookup; no Context7 or web lookup is claimed.

- Trusted actor identity is checked before persistence. Shared services do not introduce caller-supplied actor IDs; removing per-domain read grants follows the accepted basic-read decision.
- Recipe roots, selected accepted versions and children are owner-scoped. Current-version navigation uses the existing composite owner/recipe/version FK; it is not an unscoped cross-owner join. Saved/archive/current-version validation and historical selected-version fields remain distinct.
- Equipment root, powers and optional device are filtered before materialization, retain null versus zero, and use scalar projections with explicit order. No demonstrated owner disclosure or N+1 regression was found in these query implementations.
- Maintenance pins the authorized database/generation/reader identity and verifies live OIDs/server/nonce/schema before mutation. LOGIN restoration revalidates ownership on both original and fallback connections. The bounded transaction only inserts equipment fixture rows/grants SELECT; metadata recovery checks exact saved bytes and hashes and retains interrupted evidence. No new database dropping, connection termination, global pool clearing or arbitrary SQL client tool was found in the reviewed additions.
- Candidate projections explicitly select all persisted scalar fields for the five tables and use caller-owned connection configuration; composition retains the accepted baseline rows and adds the candidate rows. Candidate preflight intentionally executes 16 baseline data SELECTs plus five full projections. This is the documented compatibility tradeoff, not an N+1 finding.

## Limitations and non-findings

No source edits, builds, tests, database connections, schema exports, maintenance commands, subprocess agent launches or further delegation were performed. Actual `.env` contents and credentials were not read. Existing reports and test assertions were not substituted for executed evidence. Review covered all task families, with detailed tracing of production and operational paths and targeted test inspection; this is not a claim of line-by-line inspection of every historical report or every test assertion in the 169-file scope.

The root reported a fresh Release build with zero warnings/errors, 351 affected Infrastructure tests and 65 read-only GET tests. These are root-provided results, not this reviewer's executions. Their green status does not disprove the three uncovered cases.

The candidate 18-table BrewPlan dataset is not provisioned. Current GET evidence covers baseline readers and a negative profile guard, not successful candidate full materialization, connection lifetime or all candidate hashes on PostgreSQL. Those remain pending a separately authorized maintenance task. This is an explicit rollout limitation, not a defect requiring unauthorized provisioning in C. No demonstrated performance issue warrants an invented index, query rewrite, broad integration run or calculator scope expansion.

## Handoff

Only this report was written. No temporary artifacts were created; no cleanup was necessary. All reviewer commands and writes have stopped. Root may reproduce the findings with proportionate pure behavioral/guard tests and reconcile requirements before a bounded correction handoff. No commit, merge or push was performed.

## C1 focused follow-up — 2026-10-14

Performed after the implementer stopped and root reported fresh formatting/style/build (0 warnings/errors). Read the correction-1 plan, frozen `ReadFixtureSourceDriftTests.cs` and `ReadFixtureProfileEnvironmentTests.cs`, and the current candidate profile, settings parser and generator branch. No source edits, builds, tests, database access or actual environment/credential inspection were performed.

**F1 fixed in source:** `BrewPlanReadFixtureProfile.CreateCurrentManifest` now calls `ReadDatabaseManifest.CreateCurrent` to derive current baseline fixture and migration source fingerprints, then composes the candidate closure using the current baseline fingerprint. Supplied live migration IDs remain preserved. The fixed candidate snapshot is still independently loaded and compared with regenerated expectations, so comment-only baseline/migration source drift is detectable. The new mirror tests mutate only copied source bytes, execute the actual pure generator and assert source-hash changes while fixture data/schema/migration IDs stay constant. These protect the original failure scenario without requiring database access.

**F2 fixed in source:** `Load` selects `processProfile ?? userProfile`, passing exact values through to `Resolve`. Quoted profile file contents are unquoted without trimming their internal padding; other setting normalization is retained. Malformed file profiles are validated even when an explicit valid override exists. Frozen regressions exercise process whitespace/padding and quoted-file padding with synthetic settings and finally-restored process values under a nonparallel collection. The same null/presence handling applies to the user environment value by source inspection; these tests do not explicitly set persistent user environment variables.

**F3 remains open:** equipment evidence reparse/junction containment was excluded from C1 and is pending the separate AUDIT-GET-SAFETY-01 task. No claim of a fix is made.

### F4 — P2: restored baseline generator can overwrite protected manifests through filename casing

Location: `server/tests/BrewBotApp.TestSupport/Program.cs:119` (lines 119–120).

The correction correctly restores legacy arbitrary baseline output basenames, but protects the candidate and predecessor names with case-sensitive `==` comparisons. On this Windows checkout, filenames resolve case-insensitively. An explicit baseline target such as `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BREW-PLAN-FIXTURES.MANIFEST.JSON` bypasses both protected-name checks and `File.WriteAllText` overwrites the existing candidate asset with the baseline manifest. The uppercase predecessor basename similarly overwrites the fixed historical predecessor. This violates correction-1's required protected-manifest preservation and can corrupt the independent expected/recovery snapshots. The candidate's exact basename check does not protect the baseline branch.

Use case-insensitive comparison for forbidden basenames on the supported Windows filesystem and add a real pure-generator regression against mixed-case protected targets in an owned mirror, checking nonzero exit and unchanged bytes. This is a source-proven path; no overwrite was attempted during review. No other concrete unresolved C1 issue was found in the focused paths reviewed.

Evidence status: root reported RED with 14 tests (11 expected behavioral failures, 3 controls) and Luna reported 365 Infrastructure / 65 GET passing. Root independent test execution was pending when this focused review started. Those executions are not attributed to this reviewer. Candidate successful PostgreSQL materialization remains deferred as documented in the initial review.

Only this dated follow-up was appended to the review report. Original findings are preserved. No temporary artifacts were created. All reviewer commands and writes have stopped.

### C1 final focused disposition — 2026-10-14

Read only the two protected-name comparisons and the newly added four generator regression cases after root's stopped trivial fix. Both protected basenames now use `StringComparison.OrdinalIgnoreCase`, closing the Windows filename-casing bypass. The new pure-generator theory covers lowercase/uppercase candidate and predecessor targets, asserts rejection and preserves the existing marker content. **F4 is resolved in source.** F1/F2 remain resolved as reviewed above; no unresolved C source finding remains from this reviewer. F3 remains pending the separate equipment safety task.

Root reports the original four-case RED as two uppercase behavioral failures and two lowercase controls, with zero skipped; post-edit style/build passed with zero warnings/errors. This reviewer did not execute those checks or tests. Only this disposition was appended; no source/build/test/DB operations or temporary artifacts. All reviewer commands and writes have stopped.

## AUDIT-GET-SAFETY-01 focused recheck — 2026-10-14

Read the audit plan, actual RED report, stopped Luna report, implementation diff, frozen filesystem tests and actual helper-extraction PowerShell tests. No source edits/builds/tests/database commands were performed. Earlier cleanup-rejected resources were not touched.

**F3 resolved in source for the accepted pre-existing-link scope.** The evidence guard retains lexical ownership checks and now checks each existing ancestor and the target for `ReparsePoint`. For an existing evidence tree it inspects each child's attributes before deciding whether to recurse, rejecting linked directories/files without entering their targets. A nonexistent owned fresh path is validated without creating it. The updater still calls the guard before loading settings or opening a database, for both normal and recovery invocations. Frozen tests exercise real isolated ancestor/target/preimages junctions and an ordinary-path control, with link cleanup preceding owned directory cleanup. No claim of protection against concurrent filesystem replacement is made; that race is explicitly excluded by the approved audit plan.

### F5 — P2: redaction still prints ambiguous quoted-value suffixes and named-setting continuations

Location: `artifacts/reusable/verify-get-queries.ps1:112`; related named connection-setting replacement at line 71.

The new scanner handles ordinary quotes/embedded semicolons/doubled escapes and raw multiline credential values. However, after finding a closing quote, it sets `$remaining` to every subsequent character and continues ordinary output scanning without checking whether the value actually ended at an accepted delimiter. For the synthetic ambiguous diagnostic `Password="syntheticAlpha"syntheticBeta;Database=synthetic`, the helper hides `syntheticAlpha` but prints `syntheticBeta;Database=synthetic`. The same suffix leak applies to quoted Username. This contradicts the audit contract that ambiguous credential syntax must redact conservatively instead of printing a suffix. A quote followed by additional credential characters should keep the whole uncertain value hidden through its delimiter/end, rather than classifying the suffix as benign diagnostics.

The named connection-setting replacement also removes the opening quoted value before the scanner can establish continuation state. A synthetic two-line diagnostic `BREWBOT_TEST_READ_CONNECTION="Host=synthetic;Password='syntheticAlpha` followed by `syntheticBeta';Database=synthetic"` hides the first line but prints the second line's secret fragment, because `$continuationQuote` remains zero. Admin/runtime setting lines have the same path. This is a continuation of a quoted diagnostic, not a request to support multiline environment files. Apply conservative continuation handling to named settings as well as raw password/username entries, or conservatively suppress an ambiguous named-setting block. Ordinary one-line diagnostics should remain visible.

These are code-path deductions, not newly executed RED. The frozen 13 synthetic tests cover ordinary and unterminated quoted values but neither quote-closed ambiguous suffixes nor named-setting multiline continuations; their passing result does not exclude these scenarios. Add synthetic tests for both paths and benign trailing diagnostics without using actual credentials. No raw real log was inspected.

Evidence: Luna reports 194 Infrastructure tests, 13 redaction cases and 18 selection cases passing with 0 skipped, and Release build 0 warnings/errors; root independent gates were pending when this review started. These are attributed report results, not reviewer executions. No database read path changed and no integration run is needed to prove this correction's required behavior.

Only this recheck was appended to the report. No temporary artifacts or links were created, no existing evidence was cleaned and no source was edited. All reviewer commands and writes have stopped. The filesystem finding is closed; the redaction finding above requires a bounded follow-up before full audit acceptance.

### AUDIT C1 disposition — 2026-10-14

Read the current helper and seven added permanent synthetic cases after stopped correction. F5's inline/continuation quoted suffix leaks are fixed by validating a delimiter/end boundary after closing quotes; named setting values are inspected for unclosed quotes before masking and now retain continuation state. The new cases cover all three named settings across multiline values, ambiguous password/username suffixes, ambiguous multiline closing suffixes and benign trailing fields. **F5's originally reported cases are resolved in source.** F3 remains resolved and the guard was unchanged in this correction.

### F6 — P2: early named-setting return exposes credentials preceding the setting

Location: `artifacts/reusable/verify-get-queries.ps1`, the `$connectionSetting.Success` branch's `Write-Output ($line.Substring(0, $valueStart) + '[REDACTED]')`.

The named-setting matcher is unanchored and can find a setting anywhere on the line. The new early return outputs everything preceding the setting value verbatim and skips the generic credential scanner. A synthetic diagnostic `Password=syntheticAlpha; BREWBOT_TEST_READ_CONNECTION=Host=synthetic;Password=syntheticBeta` now prints `syntheticAlpha` in that prefix. A Username prefix or either other named setting has the same behavior. The previous mask-then-scan structure did scan prefixes, so this is an introduced regression. Required password/username redaction applies to the whole diagnostic, not only text following a named setting.

Redact the prefix before returning, or conservatively mask the entire line containing a named connection setting. Add a synthetic case with a credential preceding the named key (including username as appropriate), asserting no prefix or setting-value secret fragment survives. This finding is deduced directly from the unconditional substring output; no real logs were read or new tests run by this reviewer.

Root reports fresh independent 194 Infrastructure / 20 redaction / 18 selection passes and Release 0 warnings/errors; added-case RED was six failures and fourteen controls. These results establish the exercised scenarios, not F6, which is absent from those inputs. No other concrete issue was found in the focused recheck. Only this disposition was appended. All reviewer commands and writes have stopped; no source/build/test/DB operations or artifact cleanup were performed.

### AUDIT final F6 disposition — 2026-10-14

Read the two corrected named-setting branch lines and four added permanent cases after root's stopped fixes. Output now contains only the matched recognized setting key/delimiter and `[REDACTED]`, so an unprocessed prefix cannot expose earlier credentials. Continuation quote state is computed from the entire suppressed line, covering a named token inside an already-open multiline password. The added cases cover password/read, username/admin, multiple credentials/runtime, and that nested-token multiline scenario. **F6 is resolved in source.** F3/F5 remain resolved; no concrete unresolved audit finding remains from this reviewer.

Root reports actual independent final 24 PowerShell redaction cases, 194 Infrastructure tests and 18 selection cases passing, and Release build 0 warnings/errors. Root's new RED evidence was three prefix failures with twenty controls, then one nested-token failure with twenty-three controls. No test expectation was weakened. These executions belong to root, not this reviewer.

Only this final disposition was appended, preserving the earlier failed review states. No source edits, builds, tests, DB access, artifact reads/cleanup or temporary resources. All reviewer commands and writes have stopped.
