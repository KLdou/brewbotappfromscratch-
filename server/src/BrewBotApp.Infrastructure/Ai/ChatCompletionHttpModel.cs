using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using BrewBotApp.Application.Communication.Turns;

namespace BrewBotApp.Infrastructure.Ai;

/// <summary>
/// Single-attempt Chat Completions v1 HTTP adapter implementing both metered model ports.
/// Use one dedicated long-lived instance; concurrent invocations are isolated per request.
/// Hosts must disable request/body logging and diagnostic listeners capturing Authorization headers.
/// </summary>
internal sealed class ChatCompletionHttpModel
    : IInventoryDomainDiscoveryModel,
        IInventoryTextTurnModel,
        IDisposable
{
    private const string errRequestFailed = "Model request failed.";
    private const string jsonMediaType = "application/json";
    private const string bearerScheme = "Bearer";

    private static readonly TimeSpan pooledConnectionLifetime = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan pooledConnectionIdleTimeout = TimeSpan.FromSeconds(30);
    private static readonly InventoryTokenUsage zeroUsage = new(
        0,
        0,
        InventoryTokenUsageKind.Actual
    );

    private readonly string apiKey;
    private readonly string model;
    private readonly int maxCompletionTokens;
    private readonly TimeSpan timeout;
    private readonly HttpMessageInvoker invoker;
    private readonly TimeProvider timeProvider;
    private int disposed;

    internal ChatCompletionHttpModel(
        string apiKey,
        string model,
        int maxCompletionTokens,
        TimeSpan timeout,
        HttpMessageHandler handler,
        TimeProvider? timeProvider = null
    )
    {
        ChatCompletionHttpConfiguration.Validate(apiKey, model, maxCompletionTokens, timeout);
        ArgumentNullException.ThrowIfNull(handler);

        this.apiKey = apiKey;
        this.model = model;
        this.maxCompletionTokens = maxCompletionTokens;
        this.timeout = timeout;
        this.invoker = new HttpMessageInvoker(handler, disposeHandler: true);
        this.timeProvider = timeProvider ?? TimeProvider.System;
    }

    internal static ChatCompletionHttpModel Create(
        string apiKey,
        string model,
        int maxCompletionTokens,
        TimeSpan timeout
    )
    {
        ChatCompletionHttpConfiguration.Validate(apiKey, model, maxCompletionTokens, timeout);
        return new ChatCompletionHttpModel(
            apiKey,
            model,
            maxCompletionTokens,
            timeout,
            ChatCompletionHttpModel.CreateSocketsHttpHandler(timeout)
        );
    }

    internal static SocketsHttpHandler CreateSocketsHttpHandler(TimeSpan timeout)
    {
        ChatCompletionHttpConfiguration.ValidateTimeout(timeout, nameof(timeout));
        return new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseProxy = false,
            Proxy = null,
            UseCookies = false,
            Credentials = null,
            DefaultProxyCredentials = null,
            PreAuthenticate = false,
            AutomaticDecompression = DecompressionMethods.None,
            ActivityHeadersPropagator = null,
            MaxResponseHeadersLength = ChatCompletionHttpConfiguration.MaxResponseHeadersLengthKb,
            PooledConnectionLifetime = ChatCompletionHttpModel.pooledConnectionLifetime,
            PooledConnectionIdleTimeout = ChatCompletionHttpModel.pooledConnectionIdleTimeout,
            ConnectTimeout = timeout,
        };
    }

    public Task<InventoryDomainDiscoveryResult> SelectDomainAsync(
        InventoryDomainDiscoveryRequest request,
        CancellationToken cancellationToken = default
    ) =>
        this.ExecuteAsync(
            writeRequest: () =>
                ChatCompletionRequestWriter.WriteDiscovery(
                    request,
                    this.model,
                    this.maxCompletionTokens
                ),
            createRejectedResult: static () =>
                new InventoryDomainDiscoveryResult(
                    SelectedDomain: null,
                    FinalText: null,
                    Usage: ChatCompletionHttpModel.zeroUsage
                ),
            readResponse: ChatCompletionResponseReader.ReadDiscoveryAsync,
            cancellationToken: cancellationToken
        );

    public Task<InventoryTurnModelStepResult> StepAsync(
        InventoryTurnModelRequest request,
        CancellationToken cancellationToken = default
    ) =>
        this.ExecuteAsync(
            writeRequest: () =>
                ChatCompletionRequestWriter.WriteStep(
                    request,
                    this.model,
                    this.maxCompletionTokens
                ),
            createRejectedResult: static () =>
                new InventoryTurnModelStepResult(
                    Proposal: null,
                    FinalText: null,
                    Usage: ChatCompletionHttpModel.zeroUsage
                ),
            readResponse: ChatCompletionResponseReader.ReadStepAsync,
            cancellationToken: cancellationToken
        );

    public void Dispose()
    {
        if (Interlocked.Exchange(ref this.disposed, 1) != 0)
        {
            return;
        }

        this.invoker.Dispose();
    }

    public override string ToString() =>
        $"{nameof(ChatCompletionHttpModel)} {{ HasApiKey = true, ApiKey = [redacted], HasModel = true, Model = [redacted] }}";

    private async Task<TResult> ExecuteAsync<TResult>(
        Func<byte[]> writeRequest,
        Func<TResult> createRejectedResult,
        Func<Stream, CancellationToken, Task<TResult>> readResponse,
        CancellationToken cancellationToken
    )
    {
        if (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        ObjectDisposedException.ThrowIf(Volatile.Read(ref this.disposed) != 0, this);

        byte[] payload;
        try
        {
            payload = writeRequest();
        }
        catch (ChatCompletionRequestException)
        {
            // Confirmed local preflight rejection before any HTTP send: settle zero with ModelFailed.
            return createRejectedResult();
        }

        if (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }

        ObjectDisposedException.ThrowIf(Volatile.Read(ref this.disposed) != 0, this);

        using var content = new ByteArrayContent(payload);
        content.Headers.ContentType = new MediaTypeHeaderValue(
            ChatCompletionHttpModel.jsonMediaType
        );
        using var httpRequest = new HttpRequestMessage(
            HttpMethod.Post,
            ChatCompletionHttpConfiguration.EndpointUri
        )
        {
            Version = HttpVersion.Version11,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = content,
        };
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue(
            ChatCompletionHttpModel.bearerScheme,
            this.apiKey
        );
        httpRequest.Headers.Accept.Add(
            new MediaTypeWithQualityHeaderValue(ChatCompletionHttpModel.jsonMediaType)
        );

        var startTimestamp = this.timeProvider.GetTimestamp();
        using var timeoutCts = new CancellationTokenSource(this.timeout, this.timeProvider);
        using var attemptCts = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            timeoutCts.Token
        );

        try
        {
            var responseTask = this.invoker.SendAsync(httpRequest, attemptCts.Token);
            using var response = await ChatCompletionHttpModel
                .AwaitWithDisposalOnCancel(
                    responseTask,
                    attemptCts.Token,
                    static lateResponse => lateResponse.Dispose()
                )
                .ConfigureAwait(false);
            this.ThrowIfCanceledOrTimedOut(cancellationToken, timeoutCts, startTimestamp);

            if (!ChatCompletionHttpModel.IsAcceptableResponse(response))
            {
                throw ChatCompletionHttpModel.CreateSanitizedFailure();
            }

            // On the normal path, response/content owns the cached read stream and disposes it once.
            // If cancellation wins while ReadAsStreamAsync is pending, dispose any late stream.
            var streamTask = response!.Content.ReadAsStreamAsync(attemptCts.Token);
            var body = await ChatCompletionHttpModel
                .AwaitWithDisposalOnCancel(
                    streamTask,
                    attemptCts.Token,
                    static lateStream => lateStream?.Dispose()
                )
                .ConfigureAwait(false);
            this.ThrowIfCanceledOrTimedOut(cancellationToken, timeoutCts, startTimestamp);

            if (body is null)
            {
                throw ChatCompletionHttpModel.CreateSanitizedFailure();
            }

            var readTask = readResponse(body, attemptCts.Token);
            var result = await ChatCompletionHttpModel
                .AwaitWithDisposalOnCancel(readTask, attemptCts.Token, disposeLateResult: null)
                .ConfigureAwait(false);
            this.ThrowIfCanceledOrTimedOut(cancellationToken, timeoutCts, startTimestamp);

            return result;
        }
        catch (Exception) when (cancellationToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(cancellationToken);
        }
        catch (ChatCompletionHttpException)
        {
            throw;
        }
        catch (Exception)
        {
            // Unknown usage after attempted send: throw fixed sanitized exception with no inner exception.
            throw ChatCompletionHttpModel.CreateSanitizedFailure();
        }
    }

    private void ThrowIfCanceledOrTimedOut(
        CancellationToken callerToken,
        CancellationTokenSource timeoutCts,
        long startTimestamp
    )
    {
        if (callerToken.IsCancellationRequested)
        {
            throw new OperationCanceledException(callerToken);
        }

        if (
            timeoutCts.IsCancellationRequested
            || this.timeProvider.GetElapsedTime(startTimestamp) >= this.timeout
        )
        {
            throw ChatCompletionHttpModel.CreateSanitizedFailure();
        }
    }

    private static bool IsAcceptableResponse(HttpResponseMessage? response)
    {
        if (
            response is null
            || response.StatusCode != HttpStatusCode.OK
            || response.Content is null
        )
        {
            return false;
        }

        var headers = response.Content.Headers;
        if (headers.ContentEncoding.Count > 0)
        {
            return false;
        }

        if (!ChatCompletionHttpModel.HasSingleJsonContentType(headers))
        {
            return false;
        }

        return ChatCompletionHttpModel.HasAcceptableContentLength(headers);
    }

    private static bool HasSingleJsonContentType(HttpContentHeaders headers)
    {
        if (!headers.TryGetValues("Content-Type", out var values))
        {
            return false;
        }

        var count = 0;
        foreach (var _ in values)
        {
            count++;
            if (count > 1)
            {
                return false;
            }
        }

        var contentType = headers.ContentType;
        if (
            count != 1
            || contentType is null
            || !string.Equals(
                contentType.MediaType,
                ChatCompletionHttpModel.jsonMediaType,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            return false;
        }

        return ChatCompletionHttpModel.HasValidOptionalUtf8Charset(contentType);
    }

    private static bool HasValidOptionalUtf8Charset(MediaTypeHeaderValue contentType)
    {
        string? charsetValue = null;
        var charsetCount = 0;
        foreach (var parameter in contentType.Parameters)
        {
            if (!string.Equals(parameter.Name, "charset", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            charsetCount++;
            if (charsetCount > 1 || parameter.Value is null)
            {
                return false;
            }

            charsetValue = parameter.Value;
        }

        return charsetCount == 0 || ChatCompletionHttpModel.IsUtf8(charsetValue);
    }

    private static bool IsUtf8(string? charSet)
    {
        if (charSet is null)
        {
            return false;
        }

        var trimmed = charSet.Trim();
        if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[^1] == '"')
        {
            trimmed = trimmed[1..^1];
        }

        return string.Equals(trimmed, "utf-8", StringComparison.OrdinalIgnoreCase);
    }

    private static bool HasAcceptableContentLength(HttpContentHeaders headers)
    {
        if (headers.TryGetValues("Content-Length", out var values))
        {
            long? firstLength = null;
            foreach (var raw in values)
            {
                if (
                    !long.TryParse(
                        raw.Trim(),
                        NumberStyles.None,
                        CultureInfo.InvariantCulture,
                        out var parsed
                    )
                    || parsed > ChatCompletionHttpConfiguration.MaxResponseBytes
                )
                {
                    return false;
                }

                if (firstLength.HasValue && firstLength.Value != parsed)
                {
                    return false;
                }

                firstLength = parsed;
            }
        }

        var contentLength = headers.ContentLength;
        return !contentLength.HasValue
            || (
                contentLength.Value >= 0
                && contentLength.Value <= ChatCompletionHttpConfiguration.MaxResponseBytes
            );
    }

    private static ChatCompletionHttpException CreateSanitizedFailure() =>
        new(ChatCompletionHttpModel.errRequestFailed);

    private static Task<T> AwaitWithDisposalOnCancel<T>(
        Task<T> task,
        CancellationToken token,
        Action<T>? disposeLateResult
    )
    {
        if (task.IsCompleted || !token.CanBeCanceled)
        {
            return task;
        }

        return CoreAsync(task, token, disposeLateResult);

        static async Task<T> CoreAsync(
            Task<T> pendingTask,
            CancellationToken cancellationToken,
            Action<T>? dispose
        )
        {
            try
            {
                return await pendingTask.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                ChatCompletionHttpModel.ObserveAndDisposeLater(pendingTask, dispose);
                throw;
            }
        }
    }

    private static void ObserveAndDisposeLater<T>(Task<T> pendingTask, Action<T>? dispose)
    {
        _ = pendingTask.ContinueWith(
            static (completed, state) =>
            {
                if (completed.IsCompletedSuccessfully)
                {
                    if (state is Action<T> disposer)
                    {
                        try
                        {
                            disposer(completed.Result);
                        }
                        catch
                        {
                            // Swallow late disposal failures on abandoned attempts.
                        }
                    }
                }
                else
                {
                    _ = completed.Exception;
                }
            },
            dispose,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default
        );
    }
}
