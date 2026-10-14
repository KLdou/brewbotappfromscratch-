# AUDIT-GET-SAFETY-01 correction 1 — complete diagnostic redaction

Original [bounded objective](2026-10-14-get-tooling-audit-safety.md) remains authoritative.
Selected Luna/native HIGH, same session/task family; initial implementer and both reviewers stopped.
Evidence guard is accepted in source for pre-existing links; preserve it unchanged. No database or
integration work, schema/model/query/profile/identity change, commits or other-file implementation.

Both original GPT-6.1 Sol reviewers independently found remaining redaction defects despite the
original13 cases passing. Codex independently reproduced and added7 permanent cases, changing no
previous expectation. Actual `check-get-log-redaction.ps1`:20cases,6 behavioral failures,14 controls
pass,0 skipped,exit1. See [RED](../reports/2026-10-14-get-tooling-audit-safety-c1-red-codex.md).

Required correction in `artifacts/reusable/verify-get-queries.ps1` **Write-RedactedLog only**:

- Named READ/ADMIN/RUNTIME connection setting suppression must not lose open quoted-credential
  continuation state. Neither the first nor later physical lines may expose any credential fragment.
- After closing an inline quoted value or a continuation quote, validate the remaining boundary.
  End of value at end of input or a valid setting separator can preserve safe diagnostics. Malformed
  adjacent suffixes must be hidden conservatively, including username and password. Apply the same
  requirement to both scanner paths, not merely the first line.
- Keep current ordinary diagnostics and valid multi-field/multiline handling; the positive control
  asserts the safe `Database=synthetic` suffix remains visible. Preserve quote escapes and all other
  accepted cases. No fixture-answer special casing or frozen-test edits.

Allowed optional documentation edit: reusable README to describe the already required behavior.
Report `docs/superpowers/reports/2026-10-14-get-tooling-audit-safety-c1-luna.md` with exact gates/timings,
changed files, frozen/protected hashes, cleanup and stopped confirmation. Guard is now protected.
Frozen PowerShell hash amendment records added requirements coverage; root owns all tests.

Full original style pipeline and final bare-`-m` Release solution build after final edit. Run the
same194 Infrastructure guard/recovery cases, new20 redaction cases, existing18 pure selection cases.
No GET/integration/maintenance/configuration/database access; original policy exclusions continue.
After stopped result Codex repeats independent verification and requests focused rechecks, then
records cleanup (honoring earlier denied resources), focused commit/hash and DONE. No main/push.
