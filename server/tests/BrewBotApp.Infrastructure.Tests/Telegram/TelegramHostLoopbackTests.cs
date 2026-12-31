using System.Net;
using System.Net.Sockets;
using System.Text;
using BrewBotApp.Api;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramHostLoopbackTests
{
    private const string validSecret = "Wh_Secret-01_Az9";
    private const string secretSentinel = "WEBHOOK_SENTINEL_9a8b7c6d";

    [Fact]
    public async Task Host_binds_strictly_to_ipv4_loopback_with_no_logging_providers_or_server_header()
    {
        var fakeRuntime = new FakeTelegramRuntime();
        var statusReporter = new RecordingStatusReporter();

        await using var app = TelegramHostBuilder.BuildApp(
            port: 0,
            services => services.AddSingleton<ITelegramRuntime>(fakeRuntime),
            new ManualTimeProvider(),
            statusReporter,
            useEphemeralLoopback: true
        );

        Assert.True(app.Environment.IsProduction());
        Assert.Empty(app.Services.GetServices<ILoggerProvider>());
        Assert.Empty(app.Configuration.AsEnumerable());

        await app.StartAsync();
        try
        {
            var address = TelegramHostLoopbackTests.GetSingleLoopbackAddress(app);
            Assert.StartsWith("http://127.0.0.1:", address, StringComparison.Ordinal);

            using var client = new HttpClient { BaseAddress = new Uri(address) };
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                TelegramWebhookEndpoint.Path
            )
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json"),
            };
            request.Headers.Add(
                TelegramWebhookEndpoint.SecretTokenHeaderName,
                TelegramHostLoopbackTests.validSecret
            );

            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Empty(response.Headers.Server);
        }
        finally
        {
            await app.StopAsync();
        }
    }

    [Theory]
    [InlineData("GET", "/telegram/webhook", HttpStatusCode.MethodNotAllowed)]
    [InlineData("PUT", "/telegram/webhook", HttpStatusCode.MethodNotAllowed)]
    [InlineData("DELETE", "/telegram/webhook", HttpStatusCode.MethodNotAllowed)]
    [InlineData("POST", "/", HttpStatusCode.NotFound)]
    [InlineData("POST", "/other", HttpStatusCode.NotFound)]
    [InlineData("POST", "/telegram/webhook/extra", HttpStatusCode.NotFound)]
    public async Task Host_accepts_only_post_telegram_webhook_without_calling_runtime(
        string method,
        string path,
        HttpStatusCode expectedStatus
    )
    {
        var fakeRuntime = new FakeTelegramRuntime();
        await using var host = await StartedHost.StartAsync(fakeRuntime);

        using var request = new HttpRequestMessage(new HttpMethod(method), path)
        {
            Content = method is "GET" or "DELETE"
                ? null
                : new StringContent("{}", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(
            TelegramWebhookEndpoint.SecretTokenHeaderName,
            TelegramHostLoopbackTests.validSecret
        );

        using var response = await host.Client.SendAsync(request);
        var body = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Empty(body);
        Assert.Equal(0, fakeRuntime.ReceiveCalls);
    }

    [Fact]
    public async Task Webhook_passes_only_single_header_value_ignores_query_and_streams_exact_body()
    {
        var fakeRuntime = new FakeTelegramRuntime();
        await using var host = await StartedHost.StartAsync(fakeRuntime);

        const string payload = "{\"update_id\":101,\"message\":{\"text\":\"hello\"}}";

        // 1. Valid single header + query string noise
        using (
            var req = new HttpRequestMessage(
                HttpMethod.Post,
                $"{TelegramWebhookEndpoint.Path}?secret_token=WRONG&bot_id=999"
            )
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json"),
            }
        )
        {
            req.Headers.Add(
                TelegramWebhookEndpoint.SecretTokenHeaderName,
                TelegramHostLoopbackTests.validSecret
            );
            using var res = await host.Client.SendAsync(req);
            Assert.Equal(HttpStatusCode.NoContent, res.StatusCode);
            Assert.Empty(await res.Content.ReadAsByteArrayAsync());
        }

        Assert.Equal(TelegramHostLoopbackTests.validSecret, fakeRuntime.LastSecretHeader);
        Assert.Equal(payload, fakeRuntime.LastBodyText);

        // 2. Missing header + query string attempt must pass null
        using (
            var req = new HttpRequestMessage(
                HttpMethod.Post,
                $"{TelegramWebhookEndpoint.Path}?secret_token={TelegramHostLoopbackTests.validSecret}"
            )
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json"),
            }
        )
        {
            using var res = await host.Client.SendAsync(req);
            Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
            Assert.Empty(await res.Content.ReadAsByteArrayAsync());
        }

        Assert.Null(fakeRuntime.LastSecretHeader);

        // 3. Duplicate wire header lines must pass null (send raw HTTP/1.1 because HttpClient folds headers)
        var rawDuplicateResponse =
            await TelegramHostLoopbackTests.SendRawDuplicateHeaderRequestAsync(
                host.Client.BaseAddress!,
                payload
            );
        Assert.StartsWith(
            "HTTP/1.1 403 ",
            rawDuplicateResponse.StatusLine,
            StringComparison.Ordinal
        );
        Assert.Empty(rawDuplicateResponse.Body);
        Assert.Null(fakeRuntime.LastSecretHeader);

        // 4. Comma-folded header via HttpClient must still be rejected
        using (
            var req = new HttpRequestMessage(HttpMethod.Post, TelegramWebhookEndpoint.Path)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json"),
            }
        )
        {
            req.Headers.Add(
                TelegramWebhookEndpoint.SecretTokenHeaderName,
                TelegramHostLoopbackTests.validSecret
            );
            req.Headers.Add(TelegramWebhookEndpoint.SecretTokenHeaderName, "SecondValue");
            using var res = await host.Client.SendAsync(req);
            Assert.Equal(HttpStatusCode.Forbidden, res.StatusCode);
            Assert.Empty(await res.Content.ReadAsByteArrayAsync());
        }
    }

    private static async Task<(string StatusLine, string Body)> SendRawDuplicateHeaderRequestAsync(
        Uri baseAddress,
        string payload
    )
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(baseAddress.Host, baseAddress.Port, cts.Token);
        await using var stream = tcp.GetStream();

        var bodyBytes = Encoding.UTF8.GetBytes(payload);
        var requestText =
            $"POST {TelegramWebhookEndpoint.Path} HTTP/1.1\r\n"
            + $"Host: {baseAddress.Authority}\r\n"
            + "Content-Type: application/json\r\n"
            + $"Content-Length: {bodyBytes.Length}\r\n"
            + $"{TelegramWebhookEndpoint.SecretTokenHeaderName}: {TelegramHostLoopbackTests.validSecret}\r\n"
            + $"{TelegramWebhookEndpoint.SecretTokenHeaderName}: SecondValue\r\n"
            + "Connection: close\r\n"
            + "\r\n";

        var headerBytes = Encoding.ASCII.GetBytes(requestText);
        await stream.WriteAsync(headerBytes, cts.Token);
        await stream.WriteAsync(bodyBytes, cts.Token);
        await stream.FlushAsync(cts.Token);

        using var reader = new StreamReader(stream, Encoding.ASCII);
        var rawResponse = await reader.ReadToEndAsync(cts.Token);
        var headerEnd = rawResponse.IndexOf("\r\n\r\n", StringComparison.Ordinal);
        Assert.True(headerEnd > 0);
        var firstLineEnd = rawResponse.IndexOf("\r\n", StringComparison.Ordinal);
        var statusLine = firstLineEnd > 0 ? rawResponse[..firstLineEnd] : rawResponse[..headerEnd];
        var body = rawResponse[(headerEnd + 4)..];
        return (statusLine, body);
    }

    [Theory]
    [InlineData(TelegramRuntimeReceiveOutcome.Stored, HttpStatusCode.NoContent)]
    [InlineData(TelegramRuntimeReceiveOutcome.Ignored, HttpStatusCode.NoContent)]
    [InlineData(TelegramRuntimeReceiveOutcome.Forbidden, HttpStatusCode.Forbidden)]
    [InlineData(TelegramRuntimeReceiveOutcome.TooLarge, HttpStatusCode.RequestEntityTooLarge)]
    [InlineData((TelegramRuntimeReceiveOutcome)99, HttpStatusCode.ServiceUnavailable)]
    public async Task Webhook_maps_all_outcomes_to_expected_empty_status_codes(
        TelegramRuntimeReceiveOutcome outcome,
        HttpStatusCode expectedStatus
    )
    {
        var fakeRuntime = new FakeTelegramRuntime { FixedOutcome = outcome };
        await using var host = await StartedHost.StartAsync(fakeRuntime);

        using var request = new HttpRequestMessage(HttpMethod.Post, TelegramWebhookEndpoint.Path)
        {
            Content = new StringContent("{\"ok\":true}", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(
            TelegramWebhookEndpoint.SecretTokenHeaderName,
            TelegramHostLoopbackTests.validSecret
        );

        using var response = await host.Client.SendAsync(request);
        var body = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(expectedStatus, response.StatusCode);
        Assert.Empty(body);
    }

    [Fact]
    public async Task Webhook_returns_empty_503_when_runtime_throws_and_never_reflects_secret()
    {
        var fakeRuntime = new FakeTelegramRuntime
        {
            ReceiveException = new InvalidOperationException(
                $"db boom {TelegramHostLoopbackTests.secretSentinel}"
            ),
        };
        await using var host = await StartedHost.StartAsync(fakeRuntime);

        using var request = new HttpRequestMessage(HttpMethod.Post, TelegramWebhookEndpoint.Path)
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(
            TelegramWebhookEndpoint.SecretTokenHeaderName,
            TelegramHostLoopbackTests.validSecret
        );

        using var response = await host.Client.SendAsync(request);
        var bodyText = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(string.Empty, bodyText);
        Assert.DoesNotContain(
            TelegramHostLoopbackTests.secretSentinel,
            response.ToString(),
            StringComparison.Ordinal
        );
    }

    [Fact]
    public async Task Webhook_does_not_bypass_secret_check_for_oversized_body()
    {
        var fakeRuntime = new FakeTelegramRuntime();
        await using var host = await StartedHost.StartAsync(fakeRuntime);

        var oversized = new byte[(1024 * 1024) + 128];
        Array.Fill(oversized, (byte)'x');

        using var request = new HttpRequestMessage(HttpMethod.Post, TelegramWebhookEndpoint.Path)
        {
            Content = new ByteArrayContent(oversized),
        };
        request.Headers.Add(TelegramWebhookEndpoint.SecretTokenHeaderName, "WrongSecret");

        using var response = await host.Client.SendAsync(request);
        var body = await response.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Empty(body);
        Assert.Equal(1, fakeRuntime.ReceiveCalls);
    }

    [Fact]
    public async Task Webhook_waits_for_runtime_completion_before_acknowledging()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var fakeRuntime = new FakeTelegramRuntime
        {
            OnReceiveAsync = async (secret, body, ct) =>
            {
                entered.TrySetResult();
                await release.Task.WaitAsync(ct);
                return TelegramRuntimeReceiveOutcome.Stored;
            },
        };
        await using var host = await StartedHost.StartAsync(fakeRuntime);

        using var request = new HttpRequestMessage(HttpMethod.Post, TelegramWebhookEndpoint.Path)
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(
            TelegramWebhookEndpoint.SecretTokenHeaderName,
            TelegramHostLoopbackTests.validSecret
        );

        var responseTask = host.Client.SendAsync(request);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(responseTask.IsCompleted);

        release.TrySetResult();
        using var response = await responseTask.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Webhook_propagates_caller_cancellation_to_runtime()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var runtimeCanceled = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var fakeRuntime = new FakeTelegramRuntime
        {
            OnReceiveAsync = async (secret, body, ct) =>
            {
                entered.TrySetResult();
                try
                {
                    await Task.Delay(Timeout.InfiniteTimeSpan, ct);
                    return TelegramRuntimeReceiveOutcome.Stored;
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    runtimeCanceled.TrySetResult();
                    throw;
                }
            },
        };
        await using var host = await StartedHost.StartAsync(fakeRuntime);

        using var cts = new CancellationTokenSource();
        using var request = new HttpRequestMessage(HttpMethod.Post, TelegramWebhookEndpoint.Path)
        {
            Content = new StringContent("{}", Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(
            TelegramWebhookEndpoint.SecretTokenHeaderName,
            TelegramHostLoopbackTests.validSecret
        );

        var sendTask = host.Client.SendAsync(request, cts.Token);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await sendTask);
        await runtimeCanceled.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task Ordinary_worker_blocked_does_not_block_slash_dispatch_or_webhook_replies()
    {
        var ordinaryEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseOrdinary = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var slashDispatched = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var ordinaryCanceled = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );

        var slashRuntime = new FakeTelegramRuntime
        {
            OnDispatchAsync = _ =>
            {
                slashDispatched.TrySetResult();
                return Task.FromResult(TelegramRuntimeDispatchOutcome.Healthy);
            },
        };
        var ordinaryRuntime = new FakeOrdinaryTextRuntime(async ct =>
        {
            ordinaryEntered.TrySetResult();
            try
            {
                await releaseOrdinary.Task.WaitAsync(ct);
                return TelegramRuntimeDispatchOutcome.Healthy;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                ordinaryCanceled.TrySetResult();
                throw;
            }
        });

        await using var app = TelegramHostBuilder.BuildApp(
            port: 0,
            services =>
            {
                services.AddSingleton<ITelegramRuntime>(slashRuntime);
                services.AddSingleton<ITelegramOrdinaryTextRuntime>(ordinaryRuntime);
            },
            TimeProvider.System,
            new RecordingStatusReporter(),
            useEphemeralLoopback: true
        );

        var dispatchWorkers = app
            .Services.GetServices<IHostedService>()
            .Where(service => service is TelegramDispatchWorker or TelegramOrdinaryDispatchWorker)
            .ToArray();
        Assert.Equal(2, dispatchWorkers.Length);
        Assert.Single(dispatchWorkers, service => service is TelegramDispatchWorker);
        Assert.Single(dispatchWorkers, service => service is TelegramOrdinaryDispatchWorker);

        await app.StartAsync();
        try
        {
            await ordinaryEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await slashDispatched.Task.WaitAsync(TimeSpan.FromSeconds(5));

            var address = TelegramHostLoopbackTests.GetSingleLoopbackAddress(app);
            using var client = new HttpClient
            {
                BaseAddress = new Uri(address),
                Timeout = TimeSpan.FromSeconds(5),
            };
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                TelegramWebhookEndpoint.Path
            )
            {
                Content = new StringContent("{}", Encoding.UTF8, "application/json"),
            };
            request.Headers.Add(
                TelegramWebhookEndpoint.SecretTokenHeaderName,
                TelegramHostLoopbackTests.validSecret
            );

            using var response = await client.SendAsync(request);
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Equal(1, slashRuntime.ReceiveCalls);
            Assert.False(releaseOrdinary.Task.IsCompleted);
        }
        finally
        {
            await app.StopAsync().WaitAsync(TimeSpan.FromSeconds(5));
        }

        await ordinaryCanceled.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    private sealed class FakeOrdinaryTextRuntime : ITelegramOrdinaryTextRuntime
    {
        private readonly Func<CancellationToken, Task<TelegramRuntimeDispatchOutcome>> handler;

        internal FakeOrdinaryTextRuntime(
            Func<CancellationToken, Task<TelegramRuntimeDispatchOutcome>> handler
        )
        {
            this.handler = handler;
        }

        public Task<TelegramRuntimeDispatchOutcome> DispatchOnceAsync(
            CancellationToken cancellationToken = default
        ) => this.handler(cancellationToken);
    }

    private static string GetSingleLoopbackAddress(Microsoft.AspNetCore.Builder.WebApplication app)
    {
        var addresses = app
            .Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()
            ?.Addresses;
        Assert.NotNull(addresses);
        var single = Assert.Single(addresses);
        return single;
    }

    private sealed class StartedHost : IAsyncDisposable
    {
        private readonly Microsoft.AspNetCore.Builder.WebApplication app;
        internal HttpClient Client { get; }

        private StartedHost(Microsoft.AspNetCore.Builder.WebApplication app, HttpClient client)
        {
            this.app = app;
            this.Client = client;
        }

        internal static async Task<StartedHost> StartAsync(ITelegramRuntime runtime)
        {
            var app = TelegramHostBuilder.BuildApp(
                port: 0,
                services => services.AddSingleton(runtime),
                new ManualTimeProvider(),
                new RecordingStatusReporter(),
                useEphemeralLoopback: true
            );
            await app.StartAsync();
            var address = TelegramHostLoopbackTests.GetSingleLoopbackAddress(app);
            var client = new HttpClient
            {
                BaseAddress = new Uri(address),
                Timeout = TimeSpan.FromSeconds(10),
            };
            return new StartedHost(app, client);
        }

        public async ValueTask DisposeAsync()
        {
            this.Client.Dispose();
            await this.app.StopAsync();
            await this.app.DisposeAsync();
        }
    }

    private sealed class FakeTelegramRuntime : ITelegramRuntime
    {
        private int receiveCalls;

        internal int ReceiveCalls => Volatile.Read(ref this.receiveCalls);
        internal string? LastSecretHeader { get; private set; }
        internal string? LastBodyText { get; private set; }
        internal TelegramRuntimeReceiveOutcome? FixedOutcome { get; init; }
        internal Exception? ReceiveException { get; init; }
        internal Func<
            string?,
            Stream,
            CancellationToken,
            Task<TelegramRuntimeReceiveOutcome>
        >? OnReceiveAsync { get; init; }
        internal Func<
            CancellationToken,
            Task<TelegramRuntimeDispatchOutcome>
        >? OnDispatchAsync { get; init; }

        public async Task<TelegramRuntimeReceiveOutcome> ReceiveAsync(
            string? secretTokenHeader,
            Stream body,
            CancellationToken cancellationToken = default
        )
        {
            Interlocked.Increment(ref this.receiveCalls);
            this.LastSecretHeader = secretTokenHeader;

            if (this.OnReceiveAsync is not null)
            {
                return await this.OnReceiveAsync(secretTokenHeader, body, cancellationToken);
            }

            if (this.ReceiveException is not null)
            {
                throw this.ReceiveException;
            }

            using var reader = new StreamReader(body, Encoding.UTF8, leaveOpen: true);
            this.LastBodyText = await reader.ReadToEndAsync(cancellationToken);

            if (this.FixedOutcome is { } fixedOutcome)
            {
                return fixedOutcome;
            }

            return string.Equals(
                secretTokenHeader,
                TelegramHostLoopbackTests.validSecret,
                StringComparison.Ordinal
            )
                ? TelegramRuntimeReceiveOutcome.Stored
                : TelegramRuntimeReceiveOutcome.Forbidden;
        }

        public Task<TelegramRuntimeDispatchOutcome> DispatchOnceAsync(
            CancellationToken cancellationToken = default
        ) =>
            this.OnDispatchAsync is not null
                ? this.OnDispatchAsync(cancellationToken)
                : Task.FromResult(TelegramRuntimeDispatchOutcome.Healthy);
    }

    private sealed class RecordingStatusReporter : ITelegramDispatchStatusReporter
    {
        internal List<TelegramDispatchFailureKind> Failures { get; } = [];

        public void ReportFailure(TelegramDispatchFailureKind kind)
        {
            lock (this.Failures)
            {
                this.Failures.Add(kind);
            }
        }
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period
        ) => new NoOpTimer();

        private sealed class NoOpTimer : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;

            public void Dispose() { }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }
}
