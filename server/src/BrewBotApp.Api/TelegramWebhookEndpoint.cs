using BrewBotApp.Infrastructure.Telegram;

namespace BrewBotApp.Api;

internal static class TelegramWebhookEndpoint
{
    internal const string Path = "/telegram/webhook";
    internal const string SecretTokenHeaderName = "X-Telegram-Bot-Api-Secret-Token";

    internal static async Task HandleAsync(HttpContext context, ITelegramRuntime runtime)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(runtime);

        string? secretTokenHeader = null;
        if (
            context.Request.Headers.TryGetValue(
                TelegramWebhookEndpoint.SecretTokenHeaderName,
                out var headerValues
            )
            && headerValues.Count == 1
        )
        {
            secretTokenHeader = headerValues[0];
        }

        try
        {
            var outcome = await runtime
                .ReceiveAsync(secretTokenHeader, context.Request.Body, context.RequestAborted)
                .ConfigureAwait(false);

            context.Response.StatusCode = outcome switch
            {
                TelegramRuntimeReceiveOutcome.Stored => StatusCodes.Status204NoContent,
                TelegramRuntimeReceiveOutcome.Ignored => StatusCodes.Status204NoContent,
                TelegramRuntimeReceiveOutcome.Forbidden => StatusCodes.Status403Forbidden,
                TelegramRuntimeReceiveOutcome.TooLarge => StatusCodes.Status413PayloadTooLarge,
                _ => StatusCodes.Status503ServiceUnavailable,
            };
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            }
        }
    }
}
