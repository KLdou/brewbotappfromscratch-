# PREP-PLAN-GET-01B — actual RED

2026-10-14, Codex, primary feat/application HEAD `e16beb2cb63253ef2f74638bb87e749a0912d21a`.
Session `31577e17-e018-4467-8223-3612192a31a8`; selected executor Luna/native/high.
Accepted fixture core A was independently verified and committed before shared test preparation.

Tests derive from the composition plan: combined10/12/16/10/5 facts, exact saved scalar data/IDs,
fresh rows, unchanged13 other table hashes, full encoding of old and new rows, unique sorted18-table
records and stable lowercase newline SHA256. Trusted encoders/factories come from independently
accepted A and existing base; this step tests their composition rather than copying its implementation.

Minimal compile-only `BrewPlanFixtureProfileData` returns empty lists for all six methods, implements
none of the required functionality and is not accepted for commit in RED.

Commands:

```powershell
dotnet csharpier format server/tests/BrewBotApp.Infrastructure.Tests/Postgres/BrewPlanFixtureProfileDataTests.cs server/tests/BrewBotApp.TestSupport/Fixtures/Reads/BrewPlanFixtureProfileData.cs
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~BrewPlanFixtureProfileDataTests' --logger 'trx;LogFileName=composition-red.trx' --results-directory <owned-red-proof> -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
```

Build exit0, no errors/warnings. Test exit1:17 discovered,17 expected behavioral failures,0pass/0skip;
empty counts/rows/table records violate the contract. Successful setup/compilation, actual assertions,
no missing configuration or zero-discovery claim. Host build+test13.252s, actual logical processors16.
Proof: ignored `.artifacts/brew-plan-fixture-composition/codex-red-9bcdd6a15c9645bdb9f1cd1ba50af951/`.
Frozen test/protected-file hashes are recorded in ignored exchange before native handoff.

No database connection, GET/mutating/round-trip integration, active profile, manifest, source fingerprint,
env or schema mutation. User files remain preserved. RED is intermediate; focus commit awaits real
implementation, independent source/requirement review, final gates and cleanup.
