# Local Telegram Host (`BrewBotApp.Api`)

Local-only, explicit opt-in ASP.NET Core executable for receiving authenticated Telegram private
text webhook updates and running sequential bounded dispatch passes.

> **Status:** Development host only — not production-ready. Do not activate against a live bot,
> public listener, or real database during local development verification.

## Current Scope

- Binds strictly to IPv4 loopback (`127.0.0.1:<port>`) in the `Production` host environment.
- Ignores inherited host configuration (`appsettings*.json`, `ASPNETCORE_URLS`, `Kestrel:*`,
  `ASPNETCORE_ENVIRONMENT`, `DOTNET_ENVIRONMENT`, and command-line flags).
- Disables logging providers, console lifetime status messages, developer exception pages, and the
  HTTP `Server` header.
- Exposes `POST /telegram/webhook` only (empty HTTP responses: `204` stored/ignored, `403` invalid,
  missing, or duplicate `X-Telegram-Bot-Api-Secret-Token` header, `413` body above 1 MiB, `503`
  runtime/storage failure or unknown outcome).
- Runs one sequential background dispatch worker (`1s` delay after `Healthy`, `5s` delay after
  `Degraded`, `Busy`, unknown outcome, or exception).
- **Default slash commands only:** Supported slash commands are processed; ordinary private text
  updates remain queued in the Telegram inbox unless the metered read-only model lane is explicitly
  opted in via `BREWBOT_TELEGRAM_AI_ENABLED=true`.
- **Optional read-only AI worker:** When opted in, a second independent sequential background
  worker (`1s` healthy / `5s` backoff) processes stored ordinary private text updates using the
  configured Chat Completions model and token budgets. No new HTTP endpoint is added.
- Runs no database migrations, seeding, or webhook registration.

## Environment Variables (Names Only)

Configure via process environment variables only (never pass secrets on the command line or commit
them to Git):

| Variable | Required | Description |
| --- | --- | --- |
| `BREWBOT_TELEGRAM_ENABLED` | Yes | Must be exact value `true` to opt in. Any other value fails closed with a nonzero exit code. |
| `BREWBOT_TELEGRAM_BOT_TOKEN` | Yes | Telegram bot token (`<positive-bot-id>:<ascii-secret>`). |
| `BREWBOT_TELEGRAM_WEBHOOK_SECRET` | Yes | Expected `X-Telegram-Bot-Api-Secret-Token` value (1..256 ASCII `[A-Za-z0-9_-]`). |
| `BREWBOT_RUNTIME_CONNECTION_STRING` | Yes | PostgreSQL runtime-account key/value connection string (never test or provisioner credentials). Syntax is validated locally without probing the database. |
| `BREWBOT_TELEGRAM_PORT` | No | IPv4 loopback TCP port (`1..65535`). Defaults to `5081` when unset. Blank or invalid values fail closed. |
| `BREWBOT_TELEGRAM_AI_ENABLED` | No | Absent or literal `false` keeps AI disabled without reading provider secrets or budgets. Exact `true` opts in to the read-only ordinary text lane; any other value fails closed. |
| `BREWBOT_OPENAI_API_KEY` | When AI enabled | Nonblank OpenAI bearer key at parse time; exact token syntax is validated during host registration before app start. |
| `BREWBOT_OPENAI_MODEL` | When AI enabled | Nonblank model identifier at parse time; exact identifier syntax is validated during host registration before app start. |
| `BREWBOT_TELEGRAM_AI_TURN_TOKENS` | When AI enabled | Per-turn token budget (positive invariant ASCII decimal `Int32`, no whitespace, sign, or leading zero). |
| `BREWBOT_TELEGRAM_AI_DAILY_TOKENS` | When AI enabled | Daily token limit (positive invariant ASCII decimal `Int32`, no whitespace, sign, or leading zero). |

Missing, blank, disabled, or invalid configuration exits with a nonzero code and writes only a
constant sanitized diagnostic line to `stderr`. Configuration diagnostics and `ToString()` outputs
(including nested AI settings) redact supplied values.

## Opt-In Read-Only AI Lane

When `BREWBOT_TELEGRAM_AI_ENABLED=true`, the host composes the existing Chat Completions HTTP model
adapter (`15s` request timeout, `1024` max completion tokens per step) and the metered ordinary
private text runtime (`5` max model steps, `3` max tool calls, configured turn and daily token
budgets) using the single bot key, actor context, and registered `TimeProvider`. No mutations,
migrations, provisioning, live queries, or external HTTP calls occur during host build.

- **Required model capabilities:** Non-streaming Chat Completions v1 API
  (`https://api.openai.com/v1/chat/completions`, fixed endpoint with no configurable base URL), JSON
  responses with `usage` (`prompt_tokens`, `completion_tokens`, `total_tokens`),
  `max_completion_tokens`, `store: false`, `n: 1`, function calling with `tool_choice: "auto"` and
  `parallel_tool_calls: false`, JSON Schema tool parameters, and assistant/tool observation replay.
- **Quotas, preflight, and unknown usage:** Turn and daily token limits are enforced through
  `IAiQuotaReservationStore`. Before each HTTP send, the request writer applies a conservative local
  byte/overhead preflight estimate against the remaining token budget; confirmed local preflight
  rejection settles zero tokens as failed. If usage cannot be determined after an attempted HTTP
  send, the adapter fails closed with a fixed sanitized error (no inner exception) instead of
  retrying blindly.
- **Current limitations:** Read-only ordinary private text lane only; single-attempt HTTP calls;
  no new endpoints; development-only host with no production logging or operational telemetry.
- **Privacy implications:** Enabling `BREWBOT_TELEGRAM_AI_ENABLED=true` also processes **previously
  queued** ordinary private text updates already stored in the Telegram inbox. User message text and
  selected domain data may be transmitted to the external OpenAI API. **Do not enable on real user
  data or live services;** there is no recommendation to activate this lane against real data.

## Running Locally

```powershell
# Set the required environment variables in the current shell before running (do not use real
# tokens or production credentials during offline development).
dotnet run --project server/src/BrewBotApp.Api/BrewBotApp.Api.csproj --configuration Release --no-launch-profile
```

## Reverse Proxy and Webhook Prerequisites

Because `BrewBotApp.Api` intentionally binds only to `127.0.0.1` over HTTP:

1. **TLS termination proxy:** Telegram webhooks require HTTPS. A separate TLS-terminating reverse
   proxy must forward only `POST /telegram/webhook` (including the exact
   `X-Telegram-Bot-Api-Secret-Token` header) to `http://127.0.0.1:<port>/telegram/webhook`.
2. **Matching secret token:** The `secret_token` registered with Telegram `setWebhook` must match
   `BREWBOT_TELEGRAM_WEBHOOK_SECRET`. Duplicate or missing headers are rejected with `403`.
3. **Permitted updates:** Configure `allowed_updates` to `["message"]` when registering a webhook
   externally. Do not register or activate a real webhook as part of offline development tasks.

## References

- Telegram Bot API `setWebhook`: https://core.telegram.org/bots/api#setwebhook
- ASP.NET Core 10.0 Kestrel endpoints:
  https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/endpoints?view=aspnetcore-10.0
- ASP.NET Core 10.0 background services:
  https://learn.microsoft.com/en-us/aspnet/core/fundamentals/host/hosted-services?view=aspnetcore-10.0
