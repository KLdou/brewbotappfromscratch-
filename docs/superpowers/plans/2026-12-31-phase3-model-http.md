# P3-MODEL-HTTP — explicit single-attempt Chat Completions adapter

Base d340122. Roadmap §3, spec §§66/71. AGENTS/GEMINI + handoff, test-first, architecture,
csharp, verification and review/cleanup. Antigravity, feat/telegram-ai. Offline only.
No commits, credentials, network calls (even for tests), package changes, bot or host
activation. Codex reserves .artifacts/p3-model-host.md. [REST contract](https://developers.openai.com/api/reference/resources/chat/subresources/completions/methods/create).

## Boundary
- New server/src/BrewBotApp.Infrastructure/Ai/ChatCompletion*.cs, reuse existing codecs.
- New server/tests/BrewBotApp.Infrastructure.Tests/Ai/ChatCompletionHttp*Tests.cs
- docs/superpowers/reports/2026-12-31-phase3-model-http-antigravity.md

## Contract
- [ ] Implement both existing Application model ports via one internal stateless long-lived
  disposable ChatCompletionHttpModel with thread-safe single owned HttpMessageInvoker.
  Separate invocations may overlap; use new HttpRequestMessage + request-scoped headers
  each time. Fixed absolute https://api.openai.com/v1/chat/completions POST, HTTP/1.1
  exact, Authorization Bearer, Accept and Content-Type application/json, UTF-8 bytes
  via the reviewed writer. No extra request context. No explicit retry or fallback.
  Production SocketsHttpHandler: no redirects, proxy, cookies, credentials, decompression
  or tracing headers; bounded headers and finite pooled connection lifetime. No URI
  overrides or arbitrary HttpClient registrations. Internal fake handler/time seam.
- [ ] One deadline for send, headers and bounded body (linked with caller via injected
  TimeProvider); propagate only requested cancellation with caller token. Never accept
  late success even when handler ignores cancellation. Require HTTP 200 JSON, UTF-8 if
  charset present, no content encoding or declared size above reader limit. Read via
  response stream and existing reader, no prebuffering, dispose resources on all paths.
  Unknown usage after attempted send (including bad status, transport/read failures,
  deadline or provider cancellation) => fixed sanitized exception, no inner exception,
  request/response, logging or secrets. Known usage on unusable choice stays intact.
  Confirmed ChatCompletionRequestException rejection before any send (e.g. small grant): return both payloads
  null and Actual(0,0) for settlement with ModelFailed, not an outstanding reservation.
  Never return zero for an attempted HTTP request. No dispatch or tool execution.
- [ ] Explicit opt-in public IServiceCollection extension AddChatCompletionModels(string
  apiKey, string model, int maxCompletionTokens, TimeSpan timeout) in Infrastructure.Ai,
  no config/environment reads or hosted services. Eager validation before mutation:
  nonempty ASCII bearer key restricted to safe token characters (no whitespace/control
  or embedded header syntax, <=512), model ASCII identifier [A-Za-z0-9._:-] length 1..128,
  positive cap and timeout <=60s. Reject unkeyed conflicts for either port or adapter.
  Register both ports singleton aliases to same lazy model, idempotent disposal. Do not
  capture scoped dependencies. Redact all errors and ToString. No activation by default.
- [ ] RED deterministic tests fake handler/canned streams only. Both modes, wire request,
  real discovery then step, valid/unknown usage, tiny grant zero with no request, malformed
  responses/status, bounded reads, disposal, caller cancellation and virtual timeout incl
  body, no retry, concurrency isolation, canary redaction, DI invalid/conflict/no partial
  mutations, production handler policy and opt-in graph with Telegram ordinary runtime,
  ValidateScopes/ValidateOnBuild, no live I/O. Document local preflight vs unknown usage.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3modelhttp/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletionHttp' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3modelhttp/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion'
- [ ] Report commands, RED, elapsed, CPU, TRX, limitations and tests_final. Retain evidence,
  stop commands and writes before RESULT; scripted wait.

## Codex C1 — pending stream acquisition and ambiguous charset
- [ ] Same base; only ChatCompletionHttpModel.cs and ChatCompletionHttpModelTests.cs,
  docs/superpowers/reports/2026-12-31-phase3-model-http-c1-antigravity.md.
- [ ] Line 231: when cancellation wins while ReadAsStreamAsync is still pending, the
  response is disposed while the stream task has not completed; the later stream is
  not disposed by this path. Test with custom HttpContent returning deferred Task<Stream>
  ignoring cancellation and completing AFTER the timed-out call has failed. Verify
  prompt timeout/caller cancellation, late stream disposal, no read/retry and preserve
  successful path disposal (response owns normal stream). Observe any late faults.
- [ ] Check all Content-Type charset parameters, not just first match via .CharSet.
  Reject duplicate/conflicting or valueless charset before reading body, preserve
  optional single quoted/unquoted UTF-8. Add RED cases. No live calls.
- [ ] ./scripts/run-task-gates.ps1 -Phase baseline -OutDir .artifacts/p3modelhttpc1/red -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletionHttp' -SkipFull
- [ ] ./scripts/run-task-gates.ps1 -Phase final -OutDir .artifacts/p3modelhttpc1/final -FocusedProject infra -FocusedFilter 'FullyQualifiedName~ChatCompletion'
- [ ] Same reporting and stop requirements; retain evidence.
