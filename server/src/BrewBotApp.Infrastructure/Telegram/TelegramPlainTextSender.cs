using System.Net;
using System.Net.Http.Headers;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Single-attempt outbound plain-text Telegram HTTP sender bound to one bot identity.
/// Use one dedicated long-lived instance per bot. Hosts must also disable sensitive HTTP
/// tracing middleware, request logging, and diagnostic listeners that could capture URIs.
/// </summary>
internal sealed class TelegramPlainTextSender : ITelegramPlainTextSender, IDisposable
{
    private static readonly TimeSpan maxTimeout = TimeSpan.FromMinutes(5);
    private static readonly TelegramPlainTextSendResult ambiguousResult = new(
        TelegramPlainTextSendStatus.Ambiguous,
        null
    );

    private readonly string botKey;
    private readonly Uri sendMessageUri;
    private readonly TimeSpan timeout;
    private readonly HttpMessageInvoker invoker;
    private readonly TimeProvider timeProvider;
    private int disposed;

    internal TelegramPlainTextSender(
        string botKey,
        string botToken,
        TimeSpan timeout,
        HttpMessageHandler handler,
        TimeProvider? timeProvider = null
    )
    {
        TelegramPlainTextSender.ValidateConfiguration(botKey, botToken, timeout);
        ArgumentNullException.ThrowIfNull(handler);

        this.botKey = botKey;
        this.sendMessageUri = new Uri(
            $"https://api.telegram.org/bot{botToken}/sendMessage",
            UriKind.Absolute
        );
        this.timeout = timeout;
        this.invoker = new HttpMessageInvoker(handler, disposeHandler: true);
        this.timeProvider = timeProvider ?? TimeProvider.System;
    }

    public static TelegramPlainTextSender Create(string botKey, string botToken, TimeSpan timeout)
    {
        TelegramPlainTextSender.ValidateConfiguration(botKey, botToken, timeout);
        return new TelegramPlainTextSender(
            botKey,
            botToken,
            timeout,
            TelegramPlainTextSender.CreateSocketsHttpHandler()
        );
    }

    internal static SocketsHttpHandler CreateSocketsHttpHandler() =>
        new()
        {
            AllowAutoRedirect = false,
            UseCookies = false,
            Credentials = null,
            DefaultProxyCredentials = null,
            PreAuthenticate = false,
            AutomaticDecompression = DecompressionMethods.None,
        };

    public async Task<TelegramPlainTextSendResult> SendPlainTextAsync(
        TelegramPlainTextSendRequest request,
        CancellationToken cancellationToken = default
    )
    {
        if (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        ArgumentNullException.ThrowIfNull(request);
        TelegramInboxLockedRow.ValidateBotKey(request.BotKey, nameof(request.BotKey));
        if (!string.Equals(request.BotKey, this.botKey, StringComparison.Ordinal))
        {
            throw new ArgumentException(
                "Telegram plain-text send request bot key does not match this sender.",
                nameof(request)
            );
        }

        var payload = TelegramSendMessageCodec.Encode(request);
        ObjectDisposedException.ThrowIf(Volatile.Read(ref this.disposed) != 0, this);

        using var content = new ByteArrayContent(payload);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, this.sendMessageUri)
        {
            Content = content,
        };
        using var timeoutCts = new CancellationTokenSource(this.timeout, this.timeProvider);
        using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutCts.Token
        );

        try
        {
            using var response = await this
                .invoker.SendAsync(httpRequest, attemptCts.Token)
                .ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            if (
                response is null
                || (int)response.StatusCode != (int)HttpStatusCode.OK
                || response.Content is null
            )
            {
                return TelegramPlainTextSender.ambiguousResult;
            }

            // Response/content owns the cached read stream; disposing response disposes it once.
            var body = await response
                .Content.ReadAsStreamAsync(attemptCts.Token)
                .ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            if (body is null)
            {
                return TelegramPlainTextSender.ambiguousResult;
            }

            var result = await TelegramSendMessageCodec
                .DecodeAsync(request.ChatId, (int)response.StatusCode, body, attemptCts.Token)
                .ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(cancellationToken);
            }

            return result;
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (Exception)
        {
            // Never expose raw transport, URI, token, response, or cancellation details.
            return TelegramPlainTextSender.ambiguousResult;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref this.disposed, 1) != 0)
        {
            return;
        }

        this.invoker.Dispose();
    }

    public override string ToString() =>
        $"{nameof(TelegramPlainTextSender)} {{ HasBotKey = true, BotKey = [redacted], HasBotToken = true, BotToken = [redacted] }}";

    private static void ValidateConfiguration(string botKey, string botToken, TimeSpan timeout)
    {
        TelegramInboxLockedRow.ValidateBotKey(botKey, nameof(botKey));
        TelegramPlainTextSender.ValidateBotToken(botToken, nameof(botToken));

        if (timeout <= TimeSpan.Zero || timeout > TelegramPlainTextSender.maxTimeout)
        {
            throw new ArgumentOutOfRangeException(
                nameof(timeout),
                "Timeout must be positive and at most 5 minutes."
            );
        }
    }

    internal static void ValidateBotToken(string botToken, string paramName)
    {
        if (string.IsNullOrEmpty(botToken))
        {
            throw new ArgumentException("Invalid Telegram bot token.", paramName);
        }

        var colonIndex = -1;
        for (var i = 0; i < botToken.Length; i++)
        {
            var ch = botToken[i];
            if (ch == ':')
            {
                if (colonIndex >= 0 || i == 0)
                {
                    throw new ArgumentException("Invalid Telegram bot token.", paramName);
                }

                colonIndex = i;
                continue;
            }

            if (colonIndex < 0)
            {
                if (!char.IsAsciiDigit(ch))
                {
                    throw new ArgumentException("Invalid Telegram bot token.", paramName);
                }
            }
            else if (!TelegramPlainTextSender.IsAsciiTokenSecretChar(ch))
            {
                throw new ArgumentException("Invalid Telegram bot token.", paramName);
            }
        }

        if (colonIndex <= 0 || colonIndex == botToken.Length - 1)
        {
            throw new ArgumentException("Invalid Telegram bot token.", paramName);
        }
    }

    private static bool IsAsciiTokenSecretChar(char ch) =>
        char.IsAsciiLetterOrDigit(ch) || ch == '_' || ch == '-';
}
