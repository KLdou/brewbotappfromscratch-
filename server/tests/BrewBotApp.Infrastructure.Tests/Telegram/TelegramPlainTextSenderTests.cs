using System.Net;
using System.Text;
using BrewBotApp.Infrastructure.Telegram;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramPlainTextSenderTests
{
    private const string botKey = "bot-primary-secret-key";
    private const string botToken = "100001:synthetic-test_token-A1";
    private const long chatId = 4294967297L;
    private const long telegramMessageId = 4294967298L;
    private const string replyText = "Пауза 65C, осталось 12 мин.";
    private const string expectedEndpoint =
        "https://api.telegram.org/bot100001:synthetic-test_token-A1/sendMessage";
    private const string validReceiptJson = """
        {"ok":true,"result":{"message_id":4294967298,"chat":{"type":"private","id":4294967297}}}
        """;

    private static readonly Guid correlationId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly TimeSpan defaultTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public void Create_ConfiguresHardenedSocketsHttpHandlerAndRedactsToString()
    {
        using var handler = TelegramPlainTextSender.CreateSocketsHttpHandler();

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseCookies);
        Assert.Null(handler.Credentials);
        Assert.Null(handler.DefaultProxyCredentials);
        Assert.False(handler.PreAuthenticate);
        Assert.Equal(DecompressionMethods.None, handler.AutomaticDecompression);

        using var sender = TelegramPlainTextSender.Create(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TimeSpan.FromMinutes(5)
        );
        var description = sender.ToString();

        Assert.DoesNotContain(TelegramPlainTextSenderTests.botKey, description);
        Assert.DoesNotContain(TelegramPlainTextSenderTests.botToken, description);
        Assert.DoesNotContain("api.telegram.org", description);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" bot")]
    [InlineData("bot ")]
    [InlineData("bot\0key")]
    public void Constructor_InvalidBotKey_ThrowsSafeArgumentExceptionAndDoesNotDisposeHandler(
        string? invalidBotKey
    )
    {
        using var handler = new RecordingHandler();

        var ex = Assert.Throws<ArgumentException>(() =>
            new TelegramPlainTextSender(
                invalidBotKey!,
                TelegramPlainTextSenderTests.botToken,
                TelegramPlainTextSenderTests.defaultTimeout,
                handler
            )
        );

        Assert.DoesNotContain(TelegramPlainTextSenderTests.botToken, ex.Message);
        if (!string.IsNullOrEmpty(invalidBotKey))
        {
            Assert.DoesNotContain(invalidBotKey, ex.Message);
        }

        Assert.Equal(0, handler.DisposeCalls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345")]
    [InlineData(":abc")]
    [InlineData("12345:")]
    [InlineData("12345:abc:def")]
    [InlineData("12345:abc/def")]
    [InlineData("12345:abc?x=1")]
    [InlineData("12345:abc#frag")]
    [InlineData("12345:abc%2Fdef")]
    [InlineData("12345:abc.def")]
    [InlineData(" 12345:abc")]
    [InlineData("12345:abc ")]
    [InlineData("12345:abc def")]
    [InlineData("12a45:abc")]
    [InlineData("١٢٣:abc")]
    [InlineData("12345:абв")]
    public void Constructor_UnsafeBotToken_ThrowsSafeArgumentExceptionWithoutLeakingToken(
        string? unsafeToken
    )
    {
        using var handler = new RecordingHandler();

        var ex = Assert.Throws<ArgumentException>(() =>
            new TelegramPlainTextSender(
                TelegramPlainTextSenderTests.botKey,
                unsafeToken!,
                TelegramPlainTextSenderTests.defaultTimeout,
                handler
            )
        );

        if (!string.IsNullOrEmpty(unsafeToken))
        {
            Assert.DoesNotContain(unsafeToken, ex.Message);
        }

        Assert.Equal(0, handler.DisposeCalls);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-1000)]
    [InlineData(300001)]
    public void Constructor_InvalidTimeout_ThrowsArgumentOutOfRangeException(int milliseconds)
    {
        using var handler = new RecordingHandler();
        var invalidTimeout = TimeSpan.FromMilliseconds(milliseconds);

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramPlainTextSender(
                TelegramPlainTextSenderTests.botKey,
                TelegramPlainTextSenderTests.botToken,
                invalidTimeout,
                handler
            )
        );
        Assert.Equal(0, handler.DisposeCalls);
    }

    [Fact]
    public void Constructor_InfiniteOrMaxTimeoutOrNullHandler_Throws()
    {
        using var handler = new RecordingHandler();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramPlainTextSender(
                TelegramPlainTextSenderTests.botKey,
                TelegramPlainTextSenderTests.botToken,
                Timeout.InfiniteTimeSpan,
                handler
            )
        );
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new TelegramPlainTextSender(
                TelegramPlainTextSenderTests.botKey,
                TelegramPlainTextSenderTests.botToken,
                TimeSpan.MaxValue,
                handler
            )
        );
        Assert.Throws<ArgumentNullException>(() =>
            new TelegramPlainTextSender(
                TelegramPlainTextSenderTests.botKey,
                TelegramPlainTextSenderTests.botToken,
                TelegramPlainTextSenderTests.defaultTimeout,
                null!
            )
        );
        Assert.Throws<ArgumentException>(() =>
            TelegramPlainTextSender.Create(
                TelegramPlainTextSenderTests.botKey,
                "bad/token",
                TelegramPlainTextSenderTests.defaultTimeout
            )
        );
        Assert.Equal(0, handler.DisposeCalls);
    }

    [Fact]
    public async Task SendPlainTextAsync_ValidReceipt_DispatchesExactSinglePostAndDisposesResources()
    {
        var request = TelegramPlainTextSenderTests.CreateRequest();
        var expectedBody = TelegramSendMessageCodec.Encode(request);
        var content = new TrackedContent(
            Encoding.UTF8.GetBytes(TelegramPlainTextSenderTests.validReceiptJson)
        );
        using var callerCts = new CancellationTokenSource();
        var handler = new RecordingHandler
        {
            OnSend = (_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = content },
        };

        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );

        var result = await sender.SendPlainTextAsync(request, callerCts.Token);

        Assert.Equal(TelegramPlainTextSendStatus.Sent, result.Status);
        Assert.Equal(TelegramPlainTextSenderTests.telegramMessageId, result.TelegramMessageId);

        var captured = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, captured.Method);
        Assert.Equal(TelegramPlainTextSenderTests.expectedEndpoint, captured.RequestUri);
        Assert.Empty(captured.RequestHeaderNames);
        Assert.Equal("application/json", captured.ContentMediaType);
        Assert.Null(captured.ContentCharSet);
        Assert.Equal(expectedBody, captured.BodyBytes);
        Assert.DoesNotContain(
            TelegramPlainTextSenderTests.correlationId.ToString(),
            Encoding.UTF8.GetString(captured.BodyBytes)
        );
        Assert.DoesNotContain("parse_mode", Encoding.UTF8.GetString(captured.BodyBytes));
        Assert.NotEqual(callerCts.Token, captured.ObservedToken);
        Assert.True(captured.ObservedToken.CanBeCanceled);
        Assert.False(captured.ObservedToken.IsCancellationRequested);

        Assert.Equal(1, content.StreamCreatedCount);
        Assert.Equal(1, content.StreamDisposeCalls);
        Assert.True(content.DisposeCalls >= 1);
        Assert.True(handler.LastRequestDisposed);
        Assert.Equal(1, handler.LastResponseDisposeCalls);

        // Disposing the linked CancellationTokenSource detaches it from callerCts.
        callerCts.Cancel();
        Assert.False(captured.ObservedToken.IsCancellationRequested);
    }

    [Theory]
    [InlineData("other-bot")]
    [InlineData("BOT-PRIMARY-SECRET-KEY")]
    [InlineData(" bot-primary-secret-key")]
    [InlineData("bot-primary-secret-key ")]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SendPlainTextAsync_BotMismatchOrInvalidBotKey_ThrowsSafeArgumentExceptionWithoutDispatch(
        string requestBotKey
    )
    {
        var handler = new RecordingHandler();
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );
        var request = TelegramPlainTextSenderTests.CreateRequest(bot: requestBotKey);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            sender.SendPlainTextAsync(request)
        );

        Assert.Empty(handler.Requests);
        Assert.DoesNotContain(TelegramPlainTextSenderTests.botKey, ex.Message);
        Assert.DoesNotContain(TelegramPlainTextSenderTests.botToken, ex.Message);
        if (!string.IsNullOrEmpty(requestBotKey))
        {
            Assert.DoesNotContain(requestBotKey, ex.Message);
        }
    }

    [Fact]
    public async Task SendPlainTextAsync_MalformedRequest_ThrowsSafeArgumentExceptionWithoutDispatch()
    {
        var handler = new RecordingHandler();
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() => sender.SendPlainTextAsync(null!));

        var invalidRequests = new[]
        {
            TelegramPlainTextSenderTests.CreateRequest(corrId: Guid.Empty),
            TelegramPlainTextSenderTests.CreateRequest(targetChatId: 0L),
            TelegramPlainTextSenderTests.CreateRequest(targetChatId: -5L),
            TelegramPlainTextSenderTests.CreateRequest(text: ""),
            TelegramPlainTextSenderTests.CreateRequest(text: "   "),
            TelegramPlainTextSenderTests.CreateRequest(text: "bad\0text"),
            TelegramPlainTextSenderTests.CreateRequest(text: new string('a', 4097)),
            TelegramPlainTextSenderTests.CreateRequest(text: "bad\uD83D"),
        };

        foreach (var invalidRequest in invalidRequests)
        {
            var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
                sender.SendPlainTextAsync(invalidRequest)
            );
            Assert.DoesNotContain(TelegramPlainTextSenderTests.botToken, ex.Message);
            Assert.DoesNotContain(TelegramPlainTextSenderTests.botKey, ex.Message);
        }

        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.MovedPermanently)]
    [InlineData(HttpStatusCode.Found)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task SendPlainTextAsync_RedirectOrNon200_ReturnsAmbiguousWithoutReadingBodyOrRetrying(
        HttpStatusCode statusCode
    )
    {
        var content = new TrackedContent(
            Encoding.UTF8.GetBytes(TelegramPlainTextSenderTests.validReceiptJson)
        );
        var handler = new RecordingHandler
        {
            OnSend = (_, _) =>
            {
                var response = new HttpResponseMessage(statusCode) { Content = content };
                response.Headers.Location = new Uri("https://evil.example/redirect");
                return response;
            },
        };
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );

        var result = await sender.SendPlainTextAsync(TelegramPlainTextSenderTests.CreateRequest());

        TelegramPlainTextSenderTests.AssertAmbiguous(result);
        Assert.Single(handler.Requests);
        Assert.Equal(0, content.StreamCreatedCount);
        Assert.Equal(0, content.TotalBytesRead);
        Assert.True(content.DisposeCalls >= 1);
        Assert.True(handler.LastRequestDisposed);
        Assert.Equal(1, handler.LastResponseDisposeCalls);
    }

    [Theory]
    [InlineData(
        """{"ok":true,"result":{"message_id":4294967298,"chat":{"type":"private","id":4294967296}}}"""
    )]
    [InlineData(
        """{"ok":true,"result":{"message_id":4294967298,"chat":{"type":"group","id":4294967297}}}"""
    )]
    [InlineData("""{"ok":false,"error_code":429,"description":"secret"}""")]
    [InlineData(
        """{"ok":true,"result":{"message_id":0,"chat":{"type":"private","id":4294967297}}}"""
    )]
    [InlineData("{truncated")]
    [InlineData("")]
    public async Task SendPlainTextAsync_WrongChatOrMalformed200_ReturnsAmbiguousAndDisposes(
        string body
    )
    {
        var content = new TrackedContent(Encoding.UTF8.GetBytes(body));
        var handler = new RecordingHandler
        {
            OnSend = (_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = content },
        };
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );

        var result = await sender.SendPlainTextAsync(TelegramPlainTextSenderTests.CreateRequest());

        TelegramPlainTextSenderTests.AssertAmbiguous(result);
        Assert.Single(handler.Requests);
        Assert.Equal(1, content.StreamCreatedCount);
        Assert.Equal(1, content.StreamDisposeCalls);
        Assert.True(content.DisposeCalls >= 1);
        Assert.Equal(1, handler.LastResponseDisposeCalls);
    }

    [Fact]
    public async Task SendPlainTextAsync_OversizedBody_ReturnsAmbiguousWithBoundedRead()
    {
        var content = new TrackedContent(endlessBytes: true);
        var handler = new RecordingHandler
        {
            OnSend = (_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = content },
        };
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );

        var result = await sender.SendPlainTextAsync(TelegramPlainTextSenderTests.CreateRequest());

        TelegramPlainTextSenderTests.AssertAmbiguous(result);
        Assert.Single(handler.Requests);
        Assert.Equal(64 * 1024 + 1, content.TotalBytesRead);
        Assert.Equal(1, content.StreamDisposeCalls);
        Assert.True(content.DisposeCalls >= 1);
    }

    [Theory]
    [InlineData("http")]
    [InlineData("io")]
    [InlineData("unrelated-cancel")]
    [InlineData("task-cancel")]
    [InlineData("invalid-op")]
    public async Task SendPlainTextAsync_TransportFaultDuringSend_ReturnsRedactedAmbiguousWithoutRetry(
        string faultKind
    )
    {
        using var unrelatedCts = new CancellationTokenSource();
        unrelatedCts.Cancel();
        Exception fault = TelegramPlainTextSenderTests.CreateSecretFault(
            faultKind,
            unrelatedCts.Token
        );
        var handler = new RecordingHandler { OnSend = (_, _) => throw fault };
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );

        var result = await sender.SendPlainTextAsync(TelegramPlainTextSenderTests.CreateRequest());

        TelegramPlainTextSenderTests.AssertAmbiguous(result);
        Assert.Single(handler.Requests);
        Assert.True(handler.LastRequestDisposed);
    }

    [Fact]
    public async Task SendPlainTextAsync_TransportFaultDuringBodyRead_ReturnsRedactedAmbiguousAndDisposes()
    {
        var content = new TrackedContent(
            Encoding.UTF8.GetBytes(TelegramPlainTextSenderTests.validReceiptJson),
            faultOnRead: new IOException(
                $"read failed for {TelegramPlainTextSenderTests.expectedEndpoint}"
            )
        );
        var handler = new RecordingHandler
        {
            OnSend = (_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = content },
        };
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );

        var result = await sender.SendPlainTextAsync(TelegramPlainTextSenderTests.CreateRequest());

        TelegramPlainTextSenderTests.AssertAmbiguous(result);
        Assert.Single(handler.Requests);
        Assert.Equal(1, content.StreamDisposeCalls);
        Assert.True(content.DisposeCalls >= 1);
        Assert.Equal(1, handler.LastResponseDisposeCalls);
    }

    [Fact]
    public async Task SendPlainTextAsync_CallerCanceledBeforeSend_ThrowsFreshCancellationBeforeValidationAndDispatch()
    {
        using var callerCts = new CancellationTokenSource();
        callerCts.Cancel();
        var handler = new RecordingHandler();
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sender.SendPlainTextAsync(null!, callerCts.Token)
        );

        Assert.Equal(callerCts.Token, ex.CancellationToken);
        Assert.Null(ex.InnerException);
        Assert.DoesNotContain(TelegramPlainTextSenderTests.botToken, ex.Message);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SendPlainTextAsync_CallerCanceledDuringSend_ThrowsFreshRedactedCancellation(
        bool handlerThrowsSecretException
    )
    {
        using var callerCts = new CancellationTokenSource();
        var content = new TrackedContent(
            Encoding.UTF8.GetBytes(TelegramPlainTextSenderTests.validReceiptJson)
        );
        var handler = new RecordingHandler
        {
            OnSend = (_, _) =>
            {
                callerCts.Cancel();
                if (handlerThrowsSecretException)
                {
                    throw new TaskCanceledException(
                        $"canceled {TelegramPlainTextSenderTests.expectedEndpoint}",
                        new HttpRequestException(TelegramPlainTextSenderTests.botToken)
                    );
                }

                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            },
        };
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sender.SendPlainTextAsync(TelegramPlainTextSenderTests.CreateRequest(), callerCts.Token)
        );

        Assert.Equal(callerCts.Token, ex.CancellationToken);
        Assert.Null(ex.InnerException);
        Assert.DoesNotContain(TelegramPlainTextSenderTests.botToken, ex.Message);
        Assert.DoesNotContain("api.telegram.org", ex.Message);
        Assert.Single(handler.Requests);
        Assert.True(handler.LastRequestDisposed);
        if (!handlerThrowsSecretException)
        {
            Assert.Equal(0, content.StreamCreatedCount);
            Assert.True(content.DisposeCalls >= 1);
            Assert.Equal(1, handler.LastResponseDisposeCalls);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SendPlainTextAsync_CallerCanceledDuringBodyRead_ThrowsFreshRedactedCancellationAndDisposes(
        bool streamThrowsSecretException
    )
    {
        using var callerCts = new CancellationTokenSource();
        var content = new TrackedContent(
            Encoding.UTF8.GetBytes(TelegramPlainTextSenderTests.validReceiptJson),
            onRead: () =>
            {
                callerCts.Cancel();
                if (streamThrowsSecretException)
                {
                    throw new TaskCanceledException(
                        $"body canceled {TelegramPlainTextSenderTests.expectedEndpoint}",
                        new IOException(TelegramPlainTextSenderTests.botToken)
                    );
                }
            }
        );
        var handler = new RecordingHandler
        {
            OnSend = (_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = content },
        };
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sender.SendPlainTextAsync(TelegramPlainTextSenderTests.CreateRequest(), callerCts.Token)
        );

        Assert.Equal(callerCts.Token, ex.CancellationToken);
        Assert.Null(ex.InnerException);
        Assert.DoesNotContain(TelegramPlainTextSenderTests.botToken, ex.Message);
        Assert.Single(handler.Requests);
        Assert.Equal(1, content.StreamDisposeCalls);
        Assert.True(content.DisposeCalls >= 1);
        Assert.Equal(1, handler.LastResponseDisposeCalls);
    }

    [Fact]
    public async Task SendPlainTextAsync_TimeoutDuringSend_ReturnsAmbiguousAndLeavesCallerUncanceled()
    {
        var clock = new ManualTimeProvider();
        using var callerCts = new CancellationTokenSource();
        CancellationToken observedToken = default;
        var canceledAfterAdvance = false;
        var handler = new RecordingHandler
        {
            OnSend = (_, token) =>
            {
                observedToken = token;
                clock.Advance(TelegramPlainTextSenderTests.defaultTimeout);
                canceledAfterAdvance = token.IsCancellationRequested;
                throw new TaskCanceledException(
                    $"timeout {TelegramPlainTextSenderTests.expectedEndpoint}",
                    null,
                    token
                );
            },
        };
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler,
            clock
        );

        var result = await sender.SendPlainTextAsync(
            TelegramPlainTextSenderTests.CreateRequest(),
            callerCts.Token
        );

        TelegramPlainTextSenderTests.AssertAmbiguous(result);
        Assert.False(callerCts.IsCancellationRequested);
        Assert.True(canceledAfterAdvance);
        Assert.True(observedToken.IsCancellationRequested);
        Assert.Single(handler.Requests);
        Assert.True(handler.LastRequestDisposed);
    }

    [Fact]
    public async Task SendPlainTextAsync_TimeoutDuringBodyRead_ReturnsAmbiguousAndDisposes()
    {
        var clock = new ManualTimeProvider();
        using var callerCts = new CancellationTokenSource();
        CancellationToken observedToken = default;
        var canceledAfterAdvance = false;
        var content = new TrackedContent(
            Encoding.UTF8.GetBytes(TelegramPlainTextSenderTests.validReceiptJson),
            onReadWithToken: token =>
            {
                observedToken = token;
                clock.Advance(TelegramPlainTextSenderTests.defaultTimeout);
                canceledAfterAdvance = token.IsCancellationRequested;
                throw new TaskCanceledException(
                    $"body timeout {TelegramPlainTextSenderTests.expectedEndpoint}",
                    null,
                    token
                );
            }
        );
        var handler = new RecordingHandler
        {
            OnSend = (_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = content },
        };
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler,
            clock
        );

        var result = await sender.SendPlainTextAsync(
            TelegramPlainTextSenderTests.CreateRequest(),
            callerCts.Token
        );

        TelegramPlainTextSenderTests.AssertAmbiguous(result);
        Assert.False(callerCts.IsCancellationRequested);
        Assert.True(canceledAfterAdvance);
        Assert.True(observedToken.IsCancellationRequested);
        Assert.Single(handler.Requests);
        Assert.Equal(1, content.StreamDisposeCalls);
        Assert.True(content.DisposeCalls >= 1);
        Assert.Equal(1, handler.LastResponseDisposeCalls);
    }

    [Fact]
    public async Task SendPlainTextAsync_ResponseContentDisposeThrowsAfterValidResponse_ReturnsRedactedAmbiguousAndDisposes()
    {
        var content = new TrackedContent(
            Encoding.UTF8.GetBytes(TelegramPlainTextSenderTests.validReceiptJson),
            faultOnDispose: new HttpRequestException(
                $"dispose failed {TelegramPlainTextSenderTests.expectedEndpoint}",
                new IOException(TelegramPlainTextSenderTests.botToken)
            )
        );
        var handler = new RecordingHandler
        {
            OnSend = (_, _) => new HttpResponseMessage(HttpStatusCode.OK) { Content = content },
        };
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );

        var result = await sender.SendPlainTextAsync(TelegramPlainTextSenderTests.CreateRequest());

        TelegramPlainTextSenderTests.AssertAmbiguous(result);
        Assert.Single(handler.Requests);
        Assert.Equal(1, content.StreamCreatedCount);
        Assert.Equal(1, content.StreamDisposeCalls);
        Assert.True(content.DisposeCalls >= 1);
        Assert.True(handler.LastRequestDisposed);
        Assert.Equal(1, handler.LastResponseDisposeCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SendPlainTextAsync_ResponseContentDisposeThrowsAfterCallerCancellation_ThrowsFreshRedactedCancellation(
        bool cancelDuringRead
    )
    {
        using var callerCts = new CancellationTokenSource();
        var content = new TrackedContent(
            Encoding.UTF8.GetBytes(TelegramPlainTextSenderTests.validReceiptJson),
            onRead: cancelDuringRead ? () => callerCts.Cancel() : null,
            faultOnDispose: new HttpRequestException(
                $"dispose canceled {TelegramPlainTextSenderTests.expectedEndpoint}",
                new IOException(TelegramPlainTextSenderTests.botToken)
            )
        );
        var handler = new RecordingHandler
        {
            OnSend = (_, _) =>
            {
                if (!cancelDuringRead)
                {
                    callerCts.Cancel();
                }

                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            },
        };
        using var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sender.SendPlainTextAsync(TelegramPlainTextSenderTests.CreateRequest(), callerCts.Token)
        );

        Assert.Equal(callerCts.Token, ex.CancellationToken);
        Assert.Null(ex.InnerException);
        Assert.DoesNotContain(TelegramPlainTextSenderTests.botToken, ex.Message);
        Assert.DoesNotContain("api.telegram.org", ex.Message);
        Assert.Single(handler.Requests);
        Assert.Equal(cancelDuringRead ? 1 : 0, content.StreamCreatedCount);
        Assert.Equal(cancelDuringRead ? 1 : 0, content.StreamDisposeCalls);
        Assert.True(content.DisposeCalls >= 1);
        Assert.True(handler.LastRequestDisposed);
        Assert.Equal(1, handler.LastResponseDisposeCalls);
    }

    [Fact]
    public async Task Dispose_IsIdempotentDisposesHandlerOnceAndRejectsSubsequentSend()
    {
        var handler = new RecordingHandler();
        var sender = new TelegramPlainTextSender(
            TelegramPlainTextSenderTests.botKey,
            TelegramPlainTextSenderTests.botToken,
            TelegramPlainTextSenderTests.defaultTimeout,
            handler
        );

        sender.Dispose();
        sender.Dispose();

        Assert.Equal(1, handler.DisposeCalls);
        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            sender.SendPlainTextAsync(TelegramPlainTextSenderTests.CreateRequest())
        );

        using var canceledCts = new CancellationTokenSource();
        canceledCts.Cancel();
        var cancelEx = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            sender.SendPlainTextAsync(
                TelegramPlainTextSenderTests.CreateRequest(),
                canceledCts.Token
            )
        );
        Assert.Equal(canceledCts.Token, cancelEx.CancellationToken);
        Assert.Empty(handler.Requests);
    }

    private static TelegramPlainTextSendRequest CreateRequest(
        string bot = TelegramPlainTextSenderTests.botKey,
        long targetChatId = TelegramPlainTextSenderTests.chatId,
        string text = TelegramPlainTextSenderTests.replyText,
        Guid? corrId = null
    ) =>
        new(bot, targetChatId, text)
        {
            CorrelationId = corrId ?? TelegramPlainTextSenderTests.correlationId,
        };

    private static Exception CreateSecretFault(string kind, CancellationToken unrelatedToken) =>
        kind switch
        {
            "http" => new HttpRequestException(
                $"fault {TelegramPlainTextSenderTests.expectedEndpoint}"
            ),
            "io" => new IOException($"io {TelegramPlainTextSenderTests.botToken}"),
            "unrelated-cancel" => new OperationCanceledException(
                $"other cancel {TelegramPlainTextSenderTests.botToken}",
                unrelatedToken
            ),
            "task-cancel" => new TaskCanceledException(
                $"task cancel {TelegramPlainTextSenderTests.expectedEndpoint}"
            ),
            "invalid-op" => new InvalidOperationException(
                $"invalid op {TelegramPlainTextSenderTests.botToken}"
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(kind)),
        };

    private static void AssertAmbiguous(TelegramPlainTextSendResult result)
    {
        Assert.Equal(TelegramPlainTextSendStatus.Ambiguous, result.Status);
        Assert.Null(result.TelegramMessageId);
        Assert.DoesNotContain(TelegramPlainTextSenderTests.botToken, result.ToString());
        Assert.DoesNotContain(TelegramPlainTextSenderTests.botKey, result.ToString());
    }

    private sealed class CapturedRequest
    {
        public required HttpMethod Method { get; init; }

        public required string RequestUri { get; init; }

        public required string[] RequestHeaderNames { get; init; }

        public required string? ContentMediaType { get; init; }

        public required string? ContentCharSet { get; init; }

        public required byte[] BodyBytes { get; init; }

        public required CancellationToken ObservedToken { get; init; }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private HttpRequestMessage? lastRequest;

        public List<CapturedRequest> Requests { get; } = [];

        public Func<
            HttpRequestMessage,
            CancellationToken,
            HttpResponseMessage
        >? OnSend { get; set; }

        public int DisposeCalls { get; private set; }

        public bool LastRequestDisposed
        {
            get
            {
                if (this.lastRequest?.Content is null)
                {
                    return false;
                }

                try
                {
                    using var _ = this.lastRequest.Content.ReadAsStream();
                    return false;
                }
                catch (ObjectDisposedException)
                {
                    return true;
                }
            }
        }

        public int LastResponseDisposeCalls { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var body = request.Content is not null
                ? await request.Content.ReadAsByteArrayAsync(cancellationToken)
                : [];
            var mediaType = request.Content?.Headers.ContentType?.MediaType;
            var charSet = request.Content?.Headers.ContentType?.CharSet;

            this.Requests.Add(
                new CapturedRequest
                {
                    Method = request.Method,
                    RequestUri = request.RequestUri?.AbsoluteUri ?? string.Empty,
                    RequestHeaderNames = request.Headers.Select(header => header.Key).ToArray(),
                    ContentMediaType = mediaType,
                    ContentCharSet = charSet,
                    BodyBytes = body,
                    ObservedToken = cancellationToken,
                }
            );

            this.lastRequest = request;

            if (this.OnSend is null)
            {
                return new TrackingResponseMessage(HttpStatusCode.InternalServerError, this);
            }

            var response = this.OnSend(request, cancellationToken);
            if (response is not TrackingResponseMessage)
            {
                var tracked = new TrackingResponseMessage(response.StatusCode, this)
                {
                    Content = response.Content,
                };
                foreach (var header in response.Headers)
                {
                    tracked.Headers.TryAddWithoutValidation(header.Key, header.Value);
                }

                return tracked;
            }

            return response;
        }

        protected override void Dispose(bool disposing)
        {
            this.DisposeCalls++;
            base.Dispose(disposing);
        }

        private sealed class TrackingResponseMessage(
            HttpStatusCode statusCode,
            RecordingHandler owner
        ) : HttpResponseMessage(statusCode)
        {
            private readonly RecordingHandler owner = owner;

            protected override void Dispose(bool disposing)
            {
                this.owner.LastResponseDisposeCalls++;
                base.Dispose(disposing);
            }
        }
    }

    private sealed class TrackedContent : HttpContent
    {
        private readonly byte[] data;
        private readonly bool endlessBytes;
        private readonly Exception? faultOnRead;
        private readonly Exception? faultOnDispose;
        private readonly Action? onRead;
        private readonly Action<CancellationToken>? onReadWithToken;

        public TrackedContent(
            byte[]? data = null,
            bool endlessBytes = false,
            Exception? faultOnRead = null,
            Exception? faultOnDispose = null,
            Action? onRead = null,
            Action<CancellationToken>? onReadWithToken = null
        )
        {
            this.data = data ?? [];
            this.endlessBytes = endlessBytes;
            this.faultOnRead = faultOnRead;
            this.faultOnDispose = faultOnDispose;
            this.onRead = onRead;
            this.onReadWithToken = onReadWithToken;
        }

        public int StreamCreatedCount { get; private set; }

        public int StreamDisposeCalls { get; private set; }

        public int DisposeCalls { get; private set; }

        public long TotalBytesRead { get; private set; }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            stream.WriteAsync(this.data, 0, this.data.Length);

        protected override Task<Stream> CreateContentReadStreamAsync(
            CancellationToken cancellationToken
        )
        {
            this.StreamCreatedCount++;
            return Task.FromResult<Stream>(new TrackedBodyStream(this));
        }

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }

        protected override void Dispose(bool disposing)
        {
            this.DisposeCalls++;
            base.Dispose(disposing);
            if (this.faultOnDispose is not null)
            {
                throw this.faultOnDispose;
            }
        }

        private sealed class TrackedBodyStream(TrackedContent owner) : Stream
        {
            private readonly TrackedContent owner = owner;
            private int offset;

            public override bool CanRead => true;

            public override bool CanSeek => false;

            public override bool CanWrite => false;

            public override long Length => throw new NotSupportedException();

            public override long Position
            {
                get => throw new NotSupportedException();
                set => throw new NotSupportedException();
            }

            public override ValueTask<int> ReadAsync(
                Memory<byte> buffer,
                CancellationToken cancellationToken = default
            )
            {
                this.owner.onRead?.Invoke();
                this.owner.onReadWithToken?.Invoke(cancellationToken);

                if (this.owner.faultOnRead is not null)
                {
                    return ValueTask.FromException<int>(this.owner.faultOnRead);
                }

                if (this.owner.endlessBytes)
                {
                    buffer.Span.Fill((byte)' ');
                    this.owner.TotalBytesRead += buffer.Length;
                    return ValueTask.FromResult(buffer.Length);
                }

                var remaining = this.owner.data.Length - this.offset;
                if (remaining <= 0)
                {
                    return ValueTask.FromResult(0);
                }

                var count = Math.Min(remaining, buffer.Length);
                this.owner.data.AsMemory(this.offset, count).CopyTo(buffer);
                this.offset += count;
                this.owner.TotalBytesRead += count;
                return ValueTask.FromResult(count);
            }

            public override void Flush() => throw new NotSupportedException();

            public override int Read(byte[] buffer, int offset, int count) =>
                throw new NotSupportedException();

            public override long Seek(long offset, SeekOrigin origin) =>
                throw new NotSupportedException();

            public override void SetLength(long value) => throw new NotSupportedException();

            public override void Write(byte[] buffer, int offset, int count) =>
                throw new NotSupportedException();

            protected override void Dispose(bool disposing)
            {
                this.owner.StreamDisposeCalls++;
                base.Dispose(disposing);
            }
        }
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private readonly List<ManualTimer> timers = [];
        private DateTimeOffset now = new(2026, 12, 30, 19, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => this.now;

        public override long GetTimestamp() => this.now.UtcTicks;

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period
        )
        {
            var timer = new ManualTimer(this, callback, state, this.now, dueTime);
            this.timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan delta)
        {
            this.now += delta;
            foreach (var timer in this.timers.ToArray())
            {
                timer.FireIfDue(this.now);
            }
        }

        private sealed class ManualTimer(
            ManualTimeProvider owner,
            TimerCallback callback,
            object? state,
            DateTimeOffset createdAt,
            TimeSpan dueTime
        ) : ITimer
        {
            private readonly ManualTimeProvider owner = owner;
            private readonly TimerCallback callback = callback;
            private readonly object? state = state;
            private DateTimeOffset? dueAt =
                dueTime == Timeout.InfiniteTimeSpan ? null : createdAt + dueTime;
            private bool disposed;

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                if (this.disposed)
                {
                    return false;
                }

                this.dueAt = dueTime == Timeout.InfiniteTimeSpan ? null : this.owner.now + dueTime;
                return true;
            }

            public void FireIfDue(DateTimeOffset current)
            {
                if (this.disposed || this.dueAt is null || current < this.dueAt.Value)
                {
                    return;
                }

                this.dueAt = null;
                this.callback(this.state);
            }

            public void Dispose() => this.disposed = true;

            public ValueTask DisposeAsync()
            {
                this.disposed = true;
                return ValueTask.CompletedTask;
            }
        }
    }
}
