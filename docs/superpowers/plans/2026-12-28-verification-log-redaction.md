# P2-LOG-REDACTION-18 — safe output of verification logs

Antigravity/file on primary feat/application 8a54c63. Codex owns acceptance, register and
commit. AGENTS and applicable handoff, test-first, verification and review rules. Only
PowerShell. No DB, actual runners, real logs, environment credentials, builds, staging,
commits or other findings. Only synthetic data; never print secrets or payload on failure.

## Validate independently
ExternalReview/brewbotapp_code_review.md:161 MAJOR-18, dated 2026-12-12 (no pinned SHA;
check history and HEAD). Compare both named runners with verify-get-queries.ps1.
Behavioral RED before production via synthetic fixtures against actual log functions,
not merely missing helper. If disproved report evidence rather than changing behavior.

## Contract
- Extract current stateful GET Write-RedactedLog into scripts/VerificationLogRedaction.ps1
  and dot-source in all three runners relative to script/repo paths. Preserve invocation
  behavior and stream, harmless diagnostics, missing-file handling, encoding and Windows
  PowerShell 5.1. Do not change runner gates, raw file handling, DB logic or arguments.
- Check mixed-case Password/Username, spaces, semicolons, doubled quotes, single/double
  quoted and multiline credentials, multiple fields, BREWBOT_TEST_ADMIN/RUNTIME/READ_CONNECTION
  with colon/equal, wrapped values and safe following lines. Avoid copying real secrets.
- Extend current synthetic test with all existing assertions and actual runner wiring
  coverage (AST loading only helper definitions or safe dot-source, no top-level runner
  execution). Fail if a runner omits or shadows helper. Do not weaken GET redaction.
  Document boundaries including raw artifacts.

## Allowed changes
- scripts/VerificationLogRedaction.ps1 and scripts/verify-persistence.ps1
- artifacts/reusable/verify-inventory-queries.ps1 and artifacts/reusable/verify-get-queries.ps1
- artifacts/reusable/check-get-log-redaction.ps1
- docs/superpowers/reports/2026-12-28-verification-log-redaction-antigravity.md with validation,
  commands, timings, counts, files, cleanup and limitations.

## Proportionate PowerShell gates only (no dotnet)
    powershell -NoProfile -NonInteractive -File artifacts/reusable/check-get-log-redaction.ps1
RED and final; repeat final via pwsh if installed. Parse all changed scripts with PS parser
and run git diff --check. Save sanitized evidence under .artifacts/log18. Stop commands and writes.
Publish RESULT including result.report_path equal to top-level absolute report_path, lowercase
completed, message, Boolean tests_final and commands_stopped. Remove own lock; scripted wait.
