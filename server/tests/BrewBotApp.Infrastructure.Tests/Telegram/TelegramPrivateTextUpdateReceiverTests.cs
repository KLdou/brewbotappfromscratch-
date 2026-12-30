using System.Reflection;
using System.Text;
using System.Text.Json;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramPrivateTextUpdateReceiverTests
{
    private const string botKey = "brew-bot";
    private const string unusedConnectionString =
        "Host=localhost;Database=unused_update_test;Username=unused";

    private static readonly Guid inboxId = Guid.Parse("55555555-5555-5555-5555-555555555555");

    [Fact]
    public async Task AddTelegramSlashReads_registers_internal_singleton_update_receiver()
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(unusedConnectionString);
        services.AddTelegramSlashReads();

        Assert.DoesNotContain(
            services,
            descriptor => descriptor.ServiceType == typeof(IInventoryTextTurnModel)
        );
        Assert.False(typeof(TelegramPrivateTextUpdateReceiver).IsPublic);

        var ctor = Assert.Single(
            typeof(TelegramPrivateTextUpdateReceiver).GetConstructors(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance
            )
        );
        Assert.Equal(
            [typeof(IServiceScopeFactory)],
            ctor.GetParameters().Select(p => p.ParameterType).ToArray()
        );

        var method = typeof(TelegramPrivateTextUpdateReceiver).GetMethod(
            nameof(TelegramPrivateTextUpdateReceiver.TryReceiveAsync),
            BindingFlags.Public | BindingFlags.Instance
        );
        Assert.NotNull(method);
        Assert.Equal(
            [typeof(string), typeof(ReadOnlyMemory<byte>), typeof(CancellationToken)],
            method.GetParameters().Select(p => p.ParameterType).ToArray()
        );
        Assert.Equal(typeof(Task<TelegramInboxReceiveReceipt?>), method.ReturnType);

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );

        var r1 = provider.GetRequiredService<TelegramPrivateTextUpdateReceiver>();
        var r2 = provider.GetRequiredService<TelegramPrivateTextUpdateReceiver>();
        Assert.Same(r1, r2);
    }

    [Fact]
    public async Task TryReceiveAsync_validates_botKey_and_cancellation_before_creating_scopes()
    {
        var fakeReceiver = new ScriptedInboxReceiver(
            new TelegramInboxReceiveReceipt(inboxId, true)
        );
        var events = new List<string>();
        await using var provider = BuildOfflineProvider(
            fakeReceiver,
            services => services.AddScoped(_ => new ScopeMarker(events))
        );
        var receiver = provider.GetRequiredService<TelegramPrivateTextUpdateReceiver>();
        var validPayload = Utf8(ValidUpdateJson());

        foreach (var badBotKey in new[] { "", " ", " bot", "bot ", "bot\0x" })
        {
            await Assert.ThrowsAsync<ArgumentException>(() =>
                receiver.TryReceiveAsync(badBotKey, validPayload)
            );
        }

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            receiver.TryReceiveAsync(botKey, validPayload, cts.Token)
        );
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            receiver.TryReceiveAsync(botKey, ReadOnlyMemory<byte>.Empty, cts.Token)
        );

        Assert.Equal(0, fakeReceiver.Calls);
        Assert.Empty(events);
    }

    [Fact]
    public async Task TryReceiveAsync_parses_valid_utf8_supplementary_unicode_64bit_ids_and_preserves_whitespace()
    {
        const long maxId = long.MaxValue;
        const string text = "  /status Привет 🍺 \t\n \"quoted\" \\slash  ";
        var json = $$"""
            {
              "update_id": {{maxId}},
              "message": {
                "message_id": {{maxId}},
                "date": 1735578000,
                "from": {
                  "id": {{maxId}},
                  "is_bot": false,
                  "first_name": "Alice",
                  "last_name": "Brewer",
                  "username": "alice_brews",
                  "language_code": "ru",
                  "is_premium": true
                },
                "chat": {
                  "id": {{maxId}},
                  "type": "private",
                  "first_name": "Alice",
                  "last_name": "Brewer",
                  "username": "alice_brews"
                },
                "text": {{JsonSerializer.Serialize(text)}},
                "entities": [{"offset": 2, "length": 7, "type": "bot_command"}],
                "reply_to_message": {
                  "message_id": 12,
                  "from": {"id": 999, "is_bot": true},
                  "chat": {"id": 999, "type": "private"},
                  "text": "nested-reply-must-be-ignored"
                },
                "quote": {
                  "text": "nested-quote-must-be-ignored",
                  "position": 0
                }
              }
            }
            """;

        var expectedReceipt = new TelegramInboxReceiveReceipt(inboxId, true);
        var fakeReceiver = new ScriptedInboxReceiver(expectedReceipt);
        var events = new List<string>();
        await using var provider = BuildOfflineProvider(
            fakeReceiver,
            services =>
            {
                services.AddScoped(_ => new ScopeMarker(events));
                services.Replace(
                    ServiceDescriptor.Scoped<ITelegramInboxReceiver>(
                        sp => new TrackingInboxReceiver(
                            fakeReceiver,
                            events,
                            sp.GetRequiredService<ScopeMarker>()
                        )
                    )
                );
            }
        );

        var receipt = await provider
            .GetRequiredService<TelegramPrivateTextUpdateReceiver>()
            .TryReceiveAsync(botKey, Utf8(json));

        Assert.Equal(expectedReceipt, receipt);
        Assert.Equal(1, fakeReceiver.Calls);
        Assert.Equal(
            new TelegramInboxReceiveRequest(botKey, maxId, maxId, maxId, maxId, text),
            fakeReceiver.LastRequest
        );
        Assert.Equal(["receive-enter", "receive-exit", "scope-disposed"], events);
    }

    [Fact]
    public async Task TryReceiveAsync_accepts_zero_update_id_and_non_duplicate_unicode_escaped_property_names()
    {
        const string json = """
            {
              "\u0075pdate_id": 0,
              "\u006dessage": {
                "message_id": 1,
                "from": { "id": 42, "is_\u0062ot": false },
                "chat": { "id": 42, "\u0074ype": "private" },
                "text": "\uD83C\uDF7A /status"
              }
            }
            """;

        var expectedReceipt = new TelegramInboxReceiveReceipt(inboxId, true);
        var fakeReceiver = new ScriptedInboxReceiver(expectedReceipt);
        await using var provider = BuildOfflineProvider(fakeReceiver);

        var receipt = await provider
            .GetRequiredService<TelegramPrivateTextUpdateReceiver>()
            .TryReceiveAsync(botKey, Utf8(json));

        Assert.Equal(expectedReceipt, receipt);
        Assert.Equal(
            new TelegramInboxReceiveRequest(botKey, 0L, 42L, 42L, 1L, "🍺 /status"),
            fakeReceiver.LastRequest
        );
    }

    [Fact]
    public async Task TryReceiveAsync_accepts_replayed_receipt_without_extra_calls_and_uses_server_botKey()
    {
        var replayedReceipt = new TelegramInboxReceiveReceipt(inboxId, Inserted: false);
        var fakeReceiver = new ScriptedInboxReceiver(replayedReceipt);
        await using var provider = BuildOfflineProvider(fakeReceiver);

        var receipt = await provider
            .GetRequiredService<TelegramPrivateTextUpdateReceiver>()
            .TryReceiveAsync("server-bot-key", Utf8(ValidUpdateJson(updateId: 123L, text: "hi")));

        Assert.Equal(replayedReceipt, receipt);
        Assert.Equal(1, fakeReceiver.Calls);
        Assert.Equal("server-bot-key", fakeReceiver.LastRequest!.BotKey);
    }

    [Fact]
    public async Task TryReceiveAsync_propagates_repository_exceptions_and_cancellation_and_disposes_scope()
    {
        var persistenceError = new InvalidOperationException("db write boom");
        var events = new List<string>();
        var failingReceiver = new ScriptedInboxReceiver(
            new TelegramInboxReceiveReceipt(inboxId, true),
            throwException: persistenceError
        );

        await using (
            var provider = BuildOfflineProvider(
                failingReceiver,
                services =>
                {
                    services.AddScoped(_ => new ScopeMarker(events));
                    services.Replace(
                        ServiceDescriptor.Scoped<ITelegramInboxReceiver>(
                            sp => new TrackingInboxReceiver(
                                failingReceiver,
                                events,
                                sp.GetRequiredService<ScopeMarker>()
                            )
                        )
                    );
                }
            )
        )
        {
            var thrown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
                provider
                    .GetRequiredService<TelegramPrivateTextUpdateReceiver>()
                    .TryReceiveAsync(botKey, Utf8(ValidUpdateJson()))
            );
            Assert.Same(persistenceError, thrown);
            Assert.Equal(1, failingReceiver.Calls);
            Assert.Equal(["receive-enter", "scope-disposed"], events);
        }

        events.Clear();
        using var cts = new CancellationTokenSource();
        var cancelingReceiver = new ScriptedInboxReceiver(
            new TelegramInboxReceiveReceipt(inboxId, true),
            onCall: token =>
            {
                cts.Cancel();
                token.ThrowIfCancellationRequested();
            }
        );

        await using (
            var provider = BuildOfflineProvider(
                cancelingReceiver,
                services =>
                {
                    services.AddScoped(_ => new ScopeMarker(events));
                    services.Replace(
                        ServiceDescriptor.Scoped<ITelegramInboxReceiver>(
                            sp => new TrackingInboxReceiver(
                                cancelingReceiver,
                                events,
                                sp.GetRequiredService<ScopeMarker>()
                            )
                        )
                    );
                }
            )
        )
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                provider
                    .GetRequiredService<TelegramPrivateTextUpdateReceiver>()
                    .TryReceiveAsync(botKey, Utf8(ValidUpdateJson()), cts.Token)
            );
            Assert.Equal(1, cancelingReceiver.Calls);
            Assert.Equal(["receive-enter", "scope-disposed"], events);
        }
    }

    [Theory]
    [MemberData(nameof(InvalidUtf8Payloads))]
    public async Task TryReceiveAsync_returns_null_without_opening_scope_for_invalid_or_unsupported_payloads(
        byte[] payload
    )
    {
        var fakeReceiver = new ScriptedInboxReceiver(
            new TelegramInboxReceiveReceipt(inboxId, true)
        );
        var events = new List<string>();
        await using var provider = BuildOfflineProvider(
            fakeReceiver,
            services => services.AddScoped(_ => new ScopeMarker(events))
        );

        var receipt = await provider
            .GetRequiredService<TelegramPrivateTextUpdateReceiver>()
            .TryReceiveAsync(botKey, payload);

        Assert.Null(receipt);
        Assert.Equal(0, fakeReceiver.Calls);
        Assert.Empty(events);
    }

    public static TheoryData<byte[]> InvalidUtf8Payloads()
    {
        var data = new TheoryData<byte[]>
        {
            // Framing, empty, BOM, comments, trailing data, non-object root
            Array.Empty<byte>(),
            Utf8("   \t\r\n "),
            Utf8("[]"),
            Utf8("null"),
            Utf8("123"),
            Utf8("\"text\""),
            Utf8("true"),
            ConcatBytes([0xEF, 0xBB, 0xBF], Utf8(ValidUpdateJson())),
            Utf8(ValidUpdateJson() + " {}"),
            Utf8(ValidUpdateJson() + " 1"),
            Utf8(ValidUpdateJson() + " trailing"),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi",}}"""
            ),
            Utf8(
                """{/*comment*/"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            // Root exact keys and ambiguous multiple events
            Utf8("""{"update_id":1}"""),
            Utf8(
                """{"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8("""{"update_id":1,"message":null}"""),
            Utf8("""{"update_id":1,"message":[]}"""),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"},"extra":true}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"},"bot_key":"evil"}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"},"edited_message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"edited_message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"channel_post":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8("""{"update_id":1,"callback_query":{"id":"q"}}"""),
            // update_id validation & overflow
            Utf8(
                """{"update_id":-1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":-0,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":9223372036854775808,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1.0,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1e2,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":"1","message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":null,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            // message_id validation & overflow
            Utf8(
                """{"update_id":1,"message":{"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":0,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":-5,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":9223372036854775808,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1.0,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":"1","from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            // chat validation
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":null,"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":0,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":-1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":9223372036854775808,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1.0,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":"1","type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"group"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"supergroup"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"channel"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"Private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":123},"text":"hi"}}"""
            ),
            // from validation & chat.id != from.id
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":null,"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":0,"is_bot":false},"chat":{"id":0,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":-1,"is_bot":false},"chat":{"id":-1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":9223372036854775808,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1.0,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":"1","is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":true},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":"false"},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":0},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":null},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":2,"type":"private"},"text":"hi"}}"""
            ),
            // text validation & nested reply/quote never substituted
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"}}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":null}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":42}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":""}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"   \t\r\n"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi\u0000there"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"caption":"not text"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"reply_to_message":{"text":"/status"}}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"quote":{"text":"/status"}}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"chat":{"id":1,"type":"private"},"text":"/status","reply_to_message":{"from":{"id":1,"is_bot":false}}}}"""
            ),
            // Duplicate decoded property names in all four interpreted objects (literal & escaped)
            Utf8(
                """{"update_id":1,"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"\u0075pdate_id":2,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"},"message":{"message_id":2,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"other"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"message_id":2,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"a","\u0074ext":"b"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"date":1,"date":2,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private","\u0074ype":"group"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private","username":"a","username":"b"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false,"is_bot":true},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"\u0069s_bot":false,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false,"first_name":"a","first_name":"b"},"chat":{"id":1,"type":"private"},"text":"hi"}}"""
            ),
            // Malformed UTF-8 and lone surrogate escapes in consumed fields and property names
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"text":"\uD800"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private\uDC00"},"text":"hi"}}"""
            ),
            Utf8(
                """{"update_id":1,"message":{"message_id":1,"from":{"id":1,"is_bot":false},"chat":{"id":1,"type":"private"},"te\u00x0xt":"hi"}}"""
            ),
            ConcatBytes(
                Utf8(
                    "{\"update_id\":1,\"message\":{\"message_id\":1,\"from\":{\"id\":1,\"is_bot\":false},\"chat\":{\"id\":1,\"type\":\"private\"},\"text\":\"bad "
                ),
                [0xFF, 0xFE],
                Utf8(" \"}}")
            ),
            ConcatBytes(
                Utf8(
                    "{\"update_id\":1,\"message\":{\"message_id\":1,\"from\":{\"id\":1,\"is_bot\":false},\"chat\":{\"id\":1,\"type\":\""
                ),
                [0x80],
                Utf8("\"},\"text\":\"hi\"}}")
            ),
            ConcatBytes(
                Utf8(
                    "{\"update_id\":1,\"message\":{\"message_id\":1,\"from\":{\"id\":1,\"is_bot\":false},\"chat\":{\"id\":1,\"type\":\"private\"},\""
                ),
                [0xFF],
                Utf8("\":1,\"text\":\"hi\"}}")
            ),
        };

        // Every excluded unsupported alternate context on message, including null/false/0 values
        string[] excludedMessageFields =
        [
            "\"sender_chat\":{\"id\":-100,\"type\":\"channel\"}",
            "\"sender_chat\":null",
            "\"business_connection_id\":\"bc_1\"",
            "\"sender_business_bot\":{\"id\":9,\"is_bot\":true}",
            "\"guest_query_id\":\"gq_1\"",
            "\"message_thread_id\":77",
            "\"direct_messages_topic\":{\"topic_id\":1}",
            "\"is_topic_message\":true",
            "\"is_topic_message\":false",
            "\"ephemeral_message_id\":55",
            "\"receiver_user\":{\"id\":1,\"is_bot\":false}",
            "\"edit_date\":1735578001",
            "\"via_bot\":{\"id\":5,\"is_bot\":true}",
            "\"forward_origin\":{\"type\":\"user\",\"date\":1735578000}",
            "\"forward_origin\":null",
            "\"is_from_offline\":true",
            "\"is_from_offline\":false",
        ];

        foreach (var field in excludedMessageFields)
        {
            data.Add(
                Utf8(
                    "{\"update_id\":1,\"message\":{\"message_id\":1,\"from\":{\"id\":1,\"is_bot\":false},\"chat\":{\"id\":1,\"type\":\"private\"},\"text\":\"/status\","
                        + field
                        + "}}"
                )
            );
        }

        return data;
    }

    private static byte[] Utf8(string value) => Encoding.UTF8.GetBytes(value);

    private static byte[] ConcatBytes(params byte[][] parts) =>
        [.. parts.SelectMany(static p => p)];

    private static string ValidUpdateJson(long updateId = 100L, string text = "/status") =>
        "{\"update_id\":"
        + updateId
        + ",\"message\":{\"message_id\":500,\"from\":{\"id\":42,\"is_bot\":false},\"chat\":{\"id\":42,\"type\":\"private\"},\"text\":"
        + JsonSerializer.Serialize(text)
        + "}}";

    private static ServiceProvider BuildOfflineProvider(
        ITelegramInboxReceiver inboxReceiver,
        Action<IServiceCollection>? configure = null
    )
    {
        var services = new ServiceCollection();
        services.AddBrewBotApplication();
        services.AddBrewBotPersistence(unusedConnectionString);
        services.AddTelegramSlashReads();
        services.Replace(ServiceDescriptor.Singleton(inboxReceiver));
        configure?.Invoke(services);
        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    private sealed class ScopeMarker(List<string> events) : IDisposable
    {
        public void Dispose() => events.Add("scope-disposed");
    }

    private sealed class ScriptedInboxReceiver(
        TelegramInboxReceiveReceipt receipt,
        Action<CancellationToken>? onCall = null,
        Exception? throwException = null
    ) : ITelegramInboxReceiver
    {
        public int Calls { get; private set; }

        public TelegramInboxReceiveRequest? LastRequest { get; private set; }

        public Task<TelegramInboxReceiveReceipt> ReceiveAsync(
            TelegramInboxReceiveRequest request,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls++;
            this.LastRequest = request;
            onCall?.Invoke(cancellationToken);
            if (throwException is not null)
            {
                return Task.FromException<TelegramInboxReceiveReceipt>(throwException);
            }

            return Task.FromResult(receipt);
        }
    }

    private sealed class TrackingInboxReceiver(
        ITelegramInboxReceiver inner,
        List<string> events,
        ScopeMarker marker
    ) : ITelegramInboxReceiver
    {
        public async Task<TelegramInboxReceiveReceipt> ReceiveAsync(
            TelegramInboxReceiveRequest request,
            CancellationToken cancellationToken = default
        )
        {
            _ = marker;
            events.Add("receive-enter");
            var result = await inner.ReceiveAsync(request, cancellationToken);
            events.Add("receive-exit");
            return result;
        }
    }
}
