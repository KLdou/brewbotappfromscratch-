using System.Text;
using System.Text.Json;
using BrewBotApp.Infrastructure.Telegram;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramSendMessageCodecTests
{
    private const string botKey = "internal-bot-fixture";
    private const long chatId = 4294967297L;
    private const long messageId = 4294967298L;
    private const string plainText =
        "  Пиво 🍺\n<bold> *plain* \"quoted\" \\ https://example.com  ";
    private const string successfulEnvelope = """
        {"ok":true,"result":{"message_id":4294967298,"chat":{"type":"private","id":4294967297}}}
        """;

    private static readonly Guid correlationId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeee");

    [Fact]
    public void Encode_emits_only_numeric_chat_exact_plain_text_and_disabled_link_preview()
    {
        var body = TelegramSendMessageCodec.Encode(CreateRequest());

        Assert.NotEmpty(body);
        using var json = JsonDocument.Parse(body);
        var root = json.RootElement;
        Assert.Equal(
            new[] { "chat_id", "link_preview_options", "text" },
            root.EnumerateObject().Select(property => property.Name).Order(StringComparer.Ordinal)
        );
        Assert.Equal(TelegramSendMessageCodecTests.chatId, root.GetProperty("chat_id").GetInt64());
        Assert.Equal(TelegramSendMessageCodecTests.plainText, root.GetProperty("text").GetString());
        var preview = Assert.Single(root.GetProperty("link_preview_options").EnumerateObject());
        Assert.Equal("is_disabled", preview.Name);
        Assert.True(preview.Value.GetBoolean());
        var wire = Encoding.UTF8.GetString(body);
        Assert.DoesNotContain(TelegramSendMessageCodecTests.botKey, wire, StringComparison.Ordinal);
        Assert.DoesNotContain(
            TelegramSendMessageCodecTests.correlationId.ToString("D"),
            wire,
            StringComparison.Ordinal
        );
    }

    [Fact]
    public void Encode_accepts_exact_utf16_limit_with_astral_unicode()
    {
        var text = new string('x', 4094) + "🍺";
        var body = TelegramSendMessageCodec.Encode(CreateRequest() with { PlainText = text });

        Assert.NotEmpty(body);
        using var json = JsonDocument.Parse(body);
        Assert.Equal(text, json.RootElement.GetProperty("text").GetString());
    }

    [Fact]
    public void Encode_rejects_invalid_requests_without_exposing_route_text_or_metadata()
    {
        var valid = CreateRequest();
        var invalid = new[]
        {
            valid with
            {
                BotKey = " secret-padded-key",
            },
            valid with
            {
                BotKey = "secret\0bot",
            },
            valid with
            {
                BotKey = " ",
            },
            valid with
            {
                ChatId = 0L,
            },
            valid with
            {
                ChatId = -4294967297L,
            },
            valid with
            {
                CorrelationId = Guid.Empty,
            },
            valid with
            {
                PlainText = null!,
            },
            valid with
            {
                PlainText = "",
            },
            valid with
            {
                PlainText = " \r\n\t",
            },
            valid with
            {
                PlainText = "secret-body\0rest",
            },
            valid with
            {
                PlainText = "secret-body\uD800",
            },
            valid with
            {
                PlainText = "secret-body\uDC00",
            },
            valid with
            {
                PlainText = "secret-body".PadRight(4095, 'x') + "🍺",
            },
        };

        foreach (var request in invalid)
        {
            var error = Assert.ThrowsAny<ArgumentException>(() =>
                TelegramSendMessageCodec.Encode(request)
            );
            var details = error.ToString();
            Assert.DoesNotContain("secret", details, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(
                TelegramSendMessageCodecTests.botKey,
                details,
                StringComparison.Ordinal
            );
            Assert.DoesNotContain("quoted", details, StringComparison.Ordinal);
            Assert.DoesNotContain("4294967297", details, StringComparison.Ordinal);
            Assert.DoesNotContain(
                TelegramSendMessageCodecTests.correlationId.ToString("D"),
                details,
                StringComparison.Ordinal
            );
        }

        Assert.Throws<ArgumentNullException>(() => TelegramSendMessageCodec.Encode(null!));
    }

    [Theory]
    [InlineData(TelegramSendMessageCodecTests.successfulEnvelope)]
    [InlineData(
        """{"result":{"chat":{"id":4294967297,"unused":[null,{"anything":true}],"type":"pr\u0069vate"},"\u006dessage_id":4294967298,"unused":0},"\u006fk":true,"unknown":0,"unknown":"ignored"}"""
    )]
    public void Decode_returns_sent_only_with_a_bound_private_chat(string envelope)
    {
        var result = Decode(envelope);

        Assert.Equal(TelegramPlainTextSendStatus.Sent, result.Status);
        Assert.Equal(TelegramSendMessageCodecTests.messageId, result.TelegramMessageId);
    }

    [Theory]
    [InlineData(201, TelegramSendMessageCodecTests.chatId)]
    [InlineData(429, TelegramSendMessageCodecTests.chatId)]
    [InlineData(500, TelegramSendMessageCodecTests.chatId)]
    [InlineData(200, 0L)]
    [InlineData(200, -4294967297L)]
    [InlineData(200, 4294967296L)]
    public void Decode_rejects_non_200_status_or_invalid_expected_chat(
        int status,
        long expectedId
    ) =>
        AssertAmbiguous(
            Decode(TelegramSendMessageCodecTests.successfulEnvelope, status, expectedId)
        );

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("""{"ok":true,"result":null}""")]
    [InlineData("""{"ok":true,"result":[]}""")]
    [InlineData(
        """{"ok":"true","result":{"message_id":4294967298,"chat":{"type":"private","id":4294967297}}}"""
    )]
    [InlineData(
        """{"ok":false,"result":{"message_id":4294967298,"chat":{"type":"private","id":4294967297}}}"""
    )]
    [InlineData(
        """{"result":{"message_id":4294967298,"chat":{"type":"private","id":4294967297}}}"""
    )]
    [InlineData(
        """{"ok":true,"error_code":null,"result":{"message_id":4294967298,"chat":{"type":"private","id":4294967297}}}"""
    )]
    [InlineData("""{"ok":false,"error_code":429,"description":"transport-secret"}""")]
    [InlineData("""{"ok":true,"result":{"chat":{"type":"private","id":4294967297}}}""")]
    [InlineData("""{"ok":true,"result":{"message_id":4294967298}}""")]
    [InlineData("""{"ok":true,"result":{"message_id":4294967298,"chat":[]}}""")]
    [InlineData("""{"ok":true,"result":{"message_id":4294967298,"chat":{"id":4294967297}}}""")]
    [InlineData("""{"ok":true,"result":{"message_id":4294967298,"chat":{"type":"private"}}}""")]
    [InlineData(TelegramSendMessageCodecTests.successfulEnvelope + " {}")]
    [InlineData(TelegramSendMessageCodecTests.successfulEnvelope + " /* comment */")]
    public void Decode_returns_redacted_ambiguous_for_invalid_envelopes(string envelope) =>
        AssertAmbiguous(Decode(envelope));

    [Theory]
    [InlineData("0", "4294967297", "\"private\"")]
    [InlineData("-1", "4294967297", "\"private\"")]
    [InlineData("4294967298.0", "4294967297", "\"private\"")]
    [InlineData("4e9", "4294967297", "\"private\"")]
    [InlineData("\"4294967298\"", "4294967297", "\"private\"")]
    [InlineData("9223372036854775808", "4294967297", "\"private\"")]
    [InlineData("4294967298", "4294967297.0", "\"private\"")]
    [InlineData("4294967298", "\"4294967297\"", "\"private\"")]
    [InlineData("4294967298", "-4294967297", "\"private\"")]
    [InlineData("4294967298", "4294967297", "\"group\"")]
    [InlineData("4294967298", "4294967297", "\"Private\"")]
    [InlineData("4294967298", "4294967297", "true")]
    [InlineData("4294967298", "4294967297", "\"\\uD800\"")]
    public void Decode_rejects_invalid_message_and_chat_fields(
        string responseMessageId,
        string responseChatId,
        string chatType
    ) =>
        AssertAmbiguous(
            Decode(
                $$$$"""
                {"ok":true,"result":{"message_id":{{{{responseMessageId}}}},"chat":{"type":{{{{chatType}}}},"id":{{{{responseChatId}}}}}}}
                """
            )
        );

    [Theory]
    [InlineData(
        """{"ok":true,"\u006fk":true,"result":{"message_id":4294967298,"chat":{"type":"private","id":4294967297}}}"""
    )]
    [InlineData(
        """{"ok":true,"result":null,"\u0072esult":{"message_id":4294967298,"chat":{"type":"private","id":4294967297}}}"""
    )]
    [InlineData(
        """{"ok":true,"result":{"message_id":1,"\u006dessage_id":4294967298,"chat":{"type":"private","id":4294967297}}}"""
    )]
    [InlineData(
        """{"ok":true,"result":{"message_id":4294967298,"chat":null,"\u0063hat":{"type":"private","id":4294967297}}}"""
    )]
    [InlineData(
        """{"ok":true,"result":{"message_id":4294967298,"chat":{"type":"group","\u0074ype":"private","id":4294967297}}}"""
    )]
    [InlineData(
        """{"ok":true,"result":{"message_id":4294967298,"chat":{"type":"private","id":1,"\u0069d":4294967297}}}"""
    )]
    public void Decode_rejects_duplicates_of_recognized_keys_even_when_escaped(string envelope) =>
        AssertAmbiguous(Decode(envelope));

    [Fact]
    public void Decode_validates_utf8_even_in_ignored_strings_and_rejects_excessive_depth()
    {
        var invalidUtf8 = Encoding.UTF8.GetBytes(
            TelegramSendMessageCodecTests.successfulEnvelope.Replace(
                "\"ok\":",
                "\"extra\":\"!\",\"ok\":",
                StringComparison.Ordinal
            )
        );
        invalidUtf8[Array.IndexOf(invalidUtf8, (byte)'!')] = 0xFF;

        AssertAmbiguous(
            TelegramSendMessageCodec.Decode(TelegramSendMessageCodecTests.chatId, 200, invalidUtf8)
        );

        var nested = new string('[', 128) + "null" + new string(']', 128);
        var deeplyNested = TelegramSendMessageCodecTests.successfulEnvelope.Insert(
            1,
            $"\"extra\":{nested},"
        );
        AssertAmbiguous(Decode(deeplyNested));
    }

    [Fact]
    public void Decode_accepts_64_kib_and_rejects_one_more_byte_before_parsing()
    {
        var atLimit = TelegramSendMessageCodecTests.successfulEnvelope.PadRight(64 * 1024);

        Assert.Equal(TelegramPlainTextSendStatus.Sent, Decode(atLimit).Status);
        AssertAmbiguous(Decode(atLimit + " "));
    }

    private static TelegramPlainTextSendRequest CreateRequest() =>
        new(
            TelegramSendMessageCodecTests.botKey,
            TelegramSendMessageCodecTests.chatId,
            TelegramSendMessageCodecTests.plainText
        )
        {
            CorrelationId = TelegramSendMessageCodecTests.correlationId,
        };

    private static TelegramPlainTextSendResult Decode(
        string json,
        int status = 200,
        long expectedChatId = TelegramSendMessageCodecTests.chatId
    ) => TelegramSendMessageCodec.Decode(expectedChatId, status, Encoding.UTF8.GetBytes(json));

    private static void AssertAmbiguous(TelegramPlainTextSendResult result)
    {
        Assert.Equal(TelegramPlainTextSendStatus.Ambiguous, result.Status);
        Assert.Null(result.TelegramMessageId);
        Assert.DoesNotContain("transport-secret", result.ToString(), StringComparison.Ordinal);
    }
}
