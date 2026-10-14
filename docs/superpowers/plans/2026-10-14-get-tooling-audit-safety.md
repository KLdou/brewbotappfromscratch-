# AUDIT-GET-SAFETY-01 — bounded two-day audit corrections

Prepared by Codex while Luna owns C1; no shared-source/test integration or build until stopped
handoff and acceptance/commit of PREP-PLAN-GET-01C. Implementer: selected Luna/native HIGH.
This is a separate task for previously committed tooling, not another equipment feature correction
or authorization to repeat database maintenance. User requested independent security/performance/
use-case review of all Oct13/14 code; the two stopped reviewers found these concrete defects.

## Required behavior

1. Equipment evidence stays physically inside its assigned repository-owned artifact path.
   Keep the existing lexical path, dedicated-directory and baseline exclusions. Reject an existing
   reparse point at the evidence target, any traversed ancestor between the trusted repository root
   and target, or anywhere in an existing evidence tree before traversing/reading it. Inspect child
   attributes before recursion so the guard never follows a junction/symlink to check its contents.
   This covers fresh-path ancestors and resumed recovery preimages. Ordinary fresh/existing evidence
   remains valid and validation performs no writes. The updater already invokes the evidence guard
   before configuration/DB access; preserve this order and all identity/login/recovery semantics.
   This is pre-existing-link rejection; do not claim immunity to an adversarial concurrent filesystem
   race or redesign the metadata protocol in this bounded task.
2. GET runner diagnostics fully redact password/username values, including single/double quotes,
   embedded whitespace/semicolons, doubled quote escapes and unterminated quoted diagnostics.
   Ambiguous credential syntax must redact conservatively rather than print a suffix. Preserve
   ordinary diagnostics. Keep all three named admin/runtime/read connection-setting lines redacted.
   Handle only synthetic inputs in tests; do not inspect real credentials or print raw failure logs.

Sources: [security F3](../reports/2026-10-14-two-day-code-review-gpt61-security.md),
[performance R3](../reports/2026-10-14-two-day-code-review-gpt61-performance.md), repository ownership/
secret rules, equipment fixture maintenance policy and targeted integration policy.

## Ownership and exclusions

Luna implementation edits limited to:

- `server/tests/BrewBotApp.TestSupport/Postgres/Reads/EquipmentFixtureUpdateGuard.cs` (evidence path
  guard and private helper only; retain all other accepted behavior).
- `artifacts/reusable/verify-get-queries.ps1` (`Write-RedactedLog` only).
- `artifacts/reusable/README.md` (document synthetic redaction guard purpose/usage/prerequisites).
- `docs/superpowers/reports/2026-10-14-get-tooling-audit-safety-luna.md` (full stopped result).

Codex writes/freeze-tests `EquipmentEvidencePathSafetyTests.cs` in Infrastructure/Postgres and
`artifacts/reusable/check-get-log-redaction.ps1`. Filesystem tests create isolated owned junctions
or platform directory symlinks entirely under ignored artifacts, never redirect to user resources,
and remove links before cleaning owned directories. Setup failures/skips are not behavioral RED.
The PowerShell test extracts the actual helper AST without executing the GET runner/build/database.

Do not change Application/persistence queries, DTOs/tool cards, fixture/profile hashes or source
closures, baseline/predecessor manifests, actual env/registry/evidence, schemas/migrations/dependencies,
metadata/update protocols or any other tests. No database maintenance/read/admin connection,
refresh/migration/seed/create/drop/grants, mutating/round-trip suite, global pool clear or deletion of
existing databases/artifacts. Preserve user changes and earlier cleanup-rejected resources.

## RED and gates

Draft PowerShell proof: 13 discovered synthetic cases, 9 expected behavior failures / 4 controls,
0 skipped, exit1. Not final integrated RED until re-run unchanged as the frozen durable test.
Filesystem draft is not RED until integrated and compiled after the previous stopped accepted task.
Codex records exact actual failures before assignment; expected3 rejection failures +1 control.

Integrated RED now verified after C commit `a1c2152f0d750d60a63217739cd95b8c6994962c`: Release0W0E,
4 filesystem tests/3 behavioral failures/1 control/0 skipped,13 PowerShell cases/9 failures/4 controls.
See [actual commands/evidence](../reports/2026-10-14-get-tooling-audit-safety-red-codex.md).

Run restore/style/CSharpier/check-style then final Release solution build bare `-m` after edits.
Run Infrastructure filter `FullyQualifiedName~EquipmentEvidencePathSafetyTests|FullyQualifiedName~EquipmentFixture|FullyQualifiedName~ReadRegistryPathTests` with Release/net10.0/no-build/no-restore,
VSTest/xUnit0. Run the new PowerShell redaction test and existing pure selection guard; record
counts/exits/CPU/elapsed. No database read path changed: **no integration suites** in this task.

After stopped result, Codex independently reviews/demonstrates the behavior and obtains focused
checks by the original reviewers. Clean only verified task-owned resources; report retained items
and failures. Focused Conventional Commit and native exchange hash before the next assignment.
No main merge/push. No next BrewPlan query implementation is authorized by this audit correction.
