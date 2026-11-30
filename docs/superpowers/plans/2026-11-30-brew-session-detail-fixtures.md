# Brew session detail fixture plan

**Goal** — create a deterministic synthetic dataset for PostgreSQL verification of the BrewSession detail query. The owner sees current actual usage and steps. Voided usage remains available only in history, even if an older positive revision exists.

**Baseline** — `c315ac415d9c00e9ca38c566086543d3d27bfb2b` on `feat/application`. Antigravity implements one bounded step through the file protocol. Codex supplies behavioral RED tests and independently accepts the result.

[User decision](../../decisions/2026-10-07-product-clarifications.md#структура-фактической-варки-расхода-и-измерений) · [Viewer](../../architecture/2026-10-07-ui-read-models.md) · [Physical schema](../../architecture/schema/modules/06-brewing.md) · [Targeted GET policy](../../decisions/2026-10-11-targeted-integration-tests.md)

## PREP-BREW-DETAIL-01A fixture data

This step adds 20 disconnected rows: 3 actual steps, 5 usage headers, 6 immutable usage revisions and 6 domain operations. Use the named existing owner, session, plan, plan revision, plan step, plan ingredient, inventory and Canonical anchors. All new rows belong to `ReadFixtureIds.OwnerA`. Existing session/plan/stock/operation rows stay as they are. The tracked case supplies a valid package link for detail readings. This dataset has no ledger or stock mutation scenario.

`B` is UTC `2026-10-13T09:00:00Z`. Times in the tables are minutes after `B`. An em dash denotes null. IDs use the form `000000xx-0000-0000-0000-00000000000n`, with hexadecimal `xx` and row number `n` from 1 to 6. Parent order and exact history pointers are part of the fixtures. Each method returns fresh row objects in ascending ID order on every call.

| Table | Prefix `xx` |
| --- | --- |
| `brew_session_step` | `2e` |
| `brew_ingredient_usage` | `2f` |
| `brew_usage_revision` | `30` |
| `domain_operation` | `31` |

### Actual steps

All three have `CreatedAt=B+5`, `UpdatedAt=B+45`, `ConcurrencyVersion=1`.

| Step | Session / plan / revision | PlanStep / parent | Kind / snapshot / position / status | Est. start / end | Actual start / end / confirmed | Notes |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | `Session1` / `Plan3` / `Revision5` | `Step7` / — | `Timed` / `Actual mash rest` / 1 / `Completed` | 5 / 35 | 8 / 40 / 42 | `Rest needed extra minutes` |
| 2 | `Session1` / `Plan3` / `Revision5` | `Step8` / actual step 1 | `Action` / `Mash check` / 1 / `Active` | 10 / — | 13 / — / — | — |
| 3 | `Session5` / `Plan7` / `Revision9` | — / — | `Wait` / `Stopped hold` / 0 / `Cancelled` | — / — | — / — / — | — |

### Ingredient usage and revisions

Headers use `CreatedAt=B+10`, `UpdatedAt=B+45`, `ConcurrencyVersion=1`.

| Usage | Session / plan / revision | Stock mode / plan ingredient / item / current Canonical | Current usage revision |
| --- | --- | --- | --- |
| 1 | `Session1` / `Plan3` / `Revision5` | `Tracked` / `Ingredient7` / `OwnerAPilsnerPackage1` / `PilsnerMalt` | 2 |
| 2 | `Session1` / `Plan3` / `Revision5` | `AssumedAvailable` / — / — / — | 3 |
| 3 | `Session1` / `Plan3` / `Revision5` | `AssumedAvailable` / — / — / — | 5 |
| 4 | `Session5` / `Plan7` / `Revision9` | `AssumedAvailable` / — / — / — | 6 |
| 5 | `Session2` / `Plan4` / `Revision6` | `AssumedAvailable` / — / — / — | — |

Each row revision references the same owner and session as its usage and the operation with the matching fixture number. The `CreatedAt` matches its operation's recorded UTC time, `B + (20 + n)` minutes. The row `RevisionNumber` is the number in its own usage, independent of fixture ID. Only revision 5 has `IsVoid=true`. Nullable references and properties not listed in the table or the next paragraph are null including `ValuationId`.

| Revision ID | Usage / revision number | OriginalName | Amount / unit | OccurredAt | Kind |
| --- | --- | --- | --- | --- | --- |
| 1 | 1 / 1 | `Saved lot P-04` | `105.000000` / `g` | 12 | `Malt` |
| 2 | 1 / 2 | `Saved lot P-04` | `96.250000` / `g` | 12 | `Malt` |
| 3 | 2 / 1 | `Saved acid sample` | `2.125000` / `ml` | — | `WaterAddition` |
| 4 | 3 / 1 | `Saved erroneous addition` | `5.000000` / `g` | 15 | — |
| 5 | 3 / 2 | `Saved erroneous addition` | `0.000000` / `g` | 15 | — |
| 6 | 4 / 1 | `Saved tablet` | `2.000000` / `each` | 17 | `FiningOrProcessingAid` |

Revisions 1 and 2 use `CanonicalAtUseId=PilsnerMalt`, `GrainState=Milled`, `MoisturePercent=4.2`, `ColorEbc=0`, and `ExtractPercent=80` with `ExtractBasis=DryBasis`. Revision 2 has `Notes=Corrected actual amount`. Revision 3 has `ConcentrationPercent=10`, `ConcentrationBasis=MassFraction`, `DensityGPerMl=1.12`. Revision 5 has `Notes=Duplicate entry was voided`. Keep the unset header in S2 distinct from the voided usage in S1. The detail contract will define treatment of a null pointer before its own tests are fixed.

### Domain operations

Operations 1, 3, 4 and 6 have kind `FixtureRecordUsage`, operation 2 `FixtureCorrectUsage`, operation 5 `FixtureVoidUsage`. For operation `n`, use `IdempotencyKey=fixture-brew-session-detail:usage:n`, `RequestHash` as lowercase SHA-256 of its UTF-8 idempotency key, `Status=Committed`, `ConcurrencyVersion=1` and its revision's matching target plan and session. `CreatedAt`, `UpdatedAt` and `CommittedAt` are all `B + (20 + n)` minutes. Other optional columns are null, including candidate pointers.

## Contract and write scope

- Create `server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewSessionDetailFixtureData.cs` as a static factory with `CreateSteps()`, `CreateUsages()`, `CreateRevisions()` and `CreateOperations()`. Return `IReadOnlyList<BrewSessionStepRow>`, `IReadOnlyList<BrewIngredientUsageRow>`, `IReadOnlyList<BrewUsageRevisionRow>` and `IReadOnlyList<DomainOperationRow>` respectively. IDs and construction helpers may live in that file. Use existing `ReadFixtureIds` and `BrewPlanFixtureIds` anchors.
- Codex owns the design, compiling empty factory scaffold and `server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewSessionDetailFixtureDataTests.cs`. Verify behavioral RED on the empty dataset. The assigned Antigravity write paths are **only** the factory and `docs/superpowers/reports/2026-11-30-brew-session-detail-fixtures-antigravity.md`. The tests, plan, product decision, roadmap and RED report are frozen at publication.
- This step creates no SQL, profile or manifest and makes no database connection. The later separately scoped composition must load operation rows, usage headers without current pointers, then revisions and their explicit current pointers. Load parent steps before child steps. Reuse the existing immutable profile and GET reader architecture for later verification. Changing the persistent fixture database requires a separate authorized maintenance step.

## Verification

1. Codex writes tests and records actual expected assertion failures against the empty factory. The existing plan resource fixture core tests are a pure control. [Confirmed RED](../reports/2026-11-30-brew-session-detail-fixtures-red-codex.md).
2. Run `dotnet tool restore`, `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore`, `dotnet csharpier format .`, `powershell -File scripts/check-code-style.ps1` and `dotnet build server/BrewBotApp.slnx -c Release -m`.
3. Run `dotnet test server/tests/BrewBotApp.Infrastructure.Tests -c Release --no-build --no-restore --filter 'FullyQualifiedName~BrewSessionDetailFixtureDataTests|FullyQualifiedName~BrewPlanResourcesFixtureCoreTests' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0`. Record CPU, exact selection, counts and durations. This pure fixture factory changes no read or write path, so the targeted policy selects zero integration tests.
4. Report exact file scope, verification and cleanup, stop task commands/writes and publish RESULT. Codex independently reviews and verifies before committing.
