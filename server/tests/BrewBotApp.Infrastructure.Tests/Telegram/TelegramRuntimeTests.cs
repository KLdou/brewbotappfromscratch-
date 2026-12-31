using System.Reflection;
using System.Text;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramRuntimeTests
{
    private const string unusedConnectionString =
        "Host=localhost;Database=unused_runtime_test;Username=unused";
    private const string validBotToken = "424242:synthetic_token-Value_01";
    private const string rotatedBotToken = "424242:rotated_token-Value_02";
    private const string otherBotToken = "999999:synthetic_token-Value_01";
    private const string validWebhookSecret = "Wh_Secret-01_Az9";
    private const string expectedBotKey = "telegram:424242";
    private const string otherBotKey = "telegram:999999";
    private const string validPrivateTextJson =
        "{\"update_id\":101,\"message\":{\"message_id\":55,\"from\":{\"id\":777,\"is_bot\":false},\"chat\":{\"id\":777,\"type\":\"private\"},\"text\":\"/help\"}}";

    private static readonly DateTimeOffset baseUtc = new(2026, 12, 31, 1, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Public_surface_is_minimal_and_work_types_are_internal()
    {
        Assert.True(typeof(ITelegramRuntime).IsPublic);
        Assert.True(typeof(TelegramRuntimeReceiveOutcome).IsPublic);
        Assert.True(typeof(TelegramRuntimeDispatchOutcome).IsPublic);
        Assert.True(typeof(TelegramRuntimeServiceCollectionExtensions).IsPublic);

        Assert.False(typeof(TelegramRuntime).IsPublic);
        Assert.False(typeof(TelegramRuntimeConfiguration).IsPublic);
        Assert.False(typeof(TelegramPlainTextSender).IsPublic);
        Assert.False(typeof(TelegramPrivateTextUpdateReceiver).IsPublic);
        Assert.False(typeof(TelegramDispatchPassRunner).IsPublic);

        var receiveValues = Enum.GetNames<TelegramRuntimeReceiveOutcome>()
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["Forbidden", "Ignored", "Stored", "TooLarge"], receiveValues);

        var dispatchValues = Enum.GetNames<TelegramRuntimeDispatchOutcome>()
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["Busy", "Degraded", "Healthy"], dispatchValues);

        var publicInterfaceMembers = typeof(ITelegramRuntime)
            .GetMembers(BindingFlags.Public | BindingFlags.Instance)
            .Select(m => m.Name)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToArray();
        Assert.Equal(["DispatchOnceAsync", "ReceiveAsync"], publicInterfaceMembers);

        var publicExtensionMethods = typeof(TelegramRuntimeServiceCollectionExtensions)
            .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .OrderBy(m => m.GetParameters().Length)
            .ToArray();
        Assert.Equal(2, publicExtensionMethods.Length);
        Assert.All(
            publicExtensionMethods,
            method =>
            {
                Assert.Equal("AddTelegramRuntime", method.Name);
                Assert.Equal(typeof(IServiceCollection), method.ReturnType);
            }
        );
        Assert.Equal(
            [typeof(IServiceCollection), typeof(string), typeof(string)],
            publicExtensionMethods[0].GetParameters().Select(p => p.ParameterType).ToArray()
        );
        Assert.Equal(
            [
                typeof(IServiceCollection),
                typeof(string),
                typeof(string),
                typeof(TelegramOrdinaryTextSettings),
            ],
            publicExtensionMethods[1].GetParameters().Select(p => p.ParameterType).ToArray()
        );

        var infrastructureAssembly = typeof(ITelegramRuntime).Assembly;
        var friendAssemblies = infrastructureAssembly
            .GetCustomAttributes<System.Runtime.CompilerServices.InternalsVisibleToAttribute>()
            .Select(a => a.AssemblyName)
            .ToArray();
        Assert.DoesNotContain(
            friendAssemblies,
            name => name.Contains("Api", StringComparison.OrdinalIgnoreCase)
        );
    }

    [Fact]
    public async Task DeriveBotKey_produces_stable_canonical_key_and_redacts_runtime_ToString()
    {
        var key1 = TelegramRuntimeConfiguration.DeriveBotKey(
            TelegramRuntimeTests.validBotToken,
            "botToken"
        );
        var key2 = TelegramRuntimeConfiguration.DeriveBotKey(
            TelegramRuntimeTests.rotatedBotToken,
            "botToken"
        );
        var keyOther = TelegramRuntimeConfiguration.DeriveBotKey(
            TelegramRuntimeTests.otherBotToken,
            "botToken"
        );
        var keyMax = TelegramRuntimeConfiguration.DeriveBotKey(
            $"{long.MaxValue}:synthetic_secret",
            "botToken"
        );

        Assert.Equal(TelegramRuntimeTests.expectedBotKey, key1);
        Assert.Equal(key1, key2);
        Assert.Equal(TelegramRuntimeTests.otherBotKey, keyOther);
        Assert.NotEqual(key1, keyOther);
        Assert.Equal($"telegram:{long.MaxValue}", keyMax);

        await using var harness = new RuntimeHarness();
        var description = harness.Runtime.ToString() ?? string.Empty;
        Assert.DoesNotContain(TelegramRuntimeTests.validBotToken, description);
        Assert.DoesNotContain("synthetic_token-Value_01", description);
        Assert.DoesNotContain(TelegramRuntimeTests.validWebhookSecret, description);
        Assert.DoesNotContain(TelegramRuntimeTests.expectedBotKey, description);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("424242")]
    [InlineData(":secret")]
    [InlineData("424242:")]
    [InlineData("42:42:secret")]
    [InlineData("0:secret")]
    [InlineData("00:secret")]
    [InlineData("0123:secret")]
    [InlineData("00424242:secret")]
    [InlineData("-42:secret")]
    [InlineData("+42:secret")]
    [InlineData("9223372036854775808:secret")]
    [InlineData("99999999999999999999999:secret")]
    [InlineData(" 424242:secret")]
    [InlineData("424242:secret ")]
    [InlineData("424242:bad secret")]
    [InlineData("424242:секрет")]
    [InlineData("١٢٣:secret")]
    public void AddTelegramRuntime_rejects_invalid_bot_token_safely_without_mutating_services(
        string? invalidToken
    )
    {
        var services = new ServiceCollection();
        var initialCount = services.Count;

        var ex = Assert.Throws<ArgumentException>(() =>
            services.AddTelegramRuntime(invalidToken!, TelegramRuntimeTests.validWebhookSecret)
        );

        Assert.Equal(initialCount, services.Count);
        if (!string.IsNullOrWhiteSpace(invalidToken))
        {
            Assert.DoesNotContain(invalidToken, ex.Message, StringComparison.Ordinal);
        }

        Assert.DoesNotContain(
            TelegramRuntimeTests.validWebhookSecret,
            ex.Message,
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" leading")]
    [InlineData("trailing ")]
    [InlineData("has space")]
    [InlineData("has\nnewline")]
    [InlineData("has\rreturn")]
    [InlineData("has\ttab")]
    [InlineData("bad.dot")]
    [InlineData("bad:colon")]
    [InlineData("bad/slash")]
    [InlineData("bad=equals")]
    [InlineData("bad\0nul")]
    [InlineData("nonascii_é")]
    [InlineData("кириллица")]
    public void AddTelegramRuntime_rejects_invalid_webhook_secret_safely_without_mutating_services(
        string? invalidSecret
    )
    {
        var services = new ServiceCollection();
        var initialCount = services.Count;

        var ex = Assert.Throws<ArgumentException>(() =>
            services.AddTelegramRuntime(TelegramRuntimeTests.validBotToken, invalidSecret!)
        );

        Assert.Equal(initialCount, services.Count);
        Assert.DoesNotContain(
            TelegramRuntimeTests.validBotToken,
            ex.Message,
            StringComparison.Ordinal
        );
        if (!string.IsNullOrWhiteSpace(invalidSecret))
        {
            Assert.DoesNotContain(invalidSecret, ex.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AddTelegramRuntime_enforces_webhook_secret_length_bounds()
    {
        var tooLong = new string('a', 257);
        var services = new ServiceCollection();
        var ex = Assert.Throws<ArgumentException>(() =>
            services.AddTelegramRuntime(TelegramRuntimeTests.validBotToken, tooLong)
        );
        Assert.DoesNotContain(tooLong, ex.Message, StringComparison.Ordinal);

        var minValid = new ServiceCollection();
        minValid.AddBrewBotPersistence(TelegramRuntimeTests.unusedConnectionString);
        minValid.AddBrewBotApplication();
        minValid.AddTelegramRuntime(TelegramRuntimeTests.validBotToken, "a");
        Assert.Contains(minValid, d => d.ServiceType == typeof(ITelegramRuntime));

        var maxValidSecret =
            new string('Z', 128) + new string('9', 64) + new string('_', 32) + new string('-', 32);
        Assert.Equal(256, maxValidSecret.Length);
        var maxValid = new ServiceCollection();
        maxValid.AddBrewBotPersistence(TelegramRuntimeTests.unusedConnectionString);
        maxValid.AddBrewBotApplication();
        maxValid.AddTelegramRuntime(TelegramRuntimeTests.validBotToken, maxValidSecret);
        Assert.Contains(maxValid, d => d.ServiceType == typeof(ITelegramRuntime));
    }

    [Fact]
    public void AddTelegramRuntime_rejects_duplicates_and_conflicting_sender_or_actor()
    {
        Assert.Throws<ArgumentNullException>(() =>
            TelegramRuntimeServiceCollectionExtensions.AddTelegramRuntime(
                null!,
                TelegramRuntimeTests.validBotToken,
                TelegramRuntimeTests.validWebhookSecret
            )
        );

        var duplicate = new ServiceCollection();
        duplicate.AddBrewBotPersistence(TelegramRuntimeTests.unusedConnectionString);
        duplicate.AddBrewBotApplication();
        duplicate.AddTelegramRuntime(
            TelegramRuntimeTests.validBotToken,
            TelegramRuntimeTests.validWebhookSecret
        );
        var duplicateEx = Assert.Throws<InvalidOperationException>(() =>
            duplicate.AddTelegramRuntime(
                TelegramRuntimeTests.validBotToken,
                TelegramRuntimeTests.validWebhookSecret
            )
        );
        Assert.DoesNotContain(TelegramRuntimeTests.validBotToken, duplicateEx.Message);
        Assert.DoesNotContain(TelegramRuntimeTests.validWebhookSecret, duplicateEx.Message);

        var existingSingletonSender = new ServiceCollection();
        existingSingletonSender.AddBrewBotPersistence(TelegramRuntimeTests.unusedConnectionString);
        existingSingletonSender.AddBrewBotApplication();
        existingSingletonSender.AddSingleton<ITelegramPlainTextSender>(new FakeSender());
        var singletonCount = existingSingletonSender.Count;
        Assert.Throws<InvalidOperationException>(() =>
            existingSingletonSender.AddTelegramRuntime(
                TelegramRuntimeTests.validBotToken,
                TelegramRuntimeTests.validWebhookSecret
            )
        );
        Assert.Equal(singletonCount, existingSingletonSender.Count);

        var existingScopedSender = new ServiceCollection();
        existingScopedSender.AddBrewBotPersistence(TelegramRuntimeTests.unusedConnectionString);
        existingScopedSender.AddBrewBotApplication();
        existingScopedSender.AddScoped<ITelegramPlainTextSender, FakeSender>();
        var scopedCount = existingScopedSender.Count;
        Assert.Throws<InvalidOperationException>(() =>
            existingScopedSender.AddTelegramRuntime(
                TelegramRuntimeTests.validBotToken,
                TelegramRuntimeTests.validWebhookSecret
            )
        );
        Assert.Equal(scopedCount, existingScopedSender.Count);

        var existingActor = new ServiceCollection();
        existingActor.AddBrewBotPersistence(TelegramRuntimeTests.unusedConnectionString);
        existingActor.AddBrewBotApplication();
        existingActor.AddScoped<IApplicationActorContext, DummyActorContext>();
        var actorCount = existingActor.Count;
        Assert.Throws<InvalidOperationException>(() =>
            existingActor.AddTelegramRuntime(
                TelegramRuntimeTests.validBotToken,
                TelegramRuntimeTests.validWebhookSecret
            )
        );
        Assert.Equal(actorCount, existingActor.Count);

        var existingSlash = new ServiceCollection();
        existingSlash.AddBrewBotPersistence(TelegramRuntimeTests.unusedConnectionString);
        existingSlash.AddBrewBotApplication();
        existingSlash.AddTelegramSlashReads();
        var slashCount = existingSlash.Count;
        Assert.Throws<InvalidOperationException>(() =>
            existingSlash.AddTelegramRuntime(
                TelegramRuntimeTests.validBotToken,
                TelegramRuntimeTests.validWebhookSecret
            )
        );
        Assert.Equal(slashCount, existingSlash.Count);
    }

    [Fact]
    public async Task Production_di_graph_is_opt_in_validates_scopes_and_disposes_sender()
    {
        var baseServices = new ServiceCollection();
        baseServices.AddBrewBotPersistence(TelegramRuntimeTests.unusedConnectionString);
        baseServices.AddBrewBotApplication();
        Assert.DoesNotContain(baseServices, d => d.ServiceType == typeof(ITelegramRuntime));
        Assert.DoesNotContain(baseServices, d => d.ServiceType == typeof(ITelegramPlainTextSender));
        Assert.DoesNotContain(baseServices, d => d.ServiceType == typeof(IApplicationActorContext));

        var services = new ServiceCollection();
        services.AddBrewBotPersistence(TelegramRuntimeTests.unusedConnectionString);
        services.AddBrewBotApplication();
        services.AddTelegramRuntime(
            TelegramRuntimeTests.validBotToken,
            TelegramRuntimeTests.validWebhookSecret
        );

        Assert.DoesNotContain(
            services,
            d =>
                d.ServiceType.FullName?.Contains("IHostedService", StringComparison.Ordinal) == true
        );
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IInventoryTextTurnModel));

        ITelegramPlainTextSender sender;
        await using (
            var provider = services.BuildServiceProvider(
                new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
            )
        )
        {
            var runtime1 = provider.GetRequiredService<ITelegramRuntime>();
            var runtime2 = provider.GetRequiredService<ITelegramRuntime>();
            Assert.IsType<TelegramRuntime>(runtime1);
            Assert.Same(runtime1, runtime2);

            sender = provider.GetRequiredService<ITelegramPlainTextSender>();
            Assert.IsType<TelegramPlainTextSender>(sender);
            Assert.Same(sender, provider.GetRequiredService<ITelegramPlainTextSender>());
        }

        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            sender.SendPlainTextAsync(
                new TelegramPlainTextSendRequest(TelegramRuntimeTests.expectedBotKey, 777L, "hello")
                {
                    CorrelationId = Guid.NewGuid(),
                }
            )
        );
    }

    [Fact]
    public async Task ReceiveAsync_rejects_missing_duplicate_and_mismatched_headers_without_reading_body_or_scope()
    {
        await using var harness = new RuntimeHarness();
        var hostileHeaders = new string?[]
        {
            null,
            "",
            $" {TelegramRuntimeTests.validWebhookSecret}",
            $"{TelegramRuntimeTests.validWebhookSecret} ",
            TelegramRuntimeTests.validWebhookSecret.ToUpperInvariant(),
            TelegramRuntimeTests.validWebhookSecret.ToLowerInvariant(),
            new string('x', TelegramRuntimeTests.validWebhookSecret.Length),
            $"{TelegramRuntimeTests.validWebhookSecret}x",
            new string('é', TelegramRuntimeTests.validWebhookSecret.Length),
            new string('A', 200_000),
        };

        foreach (var header in hostileHeaders)
        {
            var stream = new GuardedBodyStream();
            var outcome = await harness.Runtime.ReceiveAsync(header, stream);

            Assert.Equal(TelegramRuntimeReceiveOutcome.Forbidden, outcome);
            Assert.Equal(0, stream.ReadCalls);
            Assert.Equal(0, stream.LengthCalls);
            Assert.Equal(0, stream.PositionCalls);
            Assert.Equal(0, stream.CanSeekCalls);
            Assert.Equal(0, stream.DisposeCalls);
        }

        Assert.Equal(0, harness.InboxReceiver.Calls);
        Assert.Equal(0, harness.Sender.Calls);
    }

    [Fact]
    public async Task ReceiveAsync_reads_partial_non_seekable_chunks_with_bounded_buffers_and_never_disposes_stream()
    {
        await using var harness = new RuntimeHarness();
        var bytes = Encoding.UTF8.GetBytes(TelegramRuntimeTests.validPrivateTextJson);
        var stream = new ChunkedNonSeekableStream(bytes, maxBytesPerRead: 7);

        var outcome = await harness.Runtime.ReceiveAsync(
            TelegramRuntimeTests.validWebhookSecret,
            stream
        );

        Assert.Equal(TelegramRuntimeReceiveOutcome.Stored, outcome);
        Assert.Equal(1, harness.InboxReceiver.Calls);
        Assert.Equal(
            TelegramRuntimeTests.expectedBotKey,
            harness.InboxReceiver.LastRequest?.BotKey
        );
        Assert.Equal(101L, harness.InboxReceiver.LastRequest?.UpdateId);
        Assert.Equal(55L, harness.InboxReceiver.LastRequest?.TelegramMessageId);
        Assert.Equal("/help", harness.InboxReceiver.LastRequest?.Text);
        Assert.Equal(0, stream.DisposeCalls);
        Assert.True(stream.ReadCalls > 1);
        Assert.InRange(stream.MaxRequestedReadLength, 1, 16 * 1024);
        Assert.Equal(0, harness.Sender.Calls);
    }

    [Fact]
    public async Task ReceiveAsync_accepts_exact_1MiB_and_rejects_1MiB_plus_1_without_persisting_or_disposing()
    {
        await using var harness = new RuntimeHarness();
        var baseJson = Encoding.UTF8.GetBytes(TelegramRuntimeTests.validPrivateTextJson);
        var exactOneMiB = new byte[1024 * 1024];
        Array.Copy(baseJson, exactOneMiB, baseJson.Length);
        Array.Fill(exactOneMiB, (byte)' ', baseJson.Length, exactOneMiB.Length - baseJson.Length);

        var exactStream = new ChunkedNonSeekableStream(exactOneMiB, maxBytesPerRead: 32 * 1024);
        var exactOutcome = await harness.Runtime.ReceiveAsync(
            TelegramRuntimeTests.validWebhookSecret,
            exactStream
        );

        Assert.Equal(TelegramRuntimeReceiveOutcome.Stored, exactOutcome);
        Assert.Equal(1, harness.InboxReceiver.Calls);
        Assert.Equal(0, exactStream.DisposeCalls);
        Assert.InRange(exactStream.MaxRequestedReadLength, 1, 16 * 1024);

        var oversized = new byte[(1024 * 1024) + 500];
        Array.Copy(exactOneMiB, oversized, exactOneMiB.Length);
        Array.Fill(oversized, (byte)' ', exactOneMiB.Length, oversized.Length - exactOneMiB.Length);

        var oversizedStream = new ChunkedNonSeekableStream(oversized, maxBytesPerRead: 32 * 1024);
        var oversizedOutcome = await harness.Runtime.ReceiveAsync(
            TelegramRuntimeTests.validWebhookSecret,
            oversizedStream
        );

        Assert.Equal(TelegramRuntimeReceiveOutcome.TooLarge, oversizedOutcome);
        Assert.Equal((1024 * 1024) + 1, oversizedStream.TotalBytesReturned);
        Assert.Equal(1, harness.InboxReceiver.Calls);
        Assert.Equal(0, oversizedStream.DisposeCalls);
    }

    [Fact]
    public async Task ReceiveAsync_maps_duplicate_to_stored_and_invalid_or_unsupported_to_ignored()
    {
        await using var harness = new RuntimeHarness();
        harness.InboxReceiver.NextInserted = false;

        var validBytes = Encoding.UTF8.GetBytes(TelegramRuntimeTests.validPrivateTextJson);
        var dupOutcome = await harness.Runtime.ReceiveAsync(
            TelegramRuntimeTests.validWebhookSecret,
            new MemoryStream(validBytes)
        );
        Assert.Equal(TelegramRuntimeReceiveOutcome.Stored, dupOutcome);
        Assert.Equal(1, harness.InboxReceiver.Calls);

        var ignoredPayloads = new[]
        {
            "",
            "{invalid json",
            "{\"update_id\":1,\"message\":{\"message_id\":1,\"from\":{\"id\":1,\"is_bot\":false},\"chat\":{\"id\":-100,\"type\":\"group\"},\"text\":\"/help\"}}",
            "{\"update_id\":1,\"edited_message\":{\"message_id\":1,\"from\":{\"id\":1,\"is_bot\":false},\"chat\":{\"id\":1,\"type\":\"private\"},\"text\":\"/help\"}}",
            "{\"update_id\":1,\"message\":{\"message_id\":1,\"from\":{\"id\":1,\"is_bot\":true},\"chat\":{\"id\":1,\"type\":\"private\"},\"text\":\"/help\"}}",
        };

        foreach (var payload in ignoredPayloads)
        {
            var outcome = await harness.Runtime.ReceiveAsync(
                TelegramRuntimeTests.validWebhookSecret,
                new MemoryStream(Encoding.UTF8.GetBytes(payload))
            );
            Assert.Equal(TelegramRuntimeReceiveOutcome.Ignored, outcome);
        }

        Assert.Equal(1, harness.InboxReceiver.Calls);
        Assert.Equal(0, harness.Sender.Calls);
    }

    [Fact]
    public async Task ReceiveAsync_propagates_cancellation_and_storage_failures()
    {
        await using var harness = new RuntimeHarness();
        using var canceledCts = new CancellationTokenSource();
        canceledCts.Cancel();

        var guarded = new GuardedBodyStream();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            harness.Runtime.ReceiveAsync(
                TelegramRuntimeTests.validWebhookSecret,
                guarded,
                canceledCts.Token
            )
        );
        Assert.Equal(0, guarded.ReadCalls);
        Assert.Equal(0, guarded.DisposeCalls);

        harness.InboxReceiver.ExceptionToThrow = new InvalidOperationException("storage failed");
        var validBytes = Encoding.UTF8.GetBytes(TelegramRuntimeTests.validPrivateTextJson);
        var stream = new ChunkedNonSeekableStream(validBytes, maxBytesPerRead: validBytes.Length);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Runtime.ReceiveAsync(TelegramRuntimeTests.validWebhookSecret, stream)
        );
        Assert.Equal("storage failed", ex.Message);
        Assert.Equal(0, stream.DisposeCalls);
    }

    [Fact]
    public async Task ReceiveAsync_rejects_invalid_stream_read_counts()
    {
        await using var harness = new RuntimeHarness();
        var negativeStream = new InvalidCountStream(returnedCount: -1);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Runtime.ReceiveAsync(TelegramRuntimeTests.validWebhookSecret, negativeStream)
        );

        var oversizedCountStream = new InvalidCountStream(returnedCount: 64 * 1024);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            harness.Runtime.ReceiveAsync(
                TelegramRuntimeTests.validWebhookSecret,
                oversizedCountStream
            )
        );
    }

    [Fact]
    public async Task DispatchOnceAsync_uses_bounded_batch_8_lease_2m_stable_key_and_independent_cursors()
    {
        await using var harness = new RuntimeHarness();

        var inboxPage1 = Enumerable
            .Range(1, 8)
            .Select(i => new TelegramDispatchCandidate(
                Guid.NewGuid(),
                Guid.NewGuid(),
                TelegramRuntimeTests.baseUtc.AddSeconds(i)
            ))
            .ToArray();
        var replyPage1 = new[]
        {
            new TelegramDispatchCandidate(
                Guid.NewGuid(),
                Guid.NewGuid(),
                TelegramRuntimeTests.baseUtc.AddSeconds(10)
            ),
        };
        harness.Discovery.NextInbox = inboxPage1;
        harness.Discovery.NextReply = replyPage1;

        var first = await harness.Runtime.DispatchOnceAsync();
        Assert.Equal(TelegramRuntimeDispatchOutcome.Healthy, first);
        Assert.Equal(TelegramRuntimeTests.expectedBotKey, harness.Discovery.LastInboxBotKey);
        Assert.Equal(TelegramRuntimeTests.expectedBotKey, harness.Discovery.LastReplyBotKey);
        Assert.Equal(8, harness.Discovery.LastInboxBatchSize);
        Assert.Equal(8, harness.Discovery.LastReplyBatchSize);
        Assert.Null(harness.Discovery.LastInboxAfter);
        Assert.Null(harness.Discovery.LastReplyAfter);
        Assert.Equal(TimeSpan.FromMinutes(2), harness.ClaimRepo.LastLeaseDuration);
        Assert.Equal(TimeSpan.FromMinutes(2), harness.DeliveryStore.LastLeaseDuration);
        Assert.Equal(TelegramRuntimeTests.expectedBotKey, harness.ClaimRepo.LastBotKey);
        Assert.Equal(TelegramRuntimeTests.expectedBotKey, harness.DeliveryStore.LastBotKey);

        var replyFullPage = Enumerable
            .Range(1, 8)
            .Select(i => new TelegramDispatchCandidate(
                Guid.NewGuid(),
                Guid.NewGuid(),
                TelegramRuntimeTests.baseUtc.AddSeconds(20 + i)
            ))
            .ToArray();
        harness.Discovery.NextInbox =
        [
            new TelegramDispatchCandidate(
                Guid.NewGuid(),
                Guid.NewGuid(),
                TelegramRuntimeTests.baseUtc.AddSeconds(9)
            ),
        ];
        harness.Discovery.NextReply = replyFullPage;

        var second = await harness.Runtime.DispatchOnceAsync();
        Assert.Equal(TelegramRuntimeDispatchOutcome.Healthy, second);
        Assert.Equal(
            new TelegramDispatchCursor(inboxPage1[^1].CreatedAtUtc, inboxPage1[^1].QueueId),
            harness.Discovery.LastInboxAfter
        );
        Assert.Null(harness.Discovery.LastReplyAfter);

        harness.Discovery.NextInbox = [];
        harness.Discovery.NextReply = [];
        var third = await harness.Runtime.DispatchOnceAsync();
        Assert.Equal(TelegramRuntimeDispatchOutcome.Healthy, third);
        Assert.Null(harness.Discovery.LastInboxAfter);
        Assert.Equal(
            new TelegramDispatchCursor(replyFullPage[^1].CreatedAtUtc, replyFullPage[^1].QueueId),
            harness.Discovery.LastReplyAfter
        );
    }

    [Fact]
    public async Task DispatchOnceAsync_rejects_overlap_and_releases_on_cancel_and_exception()
    {
        await using var harness = new RuntimeHarness();
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        harness.Discovery.OnReadInbox = async ct =>
        {
            entered.SetResult();
            await release.Task.WaitAsync(ct);
            return [];
        };

        var runningTask = harness.Runtime.DispatchOnceAsync();
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var overlapOutcome = await harness.Runtime.DispatchOnceAsync();
        Assert.Equal(TelegramRuntimeDispatchOutcome.Busy, overlapOutcome);
        Assert.Equal(1, harness.Discovery.InboxCalls);

        release.SetResult();
        Assert.Equal(TelegramRuntimeDispatchOutcome.Healthy, await runningTask);

        using var cts = new CancellationTokenSource();
        var cancelEntered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        harness.Discovery.OnReadInbox = async ct =>
        {
            cancelEntered.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return [];
        };
        var cancelTask = harness.Runtime.DispatchOnceAsync(cts.Token);
        await cancelEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelTask);

        harness.Discovery.OnReadInbox = null;
        harness.Discovery.InboxException = null;
        var recovered = await harness.Runtime.DispatchOnceAsync();
        Assert.Equal(TelegramRuntimeDispatchOutcome.Healthy, recovered);
    }

    [Fact]
    public async Task DispatchOnceAsync_reports_degraded_for_discovery_item_ambiguous_and_retry_outcomes_and_recovers()
    {
        await using var harness = new RuntimeHarness();
        var fullInbox = Enumerable
            .Range(1, 8)
            .Select(i => new TelegramDispatchCandidate(
                Guid.NewGuid(),
                Guid.NewGuid(),
                TelegramRuntimeTests.baseUtc.AddSeconds(i)
            ))
            .ToArray();
        harness.Discovery.NextInbox = fullInbox;
        harness.Discovery.NextReply = [];
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await harness.Runtime.DispatchOnceAsync()
        );
        var savedCursor = new TelegramDispatchCursor(
            fullInbox[^1].CreatedAtUtc,
            fullInbox[^1].QueueId
        );

        harness.Discovery.InboxException = new InvalidOperationException("db down");
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Degraded,
            await harness.Runtime.DispatchOnceAsync()
        );
        Assert.Equal(savedCursor, harness.Discovery.LastInboxAfter);

        harness.Discovery.InboxException = null;
        harness.Discovery.NextInbox = [];
        harness.Discovery.ReplyException = new InvalidOperationException("db down");
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Degraded,
            await harness.Runtime.DispatchOnceAsync()
        );

        harness.Discovery.ReplyException = null;
        harness.Discovery.NextInbox =
        [
            new TelegramDispatchCandidate(
                Guid.NewGuid(),
                Guid.NewGuid(),
                TelegramRuntimeTests.baseUtc.AddSeconds(30)
            ),
        ];
        harness.ClaimRepo.ExceptionToThrow = new InvalidOperationException("claim failed");
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Degraded,
            await harness.Runtime.DispatchOnceAsync()
        );

        harness.ClaimRepo.ExceptionToThrow = null;
        harness.Discovery.NextInbox = [];
        harness.Discovery.NextReply =
        [
            new TelegramDispatchCandidate(
                Guid.NewGuid(),
                Guid.NewGuid(),
                TelegramRuntimeTests.baseUtc.AddSeconds(40)
            ),
        ];
        harness.DeliveryStore.ExceptionToThrow = new InvalidOperationException("delivery failed");
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Degraded,
            await harness.Runtime.DispatchOnceAsync()
        );

        harness.DeliveryStore.ExceptionToThrow = null;
        harness.DeliveryStore.ReadyToSend = true;
        harness.Sender.NextResult = new TelegramPlainTextSendResult(
            TelegramPlainTextSendStatus.Ambiguous,
            null
        );
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Degraded,
            await harness.Runtime.DispatchOnceAsync()
        );

        harness.Sender.NextResult = new TelegramPlainTextSendResult(
            TelegramPlainTextSendStatus.RetryableNotSent,
            null
        );
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Degraded,
            await harness.Runtime.DispatchOnceAsync()
        );

        harness.DeliveryStore.ReadyToSend = false;
        harness.Discovery.NextInbox = [];
        harness.Discovery.NextReply = [];
        Assert.Equal(
            TelegramRuntimeDispatchOutcome.Healthy,
            await harness.Runtime.DispatchOnceAsync()
        );
    }

    private sealed class RuntimeHarness : IAsyncDisposable
    {
        private readonly ServiceProvider provider;

        public RuntimeHarness(string botToken = TelegramRuntimeTests.validBotToken)
        {
            var services = new ServiceCollection();
            services.AddSingleton<TimeProvider>(new FixedClock(TelegramRuntimeTests.baseUtc));
            services.AddBrewBotPersistence(TelegramRuntimeTests.unusedConnectionString);
            services.AddBrewBotApplication();
            services.AddTelegramRuntime(botToken, TelegramRuntimeTests.validWebhookSecret);

            this.InboxReceiver = new FakeInboxReceiver();
            this.Discovery = new FakeDiscoveryReader();
            this.ClaimRepo = new FakeClaimRepository();
            this.DeliveryStore = new FakeReplyDeliveryStore();
            this.Sender = new FakeSender();

            services.Replace(ServiceDescriptor.Singleton<ITelegramPlainTextSender>(this.Sender));
            services.Replace(
                ServiceDescriptor.Scoped<ITelegramInboxReceiver>(_ => this.InboxReceiver)
            );
            services.Replace(
                ServiceDescriptor.Scoped<ITelegramDispatchCandidateReader>(_ => this.Discovery)
            );
            services.Replace(
                ServiceDescriptor.Scoped<ITelegramInboxClaimRepository>(_ => this.ClaimRepo)
            );
            services.Replace(
                ServiceDescriptor.Scoped<ITelegramReplyDeliveryStore>(_ => this.DeliveryStore)
            );

            this.provider = services.BuildServiceProvider(
                new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
            );
            this.Runtime = this.provider.GetRequiredService<ITelegramRuntime>();
        }

        public ITelegramRuntime Runtime { get; }
        public FakeInboxReceiver InboxReceiver { get; }
        public FakeDiscoveryReader Discovery { get; }
        public FakeClaimRepository ClaimRepo { get; }
        public FakeReplyDeliveryStore DeliveryStore { get; }
        public FakeSender Sender { get; }

        public ValueTask DisposeAsync() => this.provider.DisposeAsync();
    }

    private sealed class FixedClock : TimeProvider
    {
        private readonly DateTimeOffset nowUtc;

        public FixedClock(DateTimeOffset nowUtc)
        {
            this.nowUtc = nowUtc;
        }

        public override DateTimeOffset GetUtcNow() => this.nowUtc;
    }

    private sealed class DummyActorContext : IApplicationActorContext
    {
        public Guid UserId => Guid.NewGuid();
        public bool CanMutateDomain => false;
    }

    private sealed class FakeSender : ITelegramPlainTextSender
    {
        public int Calls { get; private set; }
        public TelegramPlainTextSendResult NextResult { get; set; } =
            new(TelegramPlainTextSendStatus.Sent, 12345L);

        public Task<TelegramPlainTextSendResult> SendPlainTextAsync(
            TelegramPlainTextSendRequest request,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.Calls++;
            return Task.FromResult(this.NextResult);
        }
    }

    private sealed class FakeInboxReceiver : ITelegramInboxReceiver
    {
        public int Calls { get; private set; }
        public bool NextInserted { get; set; } = true;
        public TelegramInboxReceiveRequest? LastRequest { get; private set; }
        public Exception? ExceptionToThrow { get; set; }

        public Task<TelegramInboxReceiveReceipt> ReceiveAsync(
            TelegramInboxReceiveRequest request,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.Calls++;
            this.LastRequest = request;
            if (this.ExceptionToThrow is not null)
            {
                throw this.ExceptionToThrow;
            }

            return Task.FromResult(
                new TelegramInboxReceiveReceipt(Guid.NewGuid(), this.NextInserted)
            );
        }
    }

    private sealed class FakeDiscoveryReader : ITelegramDispatchCandidateReader
    {
        public int InboxCalls { get; private set; }
        public string? LastInboxBotKey { get; private set; }
        public string? LastReplyBotKey { get; private set; }
        public int LastInboxBatchSize { get; private set; }
        public int LastReplyBatchSize { get; private set; }
        public TelegramDispatchCursor? LastInboxAfter { get; private set; }
        public TelegramDispatchCursor? LastReplyAfter { get; private set; }
        public IReadOnlyList<TelegramDispatchCandidate> NextInbox { get; set; } = [];
        public IReadOnlyList<TelegramDispatchCandidate> NextReply { get; set; } = [];
        public Exception? InboxException { get; set; }
        public Exception? ReplyException { get; set; }
        public Func<
            CancellationToken,
            Task<IReadOnlyList<TelegramDispatchCandidate>>
        >? OnReadInbox { get; set; }

        public async Task<IReadOnlyList<TelegramDispatchCandidate>> ReadInboxCandidatesAsync(
            string botKey,
            DateTimeOffset asOfUtc,
            int maxCount,
            TelegramDispatchCursor? after = null,
            CancellationToken cancellationToken = default
        )
        {
            _ = asOfUtc;
            this.InboxCalls++;
            this.LastInboxBotKey = botKey;
            this.LastInboxBatchSize = maxCount;
            this.LastInboxAfter = after;
            cancellationToken.ThrowIfCancellationRequested();

            if (this.OnReadInbox is not null)
            {
                return await this.OnReadInbox(cancellationToken);
            }

            if (this.InboxException is not null)
            {
                throw this.InboxException;
            }

            return this.NextInbox;
        }

        public Task<IReadOnlyList<TelegramDispatchCandidate>> ReadReplyCandidatesAsync(
            string botKey,
            DateTimeOffset asOfUtc,
            int maxCount,
            TelegramDispatchCursor? after = null,
            CancellationToken cancellationToken = default
        )
        {
            _ = asOfUtc;
            this.LastReplyBotKey = botKey;
            this.LastReplyBatchSize = maxCount;
            this.LastReplyAfter = after;
            cancellationToken.ThrowIfCancellationRequested();

            if (this.ReplyException is not null)
            {
                throw this.ReplyException;
            }

            return Task.FromResult(this.NextReply);
        }
    }

    private sealed class FakeClaimRepository : ITelegramInboxClaimRepository
    {
        public string? LastBotKey { get; private set; }
        public TimeSpan? LastLeaseDuration { get; private set; }
        public Exception? ExceptionToThrow { get; set; }

        public Task<TelegramInboxLeaseFence?> TryClaimAsync(
            string botKey,
            Guid inboxId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default
        )
        {
            _ = inboxId;
            cancellationToken.ThrowIfCancellationRequested();
            this.LastBotKey = botKey;
            this.LastLeaseDuration = leaseDuration;
            if (this.ExceptionToThrow is not null)
            {
                throw this.ExceptionToThrow;
            }

            return Task.FromResult<TelegramInboxLeaseFence?>(null);
        }
    }

    private sealed class FakeReplyDeliveryStore : ITelegramReplyDeliveryStore
    {
        public string? LastBotKey { get; private set; }
        public TimeSpan? LastLeaseDuration { get; private set; }
        public bool ReadyToSend { get; set; }
        public Exception? ExceptionToThrow { get; set; }

        public Task<TelegramReplyDeliveryLeaseFence?> TryClaimAsync(
            string botKey,
            Guid messageId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            this.LastBotKey = botKey;
            this.LastLeaseDuration = leaseDuration;
            if (this.ExceptionToThrow is not null)
            {
                throw this.ExceptionToThrow;
            }

            if (!this.ReadyToSend)
            {
                return Task.FromResult<TelegramReplyDeliveryLeaseFence?>(null);
            }

            return Task.FromResult<TelegramReplyDeliveryLeaseFence?>(
                new TelegramReplyDeliveryLeaseFence(
                    messageId,
                    1L,
                    Guid.NewGuid(),
                    TelegramRuntimeTests.baseUtc.AddMinutes(2)
                )
            );
        }

        public Task<TelegramReplyDeliveryReadResult> ReadForSendAsync(
            string botKey,
            TelegramReplyDeliveryLeaseFence fence,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!this.ReadyToSend)
            {
                return Task.FromResult(
                    new TelegramReplyDeliveryReadResult(
                        TelegramReplyDeliveryReadStatus.Unavailable,
                        null
                    )
                );
            }

            return Task.FromResult(
                new TelegramReplyDeliveryReadResult(
                    TelegramReplyDeliveryReadStatus.Ready,
                    new TelegramReplyDeliverySnapshot(
                        botKey,
                        fence,
                        Guid.NewGuid(),
                        777L,
                        777L,
                        "ok"
                    )
                )
            );
        }

        public Task<bool> TrySuppressAsync(
            string botKey,
            TelegramReplyDeliveryLeaseFence fence,
            CancellationToken cancellationToken = default
        )
        {
            _ = botKey;
            _ = fence;
            _ = cancellationToken;
            return Task.FromResult(true);
        }

        public Task<bool> TryMarkSentAsync(
            string botKey,
            TelegramReplyDeliveryLeaseFence fence,
            long telegramMessageId,
            CancellationToken cancellationToken = default
        )
        {
            _ = botKey;
            _ = fence;
            _ = telegramMessageId;
            _ = cancellationToken;
            return Task.FromResult(true);
        }

        public Task<bool> TryReleaseForRetryAsync(
            string botKey,
            TelegramReplyDeliveryLeaseFence fence,
            CancellationToken cancellationToken = default
        )
        {
            _ = botKey;
            _ = fence;
            _ = cancellationToken;
            return Task.FromResult(true);
        }
    }

    private sealed class GuardedBodyStream : Stream
    {
        public int ReadCalls { get; private set; }
        public int LengthCalls { get; private set; }
        public int PositionCalls { get; private set; }
        public int CanSeekCalls { get; private set; }
        public int DisposeCalls { get; private set; }

        public override bool CanRead => true;

        public override bool CanSeek
        {
            get
            {
                this.CanSeekCalls++;
                return false;
            }
        }

        public override bool CanWrite => false;

        public override long Length
        {
            get
            {
                this.LengthCalls++;
                throw new NotSupportedException("Length should not be queried.");
            }
        }

        public override long Position
        {
            get
            {
                this.PositionCalls++;
                throw new NotSupportedException("Position should not be queried.");
            }
            set => throw new NotSupportedException();
        }

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            this.ReadCalls++;
            throw new InvalidOperationException("Body stream should not be read.");
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            this.ReadCalls++;
            throw new InvalidOperationException("Body stream should not be read.");
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            this.DisposeCalls++;
            base.Dispose(disposing);
        }
    }

    private sealed class ChunkedNonSeekableStream : Stream
    {
        private readonly byte[] data;
        private readonly int maxBytesPerRead;
        private int offset;

        public ChunkedNonSeekableStream(byte[] data, int maxBytesPerRead)
        {
            this.data = data;
            this.maxBytesPerRead = maxBytesPerRead;
        }

        public int ReadCalls { get; private set; }
        public int DisposeCalls { get; private set; }
        public int MaxRequestedReadLength { get; private set; }
        public int TotalBytesReturned { get; private set; }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) =>
            this.ReadCore(buffer.AsSpan(offset, count));

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(this.ReadCore(buffer.Span));
        }

        private int ReadCore(Span<byte> destination)
        {
            this.ReadCalls++;
            if (destination.Length > this.MaxRequestedReadLength)
            {
                this.MaxRequestedReadLength = destination.Length;
            }

            var remaining = this.data.Length - this.offset;
            if (remaining <= 0)
            {
                return 0;
            }

            var count = Math.Min(Math.Min(destination.Length, this.maxBytesPerRead), remaining);
            this.data.AsSpan(this.offset, count).CopyTo(destination);
            this.offset += count;
            this.TotalBytesReturned += count;
            return count;
        }

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            this.DisposeCalls++;
            base.Dispose(disposing);
        }
    }

    private sealed class InvalidCountStream : Stream
    {
        private readonly int returnedCount;

        public InvalidCountStream(int returnedCount)
        {
            this.returnedCount = returnedCount;
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) => this.returnedCount;

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(this.returnedCount);

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }
}
