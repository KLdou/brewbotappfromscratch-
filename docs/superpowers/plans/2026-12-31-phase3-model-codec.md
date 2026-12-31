# P3-MODEL-CODEC — bounded decoding for a metered model adapter

Base d3e60e7. Roadmap §3, spec §§65–71. AGENTS/GEMINI + handoff, test-first, architecture,
csharp, verification and review/cleanup. Antigravity, feat/telegram-ai. No commits,
HTTP calls, secrets, registrations, package changes, activation or persistence.
Codex reserves .artifacts/p3-model-request.md for disjoint next-plan preparation.

## Boundary
- server/src/BrewBotApp.Infrastructure/Ai/ChatCompletion*.cs
- server/tests/BrewBotApp.Infrastructure.Tests/Ai/ChatCompletion*Tests.cs
- docs/superpowers/reports/2026-12-31-phase3-model-codec-antigravity.md

Support an optional Chat Completions v1 protocol, nonstreaming single response.
No provider dependency in Application. Reference: [wire contract](https://developers.openai.com/api/reference/resources/chat/subresources/completions/methods/create).
Use existing Communication/Turns model results; do not add a second tool binder.

## Contract
- [ ] Internal ChatCompletionResponseReader.ReadDiscoveryAsync and ReadStepAsync from
  caller-owned Stream and CancellationToken. Async partial reads, no Length/seek required,
  <=128 KiB UTF-8 plus one sentinel byte maximum read (including whitespace); depth <=32.
  Respect requested cancellation before/during reads and before return. Do not dispose
  caller stream. No logs. No provider content, IDs or inner exceptions in failure messages.
  No implicit retries. Reject invalid UTF-8, unpaired escapes, duplicate decoded property
  names (ordinal per object including nested unknown fields), trailing documents/commas,
  comments and invalid root. Parse known keys case-sensitively; tolerate additive metadata.
- [ ] Bad envelope, non-null error, unreadable stream or unknown/untrustworthy usage =>
  sanitized failure, never invent counts or estimates. Require usage.prompt_tokens positive,
  completion_tokens nonnegative (both Int32 JSON integers), total_tokens integer equal to
  their Int64 sum. Return Actual input/output unchanged even over budget. Application owns
  admission, settlement, limits, allowed domains and tools.
- [ ] For an intact envelope with trustworthy usage but unusable choice return a result
  with both payloads null and Usage intact: metered handler must settle before ModelFailed.
  Require exactly one choice, index 0, role assistant, no non-null refusal, audio or legacy
  function_call. No partial, filtered or ambiguous output. finish_reason stop accepts only
  nonblank string content unchanged with no calls (absent/null/empty array). tool_calls
  finish requires absent/null/empty content and exactly one function call, nonblank string
  id and function.name, function.arguments a nonblank string. No coerced values.
- [ ] Step returns proposal exactly as received, including decoded arguments string,
  not reserialized or executed. Unknown names and malformed inner arguments go unchanged
  to the existing fail-closed handler/binder. Discovery accepts only select_domain with
  arguments encoding precisely {"domain":"nonblank string"} (same strict parsing rules),
  no extra keys; return exact domain, never turn an invalid call into text.
- [ ] RED synthetic deterministic tests cover both paths, Unicode, refusal/invalid/mixed
  choices with valid usage, ambiguous metadata, escaped duplicate keys, invalid usage,
  overflow boundaries, bad bytes/surrogates, deep and oversized responses, exact limit,
  chunked nonseekable streams, sentinel bound, cancellation, I/O failure and redaction.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3modelcodec/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3modelcodec/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion'
- [ ] Report evidence including RED, commands, elapsed, CPU, TRX, limitations and tests_final.
  Retain evidence. Stop writes and commands before RESULT; scripted wait.

## Codex C1 — complete stream exception isolation; simplify the reader
- [ ] Same stopped base and allowlist, report docs/superpowers/reports/2026-12-31-phase3-model-codec-c1-antigravity.md.
  CanRead currently sits outside the catch, some stream failures escape the narrow filter
  and cancellation may propagate a provider-supplied exception with raw details.
  Add RED canaries: throwing CanRead, unexpected read exception e.g. FormatException,
  caller cancellation during read with a custom OperationCanceledException containing
  provider text. Both methods must sanitize failures (including inner exceptions);
  for requested cancellation throw from the caller token, never the stream exception.
  Keep null argument guard. Recheck cancellation after decoding discovery arguments.
- [ ] While here simplify the 1100+ line hand-written state machine: the payload is already
  fully bounded and buffered. Use JsonDocument on the bounded slice with strict options,
  one shared recursive validation pass (including decoded duplicate keys and validating
  strings everywhere) and small typed accessors/shape checks for known fields instead of
  per-object parser loops. Preserve tests/semantics including depth, negative zero, invalid
  UTF-8 and integer rules. Avoid extra copies of the whole response. No package changes.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3modelcodecc1/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3modelcodecc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion'
- [ ] Same reporting and stop protocol; retain all evidence.
