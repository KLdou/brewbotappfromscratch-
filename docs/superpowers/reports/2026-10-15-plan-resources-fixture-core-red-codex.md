# PREP-PLAN-RESOURCES-01A â€” independent behavioral RED

2026-10-15, feat/application primary checkout, baseline9f3bc1ed79b1e45d3f1a02a6af163b159fce8113.
Same continuous working session31577e17-e018-4467-8223-3612192a31a8 explicitly resumed by user;
executor remains Luna gpt-6-luna High. Prior APP-PLAN-GET-01-C1 is accepted/DONE, not redispatched.

The separate resources design and fixture-core plan specify28additional disconnected rows,
exact identifiers/values, owner/revision/FK contexts, known versus unknown fields, full scalar
codec and new-row-only manifests. Codex derived tests from these reviewed facts and the accepted
physical column dictionary. Existing factories/profile/schema/manifests/settings stay untouched.
The only implementation scaffolds are empty factories/encoders and fixed identifier constants;
no intended resource fixture behavior was implemented before RED.

Root studied the original requirements/UI/access decisions and current models/checks/unique keys.
SELECT-only live inspection proved that four relevant tables exist but the existing reader lacks
SELECT on all four. Exact counts remain unknown. Source/water-profile fixture facts are planned
separately; no hidden admin inventory or schema/fixture write was performed. Inspection evidence
and setup limitations are recorded in the resources design; it is not an integration suite.

Tests cover exact case values/context, fresh mutable rows, uniqueness/FK consistency, all physical
scalar names/order, every scalar mutation and nullable distinction, culture/length-delimited text,
null arguments, manifest ordering/counts/independent SHA and unchanged accepted-profile controls.
The accepted31-field ingredient codec is reused rather than reimplemented. EF metadata tests are
pure design-model checks, not claimed live PostgreSQL catalog/constraint insertion evidence.

Final preparation commands: `dotnet tool restore`; `dotnet format style server/BrewBotApp.slnx
--diagnostics IDE0011 IDE0009 IDE1006 --no-restore`; `dotnet csharpier format .`;
`scripts/check-code-style.ps1`; `dotnet build server/BrewBotApp.slnx -c Release --no-restore -m`.
All exited0; formatter/style checked463files; solution build0warnings/0errors,3.65secondsMSBuild;
combined final format/style/build43.329seconds wall time. Host logical CPUs16.

Actual frozen RED:

```powershell
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release --framework net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewPlanResourcesFixtureCoreTests' --logger 'trx;LogFileName=resource-core-frozen-red.trx' --results-directory .artifacts/plan-resources-core-red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Exit1, **225total /167expected behavioral failures /58controls passed /0skipped**,8.109seconds
wall time. All167failures are assertions:124NotEqual,21Single,8EqualStrings,5NotEmpty,
5EqualValues and4Throws. Zero non-assertion/setup failures. No zero-discovery or broken
configuration is counted as RED. Tests use Release/net10.0, CPU/xUnit0, collection locks retained.

An earlier preparation run had5EF metadata setup errors because runtime models omit column-order
annotations. Codex resolved EF in Context7, queried `/dotnet/entityframework.docs` for
IDesignTimeModel, confirmed the existing repository ModelContractTests pattern and changed only
the metadata access to context.GetService<IDesignTimeModel>().Model. No expectation or column
list was weakened; the final run above has all5schema-order controls passing. That earlier run
is not frozen RED evidence. Main docs corpus is not patch-specific; compilation and actual
pinned EF10.0.12 execution verified the supported API without connecting to PostgreSQL.

No GET/mutating/round-trip suite selected: only a disconnected fixture core changes, no active
database read path, profile or schema. Full live insert/constraints/projection/ACL proof remains
future separately planned verification. Raw RED/build/inspection evidence stays ignored until
independent acceptance; old cleanup-rejected resources are excluded. No RED scaffold commit,
push or merge. Root freezes tests/IDs before one bounded implementation handoff, then independently
reviews requirements/diff and gates before committing and automatically starting the next agreed
step. Database maintenance remains a separate concrete approval boundary.

## C1 — corrected stage contract, independently confirmed RED

GPT-6.1 Sol independent review found a Codex specification/test error: Ingredient3.Stage=Sparge
violates the accepted ingredient CHECK (Sparge remains the linked water-group Kind). Codex
corrected the expected stage to WaterTreatment and added a separate permitted-stage regression.
The original 458/458 GREEN therefore was insufficient for acceptance; this correction follows
schema authority rather than weakening an assertion to match implementation.

After full formatting/style gates, final Release solution build `--no-restore -m` passed0W0E
(2.23sMSBuild;40.616scombinedwall). Same resource-core RED command, Release/net10.0,
`--no-build --no-restore`, CPU/xUnit0, yielded226total:2expected behavioral failures,
224pass,0skip,exit1,7.422seconds wall on16logicalCPUs. Failures: exact I3 Stage expected
WaterTreatment/actualSparge, and closed-stage admissibility rejecting Sparge. No setup/compile
failures and no DB access. Raw evidence `.artifacts/plan-resources-core-c1-red/` retained until
acceptance. C1 assignment: `2026-10-15-plan-resources-fixture-core-c1.md`.
