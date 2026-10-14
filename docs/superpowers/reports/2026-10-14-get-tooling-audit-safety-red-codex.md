# AUDIT-GET-SAFETY-01 — independent RED

After accepted C commit `a1c2152f0d750d60a63217739cd95b8c6994962c`, Codex integrated two requirement
tests before implementation. Source guard and runner helper remain unchanged from their accepted
commits. Both GPT-6.1 Sol reviewers and C implementer were stopped before shared edits/builds.

```powershell
dotnet csharpier format server/tests/BrewBotApp.Infrastructure.Tests/Postgres/EquipmentEvidencePathSafetyTests.cs
dotnet build server/BrewBotApp.slnx -c Release --no-restore -m
dotnet test server/tests/BrewBotApp.Infrastructure.Tests/BrewBotApp.Infrastructure.Tests.csproj -c Release -f net10.0 --no-build --no-restore --filter 'FullyQualifiedName~EquipmentEvidencePathSafetyTests' --logger 'trx;LogFileName=evidence-path-red.trx' --results-directory .artifacts/get-tooling-audit/codex-red -- RunConfiguration.MaxCpuCount=0 xUnit.MaxParallelThreads=0
powershell -NoProfile -NonInteractive -File artifacts/reusable/check-get-log-redaction.ps1
```

Build exit0, 0 warnings/errors, reported6.37s (format/build host9.630s). CPU16.
Infrastructure exit1: **4 discovered, 3 expected rejection failures, 1 control pass, 0 skipped**;
host8.190s, test4s. Actual Windows junctions were created successfully in isolated synthetic paths;
each rejection test fails because `ValidateEvidenceDirectory` returns without an exception for
an ancestor junction, the evidence-target junction or a recovery preimages junction. Ordinary
fresh/existing paths pass without changing marker bytes. All links were removed before test-owned
directories were removed, without following them. Nothing outside owned ignored test artifacts
was created/read/deleted, and the external-within-owned-root target stayed empty.

PowerShell exit1: **13 cases, 9 expected redaction failures, 4 controls pass, 0 skipped**;
host2.711s. Quoted passwords with whitespace/semicolons/quote escapes, unterminated quotes,
case/spacing, quoted username and read connection setting expose a synthetic fragment. Simple
password, full admin/runtime setting redaction and benign diagnostics pass. Output gives case
names, not raw diagnostic or credential values. The parser extracts only the real helper AST;
the GET runner/build/test host and database are not invoked. A prior unchanged draft run reproduced
the same9/4 result; the durable integrated command above is the handoff RED evidence.

No compile/setup error or skipped test is counted as RED. No database connection, maintenance,
migration, seed, refresh, grants, create/drop, mutating/round-trip suite or actual env-file reading.
TRX is retained under `.artifacts/get-tooling-audit/codex-red/` while failures are unresolved.
Both tests removed their temporary files; no cleanup failures for their own resources.
Previously cleanup-rejected C/equipment resources remain untouched. All root writes/commands stopped
before the bounded Luna HIGH handoff. Frozen hashes are stored in ignored native exchange.
