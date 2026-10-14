# AUDIT-GET-SAFETY-01 correction 1 — actual redaction RED

Initial Luna result was stopped. Both independent reviewers rechecked source and reported two
remaining redaction paths: named connection-line masking loses open-quote state; quoted-value
closure prints an ambiguous adjacent suffix. Evidence guard source correction is accepted.

Codex first ran an ignored pure AST-helper probe:5 cases/4fail/1control,exit1,host2.615s. Then after
both reviewers stopped, added7 permanent cases to its frozen PowerShell guard without altering
any original expectation. They cover named READ/ADMIN/RUNTIME multiline credentials; malformed
password/username suffixes; malformed closing continuation suffix; valid multiline/two-field
control retaining a safe Database diagnostic. Tests independently require no synthetic credential
fragment and no loss of ordinary diagnostic behavior.

Exact command: `powershell -NoProfile -NonInteractive -File artifacts/reusable/check-get-log-redaction.ps1`.
Actual result: **20 cases,6 expected behavior failures,14 pass,0 skipped,exit1**, host2.753s,CPU16.
Failures are observable leaked synthetic fragments; no parser/setup error, DB configuration or
missing test is counted as RED. Output prints case labels only. Guard test hash amendment is recorded
in native exchange before handoff. Initial194 Infrastructure tests already passed per implementer;
this pure script regression does not require an additional compilation merely to establish RED.

No source implementation edit, shared build, raw credential log or actual environment read,
database/integration/maintenance/mutating/round-trip execution. Probe settings/log cleaned themselves;
its ignored script is retained while failures are unresolved. Root commands/writes stopped before
Luna correction. Earlier cleanup-rejected C/equipment artifacts remain untouched.

## Codex acceptance amendment — credentials preceding a named setting

The stopped final security recheck identified a new early-return regression: an unprocessed prefix
before a named setting could contain another Password/Username value. Codex added3 permanent cases
after both reviewers stopped, without changing any prior expectation. Actual same PowerShell guard
returned exit1: **23cases/3 behavioral failures/20 controls/0 skipped**, host2.750s,CPU16. Prefix
password, prefix username and both preceding a runtime setting exposed synthetic fragments.

Codex made the permitted one-line trivial fix: the named-setting branch prints the matched public
setting key plus `[REDACTED]`, omitting the unprocessed prefix. Existing quote state/continuation
logic is unchanged. The frozen hash amendment records added coverage; no implementation task was
silently expanded. Final independent style/build/194 Infrastructure/23 redaction/18 selection gates
and focused reviewer confirmation follow this final edit.

An additional independent boundary case puts a named-setting token inside an already open quoted
multiline credential. After the prefix-output fix, actual guard RED was **24cases/1 failure/23
controls/0 skipped**, exit1,host2.745s. Computing quote state from only the substring after that token
lost the prefix's opening quote. Codex's second trivial line change derives continuation state from
the whole suppressed line. Together the two line changes omit secret prefixes and preserve their
open-quote state. Earlier expectations remain unchanged; final permanent redaction count is24.
