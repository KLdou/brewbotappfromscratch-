# Unified dictionary GET fixtures — independent acceptance

**Date:** 2026-10-12. **Tasks:** DATA-UNIFIED-GET-01 and C1.
**Branch:** `feat/application`, primary checkout.
**Baseline:** `c3ca45ecc7367507c117a6d1a2cabfd2ccbea9ea`.
**Decision:** accepted for a focused commit after the stopped C1 handoff and
the Codex corrections below. This is not the user's final feature acceptance,
main merge authorization or permission to push.

## Delivered behavior and scope

Explicit fixture provisioning now composes the reviewed Unified dictionary with
separate synthetic GET scenarios. Normal GET execution does not import, provision,
migrate, reset or connect to the old application. No production contracts, tool
adapters, migrations or schema changed, so existing agent tool cards need no edits.

- 354 original canonical UUIDs, keys, names, timestamps and active states retained.
- 1000 original raw aliases and their source metadata retained in the exact JSON.
- All 207 substitution records and every source usage scope retained as provenance.
- Mapping: Malt 59, Hop 88, Yeast 199, Grain/Flakes -> Adjunct 7, rice hulls ->
  FiningOrProcessingAid 1. All imported parents/descriptions remain null; concurrency
  1 and Tracked stock mode are explicit target defaults.
- 15 separate synthetic canonical rows remain, giving 369 total canonical rows.
  All inventory, owners and reservations are synthetic; no legacy private data imported.
- Real Magnum/Магнум and Pilsner/Пилснер resolve to original IDs. Real ambiguity
  for Exp 06277 and Lallemand Wit is preserved, including totals before pagination.
- Synthetic hierarchy, owner isolation, inactive, punctuation, null and stored-kind
  mismatch scenarios remain covered.

The exact source JSON is 453957 bytes, SHA-256
`0ff77207b3dcf1858c308bc1e18fdf3053f5628563f0f584d550261f889a183b`.
Reviewed mapping SHA-256 is
`9dc25049987186fa520d33b5f876e5708188578d84f11ae73ae01895b176918f`.
Final provenance SHA-256 is
`87c933192ded57d93241d73f01cc76c069f8e261508b7d7dc3c0815de71299f9`.
Git filtered/unfiltered object IDs now agree for both JSON files. The exact export
uses a specific `-text` attribute; generated provenance uses LF.
The staged whitespace check also required a file-specific `whitespace=cr-at-eol`
attribute for the exact export's original terminal CRLF. Its bytes were preserved;
ordinary Markdown trailing spaces in the implementer report were removed.

## Review and corrections

Initial review found checkout normalization changing pinned bytes, an incorrect
provenance source hash, invented no-space alias spellings and incomplete evidence.
C1 fixed those source defects and removed the ignored-export locator fallback.
Codex independently compared all substitution fields and usage-scope counts to the
exact source, checked endpoints and source hashes, and strengthened the pure test to
retain these assertions. The complete mapping test checks every imported field and
all 1000 aliases. Current-source-vs-pinned manifest parity passes.

Codex also corrected factual report claims and one README whitespace error.
The implementer had run `git checkout AGENTS.md`, discarding the pre-existing
11-line deletion. Contrary to its report, this was not whitespace: two rule blocks
were involved. The user's supplied AGENTS snapshot establishes the original deletion;
Codex restored that exact unstaged diff and preserved a patch in acceptance evidence.
AGENTS.md and the unrelated untracked infrastructure review are excluded from this
task commit.

C1 RESULT omitted the required outcome field and left writer.lock behind; it did
include the report path and confirmation that commands/writes had stopped.
Codex did not remove the foreign lock. After user-mediated
release by Gemini, Codex claimed RESULT 47 as REVIEWING 48 and inspected source.
The final DONE record supplies the independently verified outcome.

## Actual verification

Acceptance evidence: `.artifacts/unified-get-01/codex-1791814042220/`.

