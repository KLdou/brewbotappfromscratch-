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
- **Slash commands only:** Supported slash commands are processed; ordinary private text updates
  are queued in the Telegram inbox but have no AI consumer wired yet.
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

Missing, blank, disabled, or invalid configuration exits with a nonzero code and writes only a
constant sanitized diagnostic line to `stderr`.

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
