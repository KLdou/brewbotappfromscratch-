# PREP-PLAN-GET-01C — actual RED before native implementation

2026-10-14, Codex; primary feat/application `eb1a1f9c68ffd071a2fdc9b4c47d88c12fe9219d`.
Session31577e17-e018-4467-8223-3612192a31a8, selected Luna/native/gpt-6-luna/high.
Original requirements, accepted UI/query boundaries, core/composition facts, current read role,
existing preflight/settings/publication and fingerprint behavior were studied before tests.

Frozen tests protect exact closed selection/no input echo, snapshot/source pairing, full18-table
expectations, legacy six-key configuration, candidate key/duplicates/override, failed-publication
preservation, constructor mismatch before connection opening, cancellation/null validation, framed
ordinal fingerprint inputs and pure generator protection. Real Npgsql provider translation checks
all19/19/31/20/17 scalar SELECT columns and untracked/no-navigation shape. Additional actual GET
case uses only the persistent reader role to prove refusal of the other closed profile.

Compile-only scaffolds provide interface/signature shapes, fixed unimplemented profile/empty hashes,
ID-only queries and ignored optional selector parameters. They implement none of the intended
selection/full-field verification. Existing baseline verification still executes its original path.
No placeholder is accepted or committed as complete functionality.

After selected CSharpier formatting:

```powershell
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~ReadFixtureProfileTests|FullyQualifiedName~BrewPlanFixtureProjectionTests' --logger 'trx;LogFileName=profiles-red.trx' --results-directory <owned-proof> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Build exit0,0warnings/0errors. Tests45discovered,41expected behavioral failures,4controls pass,0skip,
exit1; host build+test25.256s,CPU16. Failures include wrong profileId, omitted SQL scalar fields,
missing input/tuple/cancellation guards, wrong18-table expectations and generator returning16tables.
Pure CLI setup succeeds and exits0 before its expected18-table assertion fails; this is not an
absent runtimeconfig or broken process/setup claim.

The GET case was made robust for a later explicit profile switch: it selects the other closed
profile relative to the active configuration rather than permanently assuming the baseline.
After recompiling its final form successfully:

```powershell
dotnet test server/tests/BrewBotApp.Get.IntegrationTests/BrewBotApp.Get.IntegrationTests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'GetScenario=fixture.profile' --logger 'trx;LogFileName=profile-get-red.trx' --results-directory <owned-proof> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Actual persistent Npgsql/PostgreSQL preflight completed on the original reader path, then1discovered
case failed the expected exception assertion (actual null): optional profile choice was ignored.
Exit1,0skip. This is genuine behavioral RED, not a stale/missing configuration or database fallback.
Current16-table database/env/schema/source manifest/facts remain unchanged; no write/admin path ran.

Evidence: ignored `.artifacts/read-fixture-profiles/codex-red-2a8f91f6b3a24032ab72fab4feb611bf/`;
frozen/protected hashes and timings in ignored exchange. Source fingerprints and static candidate
manifest still need implementation/generation; candidate full live materialization remains deferred
until separately authorized maintenance. No schema/GET refresh/grants/migrations/seed/create/drop or
mutating/round-trip suite. Codex hands off one task only; two requested GPT-6.1-sol reviews follow
stopped implementation and fresh gates, covering code added2026-10-13/14 in Europe/Minsk.