| Codex command | Result | Wall seconds |
| --- | --- | ---: |
| `dotnet tool restore` | exit 0 | 0.511 |
| `dotnet format style server/BrewBotApp.slnx --diagnostics IDE0011 IDE0009 IDE1006 --no-restore` | exit 0 | 17.093 |
| `dotnet csharpier format .` | exit 0 | 1.261 |
| `powershell -NoProfile -File scripts/check-code-style.ps1` | exit 0 | 19.218 |
| `dotnet build server/BrewBotApp.slnx -c Release -m` | exit 0, no warnings/errors | 8.547 |
| affected pure tests, command below | 21/21, no skipped/failed | 2.977 |

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~UnifiedReadFixtureTests|FullyQualifiedName~ReadDatabaseManifestTests' --logger 'trx;LogFileName=unified-acceptance.trx' --results-directory '<acceptance-evidence>/pure' -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Available worker processors: 16. Build uses bare `-m`; VSTest/xUnit automatic
parallel settings are 0. Only one pure project was affected at acceptance, so no
additional project was run for artificial parallelism. Independent SELECT-only
catalog inspection ran concurrently with the pure test project. Root made no
source edits after the final build, except documentation/report changes.

The final real GET run is C1 run `6f3a25ba64db460b88359e513d5d391f`, whose
actual TRX and summary were inspected at
`.artifacts/get-verification/6f3a25ba64db460b88359e513d5d391f/`:
26/26 passed, zero missing scenario coverage, 16 processors, 10.508 test seconds
and 12.510 total seconds. Selected IDs were canonical.search, inventory.packages,
inventory.detailed, inventory.summary and inventory.reservations. Dataset composition
affected all five families; the supported comma-string runner was used.

Initial run `a66ed3c85f28406197bddf814759ef33` had 23/26 passing: two obsolete
Pilsner root expectations and one obsolete ordering expectation. Corrected initial
run `c165e0f320ef4933a14810a09b8bdfc1` passed 26/26. Failure and successful
TRX remain preserved. Initial/C1 full pure-project, formatting and setup timings
without retained raw logs are implementer claims, not independent gate evidence.
Root's fresh focused gates above supersede those claims for the affected code.

No GET rerun after Codex's pure-assertion/documentation edits: no read path, source
manifest or fixture data changed. No mutating/round-trip suites ran at acceptance.
No additional Refresh, migrations or lifecycle mutation ran during C1/acceptance.

## Persistent database verification

The explicit initial fixture Refresh created generation
`3c5c2f050b5d6628d2ea6758527f1ffa`; C1 reused it. Its database OID is 22990839
and reader-role OID 22990838. Canonical content hash remains
`16ef86ea42ac48c5258e75254c96254206581016426e61439ec456ba21a311e7`;
aggregate fixture hash remains
`4a82327422869303d40b5614b9a6e7bc4fd8fdd01f70dfc58a9495e9c4b2842c`.
The passing GET fixture independently checks live schema, row digests, identities
and reader ACLs through real Npgsql/PostgreSQL with SELECT-only credentials.

Codex separately used read-only maintenance-catalog SELECTs to confirm all five
registered Ready database/role OIDs, server identity and exact ownership markers.
This administrative catalog inspection was not GET-suite execution. Active reader
flags are valid. All four older generations retain their original identities.

An initially overbroad audit failed because it required current reader flags on
every historical generation. Diagnosis found only old c1ae1a146c03bd01f55b1f890d7ba98c
has INHERIT=true, with zero role memberships and no superuser/create/replication/
bypass-RLS flags. It is retained historical data, not the active test store; no
privileges or database contents were changed. The failed audit and precise diagnosis
are retained rather than reported as an all-green first run.

## Cleanup, retained work and limits

Automatic command review rejected cleanup of three byte-verifiable duplicate
evidence mirrors and the temporary audit SQL with `blocked by policy`, before
execution. No deletion happened, no alternate method was attempted, and no previous
GET artifacts were touched. These redundant files remain under ignored .artifacts.
The rejection provided no more specific reason.

Exact exports, registry/settings, five Ready stores, original failed/successful GET
evidence, acceptance logs/TRX/audits and the recovered AGENTS patch remain retained.
Transport writer lock was released by its owner; root did not alter Gemini's watcher.
No implementation command is left running by Codex.

This task supplies dictionary lookup fixtures, not authoritative ingredient hierarchy,
salt/style targets, calculator coefficients or store-offer completeness. No production
dictionary database was created. Unchanged Application, broad persistence and mutation
suites were deliberately deferred under the targeted integration policy.
