using System.Text;
using BrewBotApp.Infrastructure.Telegram;

namespace BrewBotApp.Infrastructure.Tests.Telegram;

public sealed class TelegramSendMessageStreamTests
{
    private const int maxResponseBytes = 64 * 1024;
    private const long chatId = 4294967297L;
    private const long messageId = 4294967298L;
    private const string successfulEnvelope = """
        {"ok":true,"result":{"message_id":4294967298,"chat":{"type":"private","id":4294967297}}}
        """;

    [Fact]
    public async Task DecodeAsync_throws_for_null_stream()
    {
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            TelegramSendMessageCodec.DecodeAsync(
                TelegramSendMessageStreamTests.chatId,
                200,
                null!,
                CancellationToken.None
            )
        );
    }

    [Fact]
    public async Task DecodeAsync_reads_valid_private_receipt_from_current_position_across_short_reads()
    {
        var prefix = Encoding.UTF8.GetBytes("already-consumed-prefix:");
        var payload = Encoding.UTF8.GetBytes(TelegramSendMessageStreamTests.successfulEnvelope);
        var combined = new byte[prefix.Length + payload.Length];
        prefix.CopyTo(combined, 0);
        payload.CopyTo(combined, prefix.Length);

        var stream = new RecordingAsyncStream(
            combined,
            initialOffset: prefix.Length,
            maxChunkSize: 7
        );
        using var cts = new CancellationTokenSource();

        var result = await TelegramSendMessageCodec.DecodeAsync(
            TelegramSendMessageStreamTests.chatId,
            200,
            stream,
            cts.Token
        );

        Assert.Equal(TelegramPlainTextSendStatus.Sent, result.Status);
        Assert.Equal(TelegramSendMessageStreamTests.messageId, result.TelegramMessageId);
        Assert.True(stream.ReadAsyncCalls > 1);
        Assert.Equal(payload.Length, stream.TotalBytesRead);
        Assert.All(stream.ObservedTokens, token => Assert.Equal(cts.Token, token));
        AssertStreamOwnershipPreserved(stream);
    }

    [Fact]
    public async Task DecodeAsync_accepts_exact_64_kib_padded_with_json_whitespace_at_eof()
    {
        var payload = Encoding.UTF8.GetBytes(
            TelegramSendMessageStreamTests.successfulEnvelope.PadRight(
                TelegramSendMessageStreamTests.maxResponseBytes
            )
        );
        Assert.Equal(TelegramSendMessageStreamTests.maxResponseBytes, payload.Length);

        var stream = new RecordingAsyncStream(payload, maxChunkSize: 16 * 1024);

        var result = await TelegramSendMessageCodec.DecodeAsync(
            TelegramSendMessageStreamTests.chatId,
            200,
            stream,
            CancellationToken.None
        );

        Assert.Equal(TelegramPlainTextSendStatus.Sent, result.Status);
        Assert.Equal(TelegramSendMessageStreamTests.messageId, result.TelegramMessageId);
        Assert.Equal(TelegramSendMessageStreamTests.maxResponseBytes, stream.TotalBytesRead);
        Assert.Contains(1, stream.RequestedSizes);
        AssertStreamOwnershipPreserved(stream);
    }

    [Theory]
    [InlineData((byte)' ')]
    [InlineData((byte)'x')]
    public async Task DecodeAsync_rejects_one_byte_over_limit_after_valid_prefix(byte extraByte)
    {
        var payload = new byte[TelegramSendMessageStreamTests.maxResponseBytes + 1];
        Encoding
            .UTF8.GetBytes(
                TelegramSendMessageStreamTests.successfulEnvelope.PadRight(
                    TelegramSendMessageStreamTests.maxResponseBytes
                )
            )
            .CopyTo(payload, 0);
        payload[^1] = extraByte;

        var stream = new RecordingAsyncStream(payload, maxChunkSize: 12 * 1024);

        var result = await TelegramSendMessageCodec.DecodeAsync(
            TelegramSendMessageStreamTests.chatId,
            200,
            stream,
            CancellationToken.None
        );

        AssertAmbiguous(result);
        Assert.Equal(TelegramSendMessageStreamTests.maxResponseBytes + 1, stream.TotalBytesRead);
        AssertStreamOwnershipPreserved(stream);
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(4096)]
    [InlineData(17)]
    public async Task DecodeAsync_bounds_reads_and_memory_on_endless_input(int chunkSize)
    {
        var stream = new EndlessAsyncStream(chunkSize);
        using var cts = new CancellationTokenSource();

        var result = await TelegramSendMessageCodec.DecodeAsync(
            TelegramSendMessageStreamTests.chatId,
            200,
            stream,
            cts.Token
        );

        AssertAmbiguous(result);
        Assert.Equal(TelegramSendMessageStreamTests.maxResponseBytes + 1, stream.TotalBytesRead);
        Assert.NotEmpty(stream.RequestedSizes);
        var consumedBefore = 0;
        for (var i = 0; i < stream.RequestedSizes.Count; i++)
        {
            var expectedMaxRequest =
                TelegramSendMessageStreamTests.maxResponseBytes + 1 - consumedBefore;
            Assert.InRange(stream.RequestedSizes[i], 1, expectedMaxRequest);
            consumedBefore += stream.ReturnedSizes[i];
        }

        Assert.Equal(TelegramSendMessageStreamTests.maxResponseBytes + 1, consumedBefore);
        Assert.All(stream.ObservedTokens, token => Assert.Equal(cts.Token, token));
        AssertStreamOwnershipPreserved(stream);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData(
        """{"ok":true,"result":{"message_id":4294967298,"chat":{"type":"private","id":4294967297}"""
    )]
    [InlineData(
        """{"ok":true,"result":{"message_id":4294967298,"chat":{"type":"private","id":4294967296}}}"""
    )]
    [InlineData(
        """{"ok":true,"result":{"message_id":4294967298,"chat":{"type":"group","id":4294967297}}}"""
    )]
    [InlineData("""{"ok":false,"error_code":429,"description":"transport-secret"}""")]
    [InlineData(
        """{"ok":true,"result":{"message_id":4294967298,"chat":{"type":"private","id":4294967297}}} {}"""
    )]
    public async Task DecodeAsync_returns_ambiguous_for_invalid_truncated_or_mismatched_body(
        string body
    )
    {
        var stream = new RecordingAsyncStream(Encoding.UTF8.GetBytes(body), maxChunkSize: 13);

        var result = await TelegramSendMessageCodec.DecodeAsync(
            TelegramSendMessageStreamTests.chatId,
            200,
            stream,
            CancellationToken.None
        );

        AssertAmbiguous(result);
        AssertStreamOwnershipPreserved(stream);
    }

    [Fact]
    public async Task DecodeAsync_returns_ambiguous_for_invalid_utf8_stream()
    {
        var bytes = Encoding.UTF8.GetBytes(
            TelegramSendMessageStreamTests.successfulEnvelope.Replace(
                "\"ok\":",
                "\"extra\":\"!\",\"ok\":",
                StringComparison.Ordinal
            )
        );
        bytes[Array.IndexOf(bytes, (byte)'!')] = 0xFF;

        var stream = new RecordingAsyncStream(bytes);

        var result = await TelegramSendMessageCodec.DecodeAsync(
            TelegramSendMessageStreamTests.chatId,
            200,
            stream,
            CancellationToken.None
        );

        AssertAmbiguous(result);
        AssertStreamOwnershipPreserved(stream);
    }

    [Theory]
    [InlineData(201, TelegramSendMessageStreamTests.chatId)]
    [InlineData(429, TelegramSendMessageStreamTests.chatId)]
    [InlineData(500, TelegramSendMessageStreamTests.chatId)]
    [InlineData(200, 0L)]
    [InlineData(200, -4294967297L)]
    public async Task DecodeAsync_preflight_rejection_does_not_read_stream(
        int httpStatusCode,
        long expectedChatId
    )
    {
        var stream = new RecordingAsyncStream(
            Encoding.UTF8.GetBytes(TelegramSendMessageStreamTests.successfulEnvelope)
        );

        var result = await TelegramSendMessageCodec.DecodeAsync(
            expectedChatId,
            httpStatusCode,
            stream,
            CancellationToken.None
        );

        AssertAmbiguous(result);
        Assert.Equal(0, stream.ReadAsyncCalls);
        Assert.Equal(0, stream.TotalBytesRead);
        AssertStreamOwnershipPreserved(stream);
    }

    [Theory]
    [InlineData("io")]
    [InlineData("http")]
    [InlineData("timeout")]
    [InlineData("other-canceled")]
    public async Task DecodeAsync_returns_redacted_ambiguous_on_read_fault_after_valid_prefix(
        string faultKind
    )
    {
        using var unrelatedCts = new CancellationTokenSource();
        unrelatedCts.Cancel();
        Exception fault = faultKind switch
        {
            "io" => new IOException("transport-secret io failure"),
            "http" => new HttpRequestException("transport-secret http failure"),
            "timeout" => new TaskCanceledException("transport-secret timeout"),
            "other-canceled" => new OperationCanceledException(
                "transport-secret other cancel",
                unrelatedCts.Token
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(faultKind)),
        };

        var payload = Encoding.UTF8.GetBytes(TelegramSendMessageStreamTests.successfulEnvelope);
        var stream = new RecordingAsyncStream(payload, faultAfterBytes: fault);
        using var callerCts = new CancellationTokenSource();

        var result = await TelegramSendMessageCodec.DecodeAsync(
            TelegramSendMessageStreamTests.chatId,
            200,
            stream,
            callerCts.Token
        );

        AssertAmbiguous(result);
        Assert.Equal(2, stream.ReadAsyncCalls);
        Assert.Equal(payload.Length, stream.TotalBytesRead);
        AssertStreamOwnershipPreserved(stream);
    }

    [Fact]
    public async Task DecodeAsync_returns_ambiguous_on_read_fault_at_eof_probe_of_exact_limit()
    {
        var payload = Encoding.UTF8.GetBytes(
            TelegramSendMessageStreamTests.successfulEnvelope.PadRight(
                TelegramSendMessageStreamTests.maxResponseBytes
            )
        );
        var stream = new RecordingAsyncStream(
            payload,
            faultAfterBytes: new IOException("transport-secret probe failure")
        );

        var result = await TelegramSendMessageCodec.DecodeAsync(
            TelegramSendMessageStreamTests.chatId,
            200,
            stream,
            CancellationToken.None
        );

        AssertAmbiguous(result);
        Assert.Equal(2, stream.ReadAsyncCalls);
        Assert.Equal(TelegramSendMessageStreamTests.maxResponseBytes, stream.TotalBytesRead);
        AssertStreamOwnershipPreserved(stream);
    }

    [Fact]
    public async Task DecodeAsync_propagates_caller_cancellation_before_read_without_reading()
    {
        var stream = new RecordingAsyncStream(
            Encoding.UTF8.GetBytes(TelegramSendMessageStreamTests.successfulEnvelope)
        );
        using var callerCts = new CancellationTokenSource();
        callerCts.Cancel();

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            TelegramSendMessageCodec.DecodeAsync(
                TelegramSendMessageStreamTests.chatId,
                200,
                stream,
                callerCts.Token
            )
        );

        Assert.Equal(callerCts.Token, error.CancellationToken);
        Assert.Equal(0, stream.ReadAsyncCalls);
        AssertStreamOwnershipPreserved(stream);
    }

    [Fact]
    public async Task DecodeAsync_propagates_caller_cancellation_before_preflight_rejection()
    {
        var stream = new RecordingAsyncStream(
            Encoding.UTF8.GetBytes(TelegramSendMessageStreamTests.successfulEnvelope)
        );
        using var callerCts = new CancellationTokenSource();
        callerCts.Cancel();

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            TelegramSendMessageCodec.DecodeAsync(0L, 500, stream, callerCts.Token)
        );

        Assert.Equal(callerCts.Token, error.CancellationToken);
        Assert.Equal(0, stream.ReadAsyncCalls);
        AssertStreamOwnershipPreserved(stream);
    }

    [Fact]
    public async Task DecodeAsync_propagates_caller_cancellation_during_read()
    {
        using var callerCts = new CancellationTokenSource();
        var payload = Encoding.UTF8.GetBytes(TelegramSendMessageStreamTests.successfulEnvelope);
        var stream = new RecordingAsyncStream(
            payload,
            maxChunkSize: 10,
            onReadAsync: (callIndex, token) =>
            {
                if (callIndex == 2)
                {
                    callerCts.Cancel();
                    throw new TaskCanceledException("caller canceled", null, token);
                }
            }
        );

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            TelegramSendMessageCodec.DecodeAsync(
                TelegramSendMessageStreamTests.chatId,
                200,
                stream,
                callerCts.Token
            )
        );

        Assert.Equal(callerCts.Token, error.CancellationToken);
        Assert.Equal(2, stream.ReadAsyncCalls);
        Assert.All(stream.ObservedTokens, token => Assert.Equal(callerCts.Token, token));
        AssertStreamOwnershipPreserved(stream);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DecodeAsync_observes_cancellation_even_when_read_does_not_throw_cancellation(
        bool failRead
    )
    {
        using var caller = new CancellationTokenSource();
        var stream = new RecordingAsyncStream(
            Encoding.UTF8.GetBytes(TelegramSendMessageStreamTests.successfulEnvelope),
            faultAfterBytes: failRead ? new IOException() : null,
            onReadAsync: (index, _) =>
            {
                if (index == 2)
                {
                    caller.Cancel();
                }
            }
        );

        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            TelegramSendMessageCodec.DecodeAsync(
                TelegramSendMessageStreamTests.chatId,
                200,
                stream,
                caller.Token
            )
        );

        Assert.Equal(caller.Token, error.CancellationToken);
        Assert.Equal(2, stream.ReadAsyncCalls);
        AssertStreamOwnershipPreserved(stream);
    }

    [Fact]
    public async Task DecodeAsync_propagates_bare_operation_canceled_when_caller_token_is_canceled()
    {
        using var callerCts = new CancellationTokenSource();
        var payload = Encoding.UTF8.GetBytes(TelegramSendMessageStreamTests.successfulEnvelope);
        var stream = new RecordingAsyncStream(
            payload,
            onReadAsync: (_, _) =>
            {
                callerCts.Cancel();
                throw new OperationCanceledException();
            }
        );

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            TelegramSendMessageCodec.DecodeAsync(
                TelegramSendMessageStreamTests.chatId,
                200,
                stream,
                callerCts.Token
            )
        );

        Assert.Equal(1, stream.ReadAsyncCalls);
        AssertStreamOwnershipPreserved(stream);
    }

    [Fact]
    public async Task DecodeAsync_does_not_swallow_unrelated_programming_failures()
    {
        var payload = Encoding.UTF8.GetBytes(TelegramSendMessageStreamTests.successfulEnvelope);
        var stream = new RecordingAsyncStream(
            payload,
            onReadAsync: (_, _) => throw new InvalidOperationException("unexpected bug")
        );

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            TelegramSendMessageCodec.DecodeAsync(
                TelegramSendMessageStreamTests.chatId,
                200,
                stream,
                CancellationToken.None
            )
        );

        Assert.Equal("unexpected bug", error.Message);
        Assert.Equal(1, stream.ReadAsyncCalls);
        AssertStreamOwnershipPreserved(stream);
    }

    private static void AssertAmbiguous(TelegramPlainTextSendResult result)
    {
        Assert.Equal(TelegramPlainTextSendStatus.Ambiguous, result.Status);
        Assert.Null(result.TelegramMessageId);
        Assert.DoesNotContain("transport-secret", result.ToString(), StringComparison.Ordinal);
    }

    private static void AssertStreamOwnershipPreserved(TrackedStreamBase stream)
    {
        Assert.Equal(0, stream.DisposeCalls);
        Assert.Equal(0, stream.SeekCalls);
        Assert.Equal(0, stream.LengthCalls);
        Assert.Equal(0, stream.PositionCalls);
        Assert.Equal(0, stream.SyncReadCalls);
    }

    private abstract class TrackedStreamBase : Stream
    {
        public int ReadAsyncCalls { get; protected set; }

        public long TotalBytesRead { get; protected set; }

        public int DisposeCalls { get; private set; }

        public int SeekCalls { get; private set; }

        public int LengthCalls { get; private set; }

        public int PositionCalls { get; private set; }

        public int SyncReadCalls { get; private set; }

        public List<int> RequestedSizes { get; } = [];

        public List<int> ReturnedSizes { get; } = [];

        public List<CancellationToken> ObservedTokens { get; } = [];

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length
        {
            get
            {
                this.LengthCalls++;
                throw new NotSupportedException("Length must not be inspected.");
            }
        }

        public override long Position
        {
            get
            {
                this.PositionCalls++;
                throw new NotSupportedException("Position must not be inspected.");
            }
            set
            {
                this.PositionCalls++;
                throw new NotSupportedException("Position must not be set.");
            }
        }

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count)
        {
            this.SyncReadCalls++;
            throw new NotSupportedException("Synchronous Read must not be called.");
        }

        public override int ReadByte()
        {
            this.SyncReadCalls++;
            throw new NotSupportedException("Synchronous ReadByte must not be called.");
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            this.SeekCalls++;
            throw new NotSupportedException("Seek must not be called.");
        }

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            this.DisposeCalls++;
            base.Dispose(disposing);
        }

        public override ValueTask DisposeAsync()
        {
            this.DisposeCalls++;
            return ValueTask.CompletedTask;
        }
    }

    private sealed class RecordingAsyncStream : TrackedStreamBase
    {
        private readonly byte[] data;
        private readonly int maxChunkSize;
        private readonly Exception? faultAfterBytes;
        private readonly Action<int, CancellationToken>? onReadAsync;
        private int offset;

        public RecordingAsyncStream(
            byte[] data,
            int initialOffset = 0,
            int maxChunkSize = int.MaxValue,
            Exception? faultAfterBytes = null,
            Action<int, CancellationToken>? onReadAsync = null
        )
        {
            this.data = data;
            this.offset = initialOffset;
            this.maxChunkSize = maxChunkSize;
            this.faultAfterBytes = faultAfterBytes;
            this.onReadAsync = onReadAsync;
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            this.ReadAsyncCalls++;
            this.RequestedSizes.Add(buffer.Length);
            this.ObservedTokens.Add(cancellationToken);

            this.onReadAsync?.Invoke(this.ReadAsyncCalls, cancellationToken);

            var remaining = this.data.Length - this.offset;
            if (remaining <= 0)
            {
                if (this.faultAfterBytes is not null)
                {
                    return ValueTask.FromException<int>(this.faultAfterBytes);
                }

                this.ReturnedSizes.Add(0);
                return ValueTask.FromResult(0);
            }

            var toCopy = Math.Min(Math.Min(remaining, buffer.Length), this.maxChunkSize);
            this.data.AsMemory(this.offset, toCopy).CopyTo(buffer);
            this.offset += toCopy;
            this.TotalBytesRead += toCopy;
            this.ReturnedSizes.Add(toCopy);
            return ValueTask.FromResult(toCopy);
        }
    }

    private sealed class EndlessAsyncStream : TrackedStreamBase
    {
        private readonly int maxChunkSize;

        public EndlessAsyncStream(int maxChunkSize)
        {
            this.maxChunkSize = maxChunkSize;
        }

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        )
        {
            this.ReadAsyncCalls++;
            this.RequestedSizes.Add(buffer.Length);
            this.ObservedTokens.Add(cancellationToken);

            var count = Math.Min(buffer.Length, this.maxChunkSize);
            buffer.Span[..count].Fill((byte)' ');
            this.TotalBytesRead += count;
            this.ReturnedSizes.Add(count);
            return ValueTask.FromResult(count);
        }
    }
}
