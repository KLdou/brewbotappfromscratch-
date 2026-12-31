using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using BrewBotApp.Application.Canonical.Models.Queries;
using BrewBotApp.Application.Canonical.Models.Results;
using BrewBotApp.Application.Canonical.Queries;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Communication.Tools.Binding;
using BrewBotApp.Application.Communication.Tools.Inventory;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Infrastructure.Ai;

namespace BrewBotApp.Infrastructure.Tests.Ai;

public sealed class ChatCompletionHttpModelTests
{
    private const string apiKeyCanary = "sk-canary_KEY-01.safe~+Ab==";
    private const string modelCanary = "gpt-canary-4o:2026";
    private const string userTextCanary = "SECRET_USER_TEXT_CANARY_9812";
    private const string errorBodyCanary = "SECRET_PROVIDER_ERROR_BODY_7711";
    private const string exceptionCanary = "SECRET_TRANSPORT_EXCEPTION_6622";
    private const string headerCanary = "SECRET_RESPONSE_HEADER_5533";
    private const string expectedEndpoint = "https://api.openai.com/v1/chat/completions";
    private const int defaultMaxCompletionTokens = 256;
    private static readonly TimeSpan defaultTimeout = TimeSpan.FromSeconds(10);
    private static readonly Guid correlationId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid ownerUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid canonicalId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid inventoryItemId = Guid.Parse(
        "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"
    );
    private static readonly InventoryToolBinder toolBinder = new();
    private static readonly InventoryToolPolicy readOnlyInventoryPolicy = new(
        InventoryGroupEnabled: true,
        MutationsPermitted: false,
        CanonicalGroupEnabled: true
    );
    private static readonly InventoryDomainDescriptor[] defaultDomains =
    [
        new("inventory", "Physical ingredient stock, receipts, and package history."),
        new("canonical", "Canonical ingredient reference lookup."),
    ];

    [Fact]
    public void CreateSocketsHttpHandler_enforces_hardened_policy_and_model_ToString_redacts_secrets()
    {
        using var activity = new Activity("chat-completion-policy-test").Start();
        using var handler = ChatCompletionHttpModel.CreateSocketsHttpHandler(
            TimeSpan.FromSeconds(15)
        );

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseProxy);
        Assert.Null(handler.Proxy);
        Assert.False(handler.UseCookies);
        Assert.Null(handler.Credentials);
        Assert.Null(handler.DefaultProxyCredentials);
        Assert.False(handler.PreAuthenticate);
        Assert.Equal(DecompressionMethods.None, handler.AutomaticDecompression);
        Assert.Null(handler.ActivityHeadersPropagator);
        Assert.True(handler.MaxResponseHeadersLength > 0);
        Assert.True(handler.MaxResponseHeadersLength <= 64);
        Assert.True(handler.PooledConnectionLifetime > TimeSpan.Zero);
        Assert.True(handler.PooledConnectionLifetime <= TimeSpan.FromMinutes(10));
        Assert.True(handler.PooledConnectionIdleTimeout > TimeSpan.Zero);
        Assert.Equal(TimeSpan.FromSeconds(15), handler.ConnectTimeout);

        using var model = ChatCompletionHttpModel.Create(
            ChatCompletionHttpModelTests.apiKeyCanary,
            ChatCompletionHttpModelTests.modelCanary,
            ChatCompletionHttpModelTests.defaultMaxCompletionTokens,
            ChatCompletionHttpModelTests.defaultTimeout
        );
        var description = model.ToString() ?? string.Empty;

        Assert.DoesNotContain(ChatCompletionHttpModelTests.apiKeyCanary, description);
        Assert.DoesNotContain(ChatCompletionHttpModelTests.modelCanary, description);
        Assert.DoesNotContain("api.openai.com", description);
    }

    [Fact]
    public void Constructor_with_invalid_config_throws_safe_exception_without_disposing_handler()
    {
        using var handler = new RecordingHandler(
            (_, _) => Task.FromResult(CreateJsonResponse("{}"))
        );

        var ex = Assert.Throws<ArgumentException>(() =>
            new ChatCompletionHttpModel(
                "bad key\r\nX-Injected: 1",
                ChatCompletionHttpModelTests.modelCanary,
                ChatCompletionHttpModelTests.defaultMaxCompletionTokens,
                ChatCompletionHttpModelTests.defaultTimeout,
                handler
            )
        );

        Assert.DoesNotContain("bad key", ex.Message);
        Assert.DoesNotContain("X-Injected", ex.Message);
        Assert.Equal(0, handler.DisposeCalls);
    }

    [Fact]
    public async Task SelectDomainAsync_sends_exact_http11_wire_request_and_decodes_tool_call()
    {
        var request = CreateDiscoveryRequest(remainingTokenBudget: 20000);
        var expectedBody = ChatCompletionRequestWriter.WriteDiscovery(
            request,
            ChatCompletionHttpModelTests.modelCanary,
            ChatCompletionHttpModelTests.defaultMaxCompletionTokens
        );
        const string responseJson = """
            {
              "object": "chat.completion",
              "choices": [{
                "index": 0,
                "finish_reason": "tool_calls",
                "message": {
                  "role": "assistant",
                  "content": null,
                  "tool_calls": [{
                    "id": "call_dom_1",
                    "type": "function",
                    "function": {
                      "name": "select_domain",
                      "arguments": "{\"domain\":\"inventory\"}"
                    }
                  }]
                }
              }],
              "usage": { "prompt_tokens": 120, "completion_tokens": 18, "total_tokens": 138 }
            }
            """;

        CapturedRequest? captured = null;
        using var handler = new RecordingHandler(
            async (req, ct) =>
            {
                captured = await CaptureAsync(req, ct);
                return CreateJsonResponse(responseJson);
            }
        );
        using var model = CreateModel(handler);

        var result = await model.SelectDomainAsync(request);

        Assert.Equal(1, handler.CallCount);
        Assert.NotNull(captured);
        AssertWireRequest(captured!, expectedBody);
        Assert.Equal("inventory", result.SelectedDomain);
        Assert.Null(result.FinalText);
        Assert.Equal(
            new InventoryTokenUsage(120, 18, InventoryTokenUsageKind.Actual),
            result.Usage
        );
        Assert.Equal(1, captured!.RequestDisposeObserved);
    }

    [Fact]
    public async Task SelectDomainAsync_and_StepAsync_decode_final_text_and_real_discovery_then_step_flow()
    {
        var discoveryRequest = CreateDiscoveryRequest(remainingTokenBudget: 20000);
        var tools = ChatCompletionHttpModelTests.toolBinder.DiscoverTools(
            ChatCompletionHttpModelTests.readOnlyInventoryPolicy
        );
        var stepRequest = new InventoryTurnModelRequest(
            CorrelationId: ChatCompletionHttpModelTests.correlationId,
            UserText: "Сколько осталось пилснера?",
            AvailableTools: tools,
            RemainingTokenBudget: 20000,
            ToolObservations: []
        );
        var detailedObservation = new InventoryDetailedToolObservation(
            "call_inv_1",
            new InventoryDetailedPage(
                Items:
                [
                    new InventoryIngredientBalance(
                        new IngredientIdentity("Malt", ChatCompletionHttpModelTests.canonicalId),
                        ChatCompletionHttpModelTests.inventoryItemId,
                        "Пилснер",
                        "kg",
                        2.5m,
                        1
                    ),
                ],
                Query: new InventoryDetailedQuery(null, false, false, 0, 20),
                TotalRows: 1,
                HasMore: false
            )
        );
        var replayRequest = stepRequest with { ToolObservations = [detailedObservation] };

        var expectedDiscoveryBytes = ChatCompletionRequestWriter.WriteDiscovery(
            discoveryRequest,
            ChatCompletionHttpModelTests.modelCanary,
            ChatCompletionHttpModelTests.defaultMaxCompletionTokens
        );
        var expectedStepBytes = ChatCompletionRequestWriter.WriteStep(
            stepRequest,
            ChatCompletionHttpModelTests.modelCanary,
            ChatCompletionHttpModelTests.defaultMaxCompletionTokens
        );
        var expectedReplayBytes = ChatCompletionRequestWriter.WriteStep(
            replayRequest,
            ChatCompletionHttpModelTests.modelCanary,
            ChatCompletionHttpModelTests.defaultMaxCompletionTokens
        );

        var capturedRequests = new List<CapturedRequest>();
        var responses = new Queue<string>([
            """
            {"object":"chat.completion","choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","tool_calls":[{"id":"call_d","type":"function","function":{"name":"select_domain","arguments":"{\"domain\":\"inventory\"}"}}]}}],"usage":{"prompt_tokens":100,"completion_tokens":10,"total_tokens":110}}
            """,
            """
            {"object":"chat.completion","choices":[{"index":0,"finish_reason":"tool_calls","message":{"role":"assistant","tool_calls":[{"id":"call_inv_1","type":"function","function":{"name":"inventory_get_detailed","arguments":"{}"}}]}}],"usage":{"prompt_tokens":140,"completion_tokens":15,"total_tokens":155}}
            """,
            """
            {"object":"chat.completion","choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"В наличии 2.5 кг пилснера."}}],"usage":{"prompt_tokens":180,"completion_tokens":12,"total_tokens":192}}
            """,
        ]);

        using var handler = new RecordingHandler(
            async (req, ct) =>
            {
                capturedRequests.Add(await CaptureAsync(req, ct));
                return CreateJsonResponse(responses.Dequeue());
            }
        );
        using var model = CreateModel(handler);

        var discoveryResult = await model.SelectDomainAsync(discoveryRequest);
        var stepResult = await model.StepAsync(stepRequest);
        var replayResult = await model.StepAsync(replayRequest);

        Assert.Equal(3, handler.CallCount);
        AssertWireRequest(capturedRequests[0], expectedDiscoveryBytes);
        AssertWireRequest(capturedRequests[1], expectedStepBytes);
        AssertWireRequest(capturedRequests[2], expectedReplayBytes);
        Assert.NotSame(capturedRequests[0].RequestRef, capturedRequests[1].RequestRef);
        Assert.NotSame(capturedRequests[1].RequestRef, capturedRequests[2].RequestRef);

        Assert.Equal("inventory", discoveryResult.SelectedDomain);
        Assert.Equal(
            new InventoryTokenUsage(100, 10, InventoryTokenUsageKind.Actual),
            discoveryResult.Usage
        );

        Assert.NotNull(stepResult.Proposal);
        Assert.Equal("call_inv_1", stepResult.Proposal!.CallId);
        Assert.Equal("inventory_get_detailed", stepResult.Proposal.ToolName);
        Assert.Equal(
            new InventoryTokenUsage(140, 15, InventoryTokenUsageKind.Actual),
            stepResult.Usage
        );

        Assert.Null(replayResult.Proposal);
        Assert.Equal("В наличии 2.5 кг пилснера.", replayResult.FinalText);
        Assert.Equal(
            new InventoryTokenUsage(180, 12, InventoryTokenUsageKind.Actual),
            replayResult.Usage
        );
    }

    [Fact]
    public async Task Known_usage_on_unusable_choice_is_preserved_intact()
    {
        const string lengthJson = """
            {
              "object": "chat.completion",
              "choices": [{
                "index": 0,
                "finish_reason": "length",
                "message": { "role": "assistant", "content": "partial" }
              }],
              "usage": { "prompt_tokens": 50, "completion_tokens": 256, "total_tokens": 306 }
            }
            """;

        using var handler = new RecordingHandler(
            (_, _) => Task.FromResult(CreateJsonResponse(lengthJson))
        );
        using var model = CreateModel(handler);

        var discovery = await model.SelectDomainAsync(CreateDiscoveryRequest(20000));
        var step = await model.StepAsync(CreateStepRequest(20000));

        Assert.Null(discovery.SelectedDomain);
        Assert.Null(discovery.FinalText);
        Assert.Equal(
            new InventoryTokenUsage(50, 256, InventoryTokenUsageKind.Actual),
            discovery.Usage
        );

        Assert.Null(step.Proposal);
        Assert.Null(step.FinalText);
        Assert.Equal(new InventoryTokenUsage(50, 256, InventoryTokenUsageKind.Actual), step.Usage);
    }

    [Fact]
    public async Task Local_preflight_rejection_returns_zero_actual_usage_without_sending_http_request()
    {
        using var handler = new RecordingHandler(
            (_, _) => throw new InvalidOperationException("Handler must not be called.")
        );
        using var model = CreateModel(handler);

        var discoveryTiny = await model.SelectDomainAsync(
            CreateDiscoveryRequest(remainingTokenBudget: 1)
        );
        var stepTiny = await model.StepAsync(CreateStepRequest(remainingTokenBudget: 1));
        var stepBlank = await model.StepAsync(
            CreateStepRequest(remainingTokenBudget: 20000) with
            {
                UserText = "   ",
            }
        );

        Assert.Equal(0, handler.CallCount);
        Assert.Null(discoveryTiny.SelectedDomain);
        Assert.Null(discoveryTiny.FinalText);
        Assert.Equal(
            new InventoryTokenUsage(0, 0, InventoryTokenUsageKind.Actual),
            discoveryTiny.Usage
        );
        Assert.Null(stepTiny.Proposal);
        Assert.Null(stepTiny.FinalText);
        Assert.Equal(new InventoryTokenUsage(0, 0, InventoryTokenUsageKind.Actual), stepTiny.Usage);
        Assert.Null(stepBlank.Proposal);
        Assert.Null(stepBlank.FinalText);
        Assert.Equal(
            new InventoryTokenUsage(0, 0, InventoryTokenUsageKind.Actual),
            stepBlank.Usage
        );
    }

    [Fact]
    public async Task TurnHandler_settles_zero_for_local_preflight_and_leaves_reservation_unsettled_for_unknown_http_failure()
    {
        var recordingMeter = new RecordingTokenMeter();
        using var handler = new RecordingHandler(
            (_, _) =>
                Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.InternalServerError)
                    {
                        Content = new StringContent(
                            ChatCompletionHttpModelTests.errorBodyCanary,
                            Encoding.UTF8,
                            "application/json"
                        ),
                    }
                )
        );
        using var model = CreateModel(handler);
        var turnHandler = new InventoryTextTurnHandler(
            new FakeActorContext(ChatCompletionHttpModelTests.ownerUserId),
            ChatCompletionHttpModelTests.toolBinder,
            new UnusedToolAdapter(),
            new UnusedCanonicalQueries(),
            model,
            model,
            recordingMeter
        );
        var envelope = new InventoryVerifiedTurnEnvelope(
            CorrelationId: ChatCompletionHttpModelTests.correlationId,
            ResolvedUserId: ChatCompletionHttpModelTests.ownerUserId,
            IsIdentityAllowed: true,
            IsIdentityActive: true,
            UpdateKind: InventoryTurnUpdateKind.TextMessage,
            Text: "Сколько пилснера?",
            ConversationScope: new InventoryTurnConversationScope("telegram:1", "10", "main"),
            TrustedContext: null
        );

        var preflightResult = await turnHandler.HandleAsync(
            envelope,
            new InventoryTurnControls(
                InventoryGroupEnabled: true,
                WritesEnabled: false,
                MutationIdempotencyKey: null,
                MaxModelSteps: 3,
                MaxToolCalls: 2,
                TotalTokenBudget: 1,
                CanonicalGroupEnabled: true
            )
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, preflightResult.Outcome);
        Assert.Equal(0, handler.CallCount);
        Assert.Equal(1, recordingMeter.ReserveCount);
        Assert.Equal([0L], recordingMeter.SettledTokens);

        var httpFailureResult = await turnHandler.HandleAsync(
            envelope,
            new InventoryTurnControls(
                InventoryGroupEnabled: true,
                WritesEnabled: false,
                MutationIdempotencyKey: null,
                MaxModelSteps: 3,
                MaxToolCalls: 2,
                TotalTokenBudget: 20000,
                CanonicalGroupEnabled: true
            )
        );

        Assert.Equal(InventoryTurnOutcome.ModelFailed, httpFailureResult.Outcome);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(2, recordingMeter.ReserveCount);
        Assert.Single(recordingMeter.SettledTokens);
    }

    [Theory]
    [InlineData(HttpStatusCode.Created)]
    [InlineData(HttpStatusCode.NoContent)]
    [InlineData(HttpStatusCode.Redirect)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Non_200_status_throws_sanitized_exception_without_retry_or_secret_leak(
        HttpStatusCode statusCode
    )
    {
        TrackingStream? trackingStream = null;
        using var handler = new RecordingHandler(
            (_, _) =>
            {
                var response = new HttpResponseMessage(statusCode);
                response.Headers.TryAddWithoutValidation(
                    "X-Provider-Canary",
                    ChatCompletionHttpModelTests.headerCanary
                );
                if (statusCode != HttpStatusCode.NoContent)
                {
                    trackingStream = new TrackingStream(
                        Encoding.UTF8.GetBytes(ChatCompletionHttpModelTests.errorBodyCanary)
                    );
                    response.Content = new StreamContent(trackingStream);
                    response.Content.Headers.ContentType = new MediaTypeHeaderValue(
                        "application/json"
                    );
                }

                return Task.FromResult(response);
            }
        );
        using var model = CreateModel(handler);

        var ex = await Assert.ThrowsAsync<ChatCompletionHttpException>(() =>
            model.SelectDomainAsync(CreateDiscoveryRequest(20000))
        );

        Assert.Equal(1, handler.CallCount);
        AssertSanitizedException(ex);
        if (trackingStream is not null)
        {
            Assert.Equal(0, trackingStream.TotalBytesRead);
            Assert.Equal(1, trackingStream.DisposeCount);
        }
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("text/plain", null)]
    [InlineData("text/html", "utf-8")]
    [InlineData("application/json", "utf-16")]
    [InlineData("application/json", "iso-8859-1")]
    [InlineData("application/json", "us-ascii")]
    [InlineData("application/json", "")]
    public async Task Invalid_content_type_or_charset_is_rejected_without_reading_body(
        string? mediaType,
        string? charset
    )
    {
        var body = new TrackingStream(Encoding.UTF8.GetBytes("{}"));
        using var handler = new RecordingHandler(
            (_, _) =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(body),
                };
                if (mediaType is null)
                {
                    response.Content.Headers.ContentType = null;
                }
                else if (charset == string.Empty)
                {
                    response.Content.Headers.TryAddWithoutValidation(
                        "Content-Type",
                        $"{mediaType}; charset=\"\""
                    );
                }
                else
                {
                    response.Content.Headers.ContentType = new MediaTypeHeaderValue(mediaType)
                    {
                        CharSet = charset,
                    };
                }
                return Task.FromResult(response);
            }
        );
        using var model = CreateModel(handler);

        var ex = await Assert.ThrowsAsync<ChatCompletionHttpException>(() =>
            model.StepAsync(CreateStepRequest(20000))
        );

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(0, body.TotalBytesRead);
        Assert.Equal(1, body.DisposeCount);
        AssertSanitizedException(ex);
    }

    [Theory]
    [InlineData("utf-8")]
    [InlineData("UTF-8")]
    [InlineData("\"utf-8\"")]
    public async Task Json_content_type_with_utf8_charset_is_accepted(string charset)
    {
        const string validJson = """
            {"object":"chat.completion","choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"ok"}}],"usage":{"prompt_tokens":10,"completion_tokens":2,"total_tokens":12}}
            """;
        using var handler = new RecordingHandler(
            (_, _) =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(
                        new MemoryStream(Encoding.UTF8.GetBytes(validJson))
                    ),
                };
                response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json")
                {
                    CharSet = charset,
                };
                return Task.FromResult(response);
            }
        );
        using var model = CreateModel(handler);

        var result = await model.StepAsync(CreateStepRequest(20000));

        Assert.Equal("ok", result.FinalText);
        Assert.Equal(new InventoryTokenUsage(10, 2, InventoryTokenUsageKind.Actual), result.Usage);
    }

    [Fact]
    public async Task Duplicate_content_type_header_is_rejected_without_reading_body()
    {
        var body = new TrackingStream(Encoding.UTF8.GetBytes("{}"));
        using var handler = new RecordingHandler(
            (_, _) =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(body),
                };
                response.Content.Headers.TryAddWithoutValidation(
                    "Content-Type",
                    "application/json"
                );
                response.Content.Headers.TryAddWithoutValidation("Content-Type", "text/plain");
                return Task.FromResult(response);
            }
        );
        using var model = CreateModel(handler);

        var ex = await Assert.ThrowsAsync<ChatCompletionHttpException>(() =>
            model.StepAsync(CreateStepRequest(20000))
        );

        Assert.Equal(0, body.TotalBytesRead);
        Assert.Equal(1, body.DisposeCount);
        AssertSanitizedException(ex);
    }

    [Theory]
    [InlineData("application/json; charset=utf-8; charset=iso-8859-1")]
    [InlineData("application/json; charset=iso-8859-1; charset=utf-8")]
    [InlineData("application/json; charset=utf-8; charset=utf-8")]
    [InlineData("application/json; charset=utf-8; CHARSET=\"UTF-8\"")]
    [InlineData("application/json; charset")]
    [InlineData("application/json; charset=")]
    [InlineData("application/json; charset=utf-8; charset")]
    [InlineData("application/json; charset; charset=utf-8")]
    [InlineData("application/json; charset=utf-8; charset=\"\"")]
    [InlineData("application/json; foo=bar; charset")]
    [InlineData("application/json; charset=\" utf-8 \"")]
    public async Task Ambiguous_or_invalid_raw_content_type_charset_is_rejected_without_reading_body(
        string rawContentType
    )
    {
        var body = new TrackingStream(Encoding.UTF8.GetBytes("{}"));
        using var handler = new RecordingHandler(
            (_, _) =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(body),
                };
                response.Content.Headers.TryAddWithoutValidation("Content-Type", rawContentType);
                return Task.FromResult(response);
            }
        );
        using var model = CreateModel(handler);

        var ex = await Assert.ThrowsAsync<ChatCompletionHttpException>(() =>
            model.StepAsync(CreateStepRequest(20000))
        );

        Assert.Equal(1, handler.CallCount);
        Assert.Equal(0, body.TotalBytesRead);
        Assert.Equal(1, body.DisposeCount);
        AssertSanitizedException(ex);
    }

    [Theory]
    [InlineData("application/json")]
    [InlineData("application/json; foo=bar")]
    [InlineData("application/json; charset=utf-8")]
    [InlineData("application/json; charset=UTF-8")]
    [InlineData("application/json; charset=\"utf-8\"")]
    [InlineData("application/json; charset=\"UTF-8\"")]
    [InlineData("application/json; foo=bar; charset=\"UTF-8\"")]
    public async Task Single_valid_optional_utf8_raw_content_type_is_accepted(string rawContentType)
    {
        using var handler = new RecordingHandler(
            (_, _) =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(
                        new MemoryStream(Encoding.UTF8.GetBytes(CreateValidStopJson("ok")))
                    ),
                };
                response.Content.Headers.TryAddWithoutValidation("Content-Type", rawContentType);
                return Task.FromResult(response);
            }
        );
        using var model = CreateModel(handler);

        var result = await model.StepAsync(CreateStepRequest(20000));

        Assert.Equal("ok", result.FinalText);
        Assert.Equal(new InventoryTokenUsage(20, 5, InventoryTokenUsageKind.Actual), result.Usage);
    }

    [Theory]
    [InlineData("gzip")]
    [InlineData("br")]
    [InlineData("deflate")]
    [InlineData("identity")]
    public async Task Any_content_encoding_header_is_rejected_without_reading_body(string encoding)
    {
        var body = new TrackingStream(Encoding.UTF8.GetBytes("{}"));
        using var handler = new RecordingHandler(
            (_, _) =>
            {
                var response = new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StreamContent(body),
                };
                response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                response.Content.Headers.ContentEncoding.Add(encoding);
                return Task.FromResult(response);
            }
        );
        using var model = CreateModel(handler);

        var ex = await Assert.ThrowsAsync<ChatCompletionHttpException>(() =>
            model.SelectDomainAsync(CreateDiscoveryRequest(20000))
        );

        Assert.Equal(0, body.TotalBytesRead);
        Assert.Equal(1, body.DisposeCount);
        AssertSanitizedException(ex);
    }

    [Fact]
    public async Task Declared_content_length_above_limit_is_rejected_before_opening_stream()
    {
        var streamOpened = false;
        using var handler = new RecordingHandler(
            (_, _) =>
            {
                var content = new NonBufferingStreamContent(
                    () =>
                    {
                        streamOpened = true;
                        return new TrackingStream(Encoding.UTF8.GetBytes("{}"));
                    },
                    declaredLength: ChatCompletionHttpConfiguration.MaxResponseBytes + 1
                );
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                return Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = content }
                );
            }
        );
        using var model = CreateModel(handler);

        var ex = await Assert.ThrowsAsync<ChatCompletionHttpException>(() =>
            model.StepAsync(CreateStepRequest(20000))
        );

        Assert.False(streamOpened);
        AssertSanitizedException(ex);
    }

    [Fact]
    public async Task Unknown_length_oversized_stream_stops_at_reader_limit_plus_one_without_prebuffering()
    {
        var largeBytes = new byte[ChatCompletionHttpConfiguration.MaxResponseBytes + 4096];
        Array.Fill(largeBytes, (byte)' ');
        largeBytes[0] = (byte)'{';
        var trackingStream = new TrackingStream(largeBytes);

        using var handler = new RecordingHandler(
            (_, _) =>
            {
                var content = new NonBufferingStreamContent(
                    () => trackingStream,
                    declaredLength: null
                );
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                return Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = content }
                );
            }
        );
        using var model = CreateModel(handler);

        var ex = await Assert.ThrowsAsync<ChatCompletionHttpException>(() =>
            model.StepAsync(CreateStepRequest(20000))
        );

        Assert.Equal(
            ChatCompletionHttpConfiguration.MaxResponseBytes + 1,
            trackingStream.TotalBytesRead
        );
        Assert.Equal(1, trackingStream.DisposeCount);
        AssertSanitizedException(ex);
    }

    [Fact]
    public async Task Exact_limit_declared_content_length_is_allowed_to_reach_reader()
    {
        var prefix = Encoding.UTF8.GetBytes(
            """{"object":"chat.completion","choices":[{"index":0,"finish_reason":"stop","message":{"role":"assistant","content":"exact"}}],"usage":{"prompt_tokens":10,"completion_tokens":2,"total_tokens":12}}"""
        );
        var exactPayload = new byte[ChatCompletionHttpConfiguration.MaxResponseBytes];
        Array.Fill(exactPayload, (byte)' ');
        prefix.CopyTo(exactPayload, 0);
        var trackingStream = new TrackingStream(exactPayload);

        using var handler = new RecordingHandler(
            (_, _) =>
            {
                var content = new NonBufferingStreamContent(
                    () => trackingStream,
                    declaredLength: ChatCompletionHttpConfiguration.MaxResponseBytes
                );
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                return Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = content }
                );
            }
        );
        using var model = CreateModel(handler);

        var result = await model.StepAsync(CreateStepRequest(20000));

        Assert.Equal("exact", result.FinalText);
        Assert.Equal(1, trackingStream.DisposeCount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{invalid")]
    [InlineData("{\"error\":{\"message\":\"SECRET_PROVIDER_ERROR_BODY_7711\"}}")]
    [InlineData("{\"object\":\"chat.completion\",\"choices\":[]}")]
    public async Task Malformed_or_error_json_payloads_throw_sanitized_exception(string payload)
    {
        using var handler = new RecordingHandler(
            (_, _) => Task.FromResult(CreateJsonResponse(payload))
        );
        using var model = CreateModel(handler);

        var ex = await Assert.ThrowsAsync<ChatCompletionHttpException>(() =>
            model.SelectDomainAsync(CreateDiscoveryRequest(20000))
        );

        Assert.Equal(1, handler.CallCount);
        AssertSanitizedException(ex);
    }

    [Fact]
    public async Task Invalid_utf8_and_unreadable_and_throwing_streams_throw_sanitized_exception()
    {
        using var invalidUtf8Handler = new RecordingHandler(
            (_, _) =>
            {
                var content = new StreamContent(new MemoryStream([0xFF, 0xFE, 0xFD]));
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                return Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = content }
                );
            }
        );
        using var invalidUtf8Model = CreateModel(invalidUtf8Handler);
        AssertSanitizedException(
            await Assert.ThrowsAsync<ChatCompletionHttpException>(() =>
                invalidUtf8Model.StepAsync(CreateStepRequest(20000))
            )
        );

        using var throwingHandler = new RecordingHandler(
            (_, _) =>
            {
                var content = new StreamContent(
                    new FaultingStream(
                        new IOException(ChatCompletionHttpModelTests.exceptionCanary)
                    )
                );
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                return Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = content }
                );
            }
        );
        using var throwingModel = CreateModel(throwingHandler);
        AssertSanitizedException(
            await Assert.ThrowsAsync<ChatCompletionHttpException>(() =>
                throwingModel.StepAsync(CreateStepRequest(20000))
            )
        );
    }

    [Theory]
    [InlineData("http")]
    [InlineData("io")]
    [InlineData("task_canceled")]
    [InlineData("op_canceled")]
    public async Task Transport_or_provider_cancellation_throws_sanitized_exception_not_OperationCanceledException(
        string failureKind
    )
    {
        using var handler = new RecordingHandler(
            (_, _) =>
            {
                Exception ex = failureKind switch
                {
                    "http" => new HttpRequestException(
                        ChatCompletionHttpModelTests.exceptionCanary
                    ),
                    "io" => new IOException(ChatCompletionHttpModelTests.exceptionCanary),
                    "task_canceled" => new TaskCanceledException(
                        ChatCompletionHttpModelTests.exceptionCanary
                    ),
                    _ => new OperationCanceledException(
                        ChatCompletionHttpModelTests.exceptionCanary
                    ),
                };
                return Task.FromException<HttpResponseMessage>(ex);
            }
        );
        using var model = CreateModel(handler);

        var caught = await Assert.ThrowsAsync<ChatCompletionHttpException>(() =>
            model.StepAsync(CreateStepRequest(20000))
        );

        Assert.Equal(1, handler.CallCount);
        AssertSanitizedException(caught);
    }

    [Fact]
    public async Task Pre_canceled_caller_token_propagates_exact_token_without_sending()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        using var handler = new RecordingHandler(
            (_, _) => throw new InvalidOperationException("Must not send.")
        );
        using var model = CreateModel(handler);

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            model.SelectDomainAsync(CreateDiscoveryRequest(20000), cts.Token)
        );

        Assert.Equal(cts.Token, ex.CancellationToken);
        Assert.Equal(0, handler.CallCount);
    }

    [Fact]
    public async Task Caller_cancellation_during_send_and_body_read_propagates_exact_caller_token()
    {
        using var sendCts = new CancellationTokenSource();
        var sendStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        using var sendHandler = new RecordingHandler(
            async (_, ct) =>
            {
                sendStarted.SetResult();
                await Task.Delay(Timeout.Infinite, ct);
                return CreateJsonResponse("{}");
            }
        );
        using var sendModel = CreateModel(sendHandler);

        var sendTask = sendModel.StepAsync(CreateStepRequest(20000), sendCts.Token);
        await sendStarted.Task;
        sendCts.Cancel();
        var sendEx = await Assert.ThrowsAsync<OperationCanceledException>(() => sendTask);
        Assert.Equal(sendCts.Token, sendEx.CancellationToken);

        using var bodyCts = new CancellationTokenSource();
        var readStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var stalledStream = new ControlledStream(onRead: async ct =>
        {
            readStarted.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
            return 0;
        });
        using var bodyHandler = new RecordingHandler(
            (_, _) =>
            {
                var content = new NonBufferingStreamContent(
                    () => stalledStream,
                    declaredLength: null
                );
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                return Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = content }
                );
            }
        );
        using var bodyModel = CreateModel(bodyHandler);

        var bodyTask = bodyModel.SelectDomainAsync(CreateDiscoveryRequest(20000), bodyCts.Token);
        await readStarted.Task;
        bodyCts.Cancel();
        var bodyEx = await Assert.ThrowsAsync<OperationCanceledException>(() => bodyTask);
        Assert.Equal(bodyCts.Token, bodyEx.CancellationToken);
        Assert.Equal(1, stalledStream.DisposeCount);
    }

    [Fact]
    public async Task Virtual_timeout_during_send_or_body_read_throws_sanitized_exception_and_rejects_late_success()
    {
        var clock = new ManualTimeProvider(
            new DateTimeOffset(2026, 12, 31, 6, 0, 0, TimeSpan.Zero)
        );
        var lateSendTcs = new TaskCompletionSource<HttpResponseMessage>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var sendStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var lateBody = new TrackingStream(Encoding.UTF8.GetBytes(CreateValidStopJson("late")));

        using var sendHandler = new RecordingHandler(
            (_, _) =>
            {
                sendStarted.SetResult();
                return lateSendTcs.Task;
            }
        );
        using var sendModel = new ChatCompletionHttpModel(
            ChatCompletionHttpModelTests.apiKeyCanary,
            ChatCompletionHttpModelTests.modelCanary,
            ChatCompletionHttpModelTests.defaultMaxCompletionTokens,
            TimeSpan.FromSeconds(5),
            sendHandler,
            clock
        );

        var sendTask = sendModel.StepAsync(CreateStepRequest(20000));
        await sendStarted.Task;
        clock.Advance(TimeSpan.FromSeconds(5));
        lateSendTcs.SetResult(CreateJsonResponseWithStream(lateBody));

        var sendEx = await Assert.ThrowsAsync<ChatCompletionHttpException>(() => sendTask);
        AssertSanitizedException(sendEx);
        Assert.Equal(1, sendHandler.CallCount);
        Assert.True(await WaitUntilAsync(() => lateBody.DisposeCount == 1));

        // Body read timeout with handler/stream ignoring cancellation and returning late bytes.
        var bodyClock = new ManualTimeProvider(
            new DateTimeOffset(2026, 12, 31, 6, 1, 0, TimeSpan.Zero)
        );
        var readStarted = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var lateReadTcs = new TaskCompletionSource<int>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var validBytes = Encoding.UTF8.GetBytes(CreateValidStopJson("late-body"));
        var bodyStream = new ControlledStream(
            onRead: (buffer, _) =>
            {
                if (!readStarted.Task.IsCompleted)
                {
                    readStarted.SetResult();
                    return lateReadTcs.Task.ContinueWith(
                        t =>
                        {
                            validBytes.CopyTo(buffer);
                            return validBytes.Length;
                        },
                        CancellationToken.None,
                        TaskContinuationOptions.ExecuteSynchronously,
                        TaskScheduler.Default
                    );
                }

                return Task.FromResult(0);
            }
        );

        using var bodyHandler = new RecordingHandler(
            (_, _) =>
            {
                var content = new NonBufferingStreamContent(() => bodyStream, declaredLength: null);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
                return Task.FromResult(
                    new HttpResponseMessage(HttpStatusCode.OK) { Content = content }
                );
            }
        );
        using var bodyModel = new ChatCompletionHttpModel(
            ChatCompletionHttpModelTests.apiKeyCanary,
            ChatCompletionHttpModelTests.modelCanary,
            ChatCompletionHttpModelTests.defaultMaxCompletionTokens,
            TimeSpan.FromSeconds(5),
            bodyHandler,
            bodyClock
        );

        var bodyTask = bodyModel.StepAsync(CreateStepRequest(20000));
        await readStarted.Task;
        bodyClock.Advance(TimeSpan.FromSeconds(5));
        lateReadTcs.SetResult(validBytes.Length);

        var bodyEx = await Assert.ThrowsAsync<ChatCompletionHttpException>(() => bodyTask);
        AssertSanitizedException(bodyEx);
        Assert.Equal(1, bodyHandler.CallCount);
        Assert.Equal(1, bodyStream.DisposeCount);
    }

    [Fact]
    public async Task Response_completing_just_before_virtual_timeout_succeeds()
    {
        var clock = new ManualTimeProvider(
            new DateTimeOffset(2026, 12, 31, 6, 5, 0, TimeSpan.Zero)
        );
        using var handler = new RecordingHandler(
            (_, _) =>
            {
                clock.Advance(TimeSpan.FromMilliseconds(4999));
                return Task.FromResult(CreateJsonResponse(CreateValidStopJson("on-time")));
            }
        );
        using var model = new ChatCompletionHttpModel(
            ChatCompletionHttpModelTests.apiKeyCanary,
            ChatCompletionHttpModelTests.modelCanary,
            ChatCompletionHttpModelTests.defaultMaxCompletionTokens,
            TimeSpan.FromSeconds(5),
            handler,
            clock
        );

        var result = await model.StepAsync(CreateStepRequest(20000));

        Assert.Equal("on-time", result.FinalText);
    }

    [Fact]
    public async Task Pending_stream_acquisition_timeout_disposes_late_stream_without_read_or_retry()
    {
        var clock = new ManualTimeProvider(
            new DateTimeOffset(2026, 12, 31, 6, 6, 0, TimeSpan.Zero)
        );
        var streamRequested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var deferredStreamTcs = new TaskCompletionSource<Stream>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var content = new DeferredStreamContent(streamRequested, deferredStreamTcs.Task);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var handler = new RecordingHandler(
            (_, _) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content })
        );
        using var model = new ChatCompletionHttpModel(
            ChatCompletionHttpModelTests.apiKeyCanary,
            ChatCompletionHttpModelTests.modelCanary,
            ChatCompletionHttpModelTests.defaultMaxCompletionTokens,
            TimeSpan.FromSeconds(5),
            handler,
            clock
        );

        var callTask = model.StepAsync(CreateStepRequest(20000));
        await streamRequested.Task.WaitAsync(TimeSpan.FromSeconds(5));
        clock.Advance(TimeSpan.FromSeconds(5));

        var ex = await Assert.ThrowsAsync<ChatCompletionHttpException>(() =>
            callTask.WaitAsync(TimeSpan.FromSeconds(5))
        );

        AssertSanitizedException(ex);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, content.DisposeCount);
        Assert.False(deferredStreamTcs.Task.IsCompleted);

        var lateStream = new TrackingStream(Encoding.UTF8.GetBytes(CreateValidStopJson("late")));
        deferredStreamTcs.SetResult(lateStream);

        Assert.True(await WaitUntilAsync(() => lateStream.DisposeCount == 1));
        Assert.Equal(1, lateStream.DisposeCount);
        Assert.Equal(0, lateStream.TotalBytesRead);
    }

    [Fact]
    public async Task Pending_stream_acquisition_caller_cancel_disposes_late_stream_without_read_or_retry()
    {
        using var callerCts = new CancellationTokenSource();
        var streamRequested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var deferredStreamTcs = new TaskCompletionSource<Stream>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var content = new DeferredStreamContent(streamRequested, deferredStreamTcs.Task);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var handler = new RecordingHandler(
            (_, _) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content })
        );
        using var model = CreateModel(handler);

        var callTask = model.SelectDomainAsync(CreateDiscoveryRequest(20000), callerCts.Token);
        await streamRequested.Task.WaitAsync(TimeSpan.FromSeconds(5));
        callerCts.Cancel();

        var ex = await Assert.ThrowsAsync<OperationCanceledException>(() =>
            callTask.WaitAsync(TimeSpan.FromSeconds(5))
        );

        Assert.Equal(callerCts.Token, ex.CancellationToken);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, content.DisposeCount);
        Assert.False(deferredStreamTcs.Task.IsCompleted);

        var lateStream = new TrackingStream(Encoding.UTF8.GetBytes(CreateValidStopJson("late")));
        deferredStreamTcs.SetResult(lateStream);

        Assert.True(await WaitUntilAsync(() => lateStream.DisposeCount == 1));
        Assert.Equal(1, lateStream.DisposeCount);
        Assert.Equal(0, lateStream.TotalBytesRead);
    }

    [Fact]
    public async Task Pending_stream_acquisition_late_fault_is_observed_without_unobserved_exception()
    {
        var injectedFault = new IOException(ChatCompletionHttpModelTests.exceptionCanary);
        var sawUnobserved = 0;

        void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs args)
        {
            if (
                args.Exception.Flatten().InnerExceptions.Any(e => ReferenceEquals(e, injectedFault))
            )
            {
                Interlocked.Exchange(ref sawUnobserved, 1);
                args.SetObserved();
            }
        }

        TaskScheduler.UnobservedTaskException += OnUnobserved;
        try
        {
            var (callCount, contentDisposeCount) = await TriggerTimedOutPendingStreamFaultAsync(
                injectedFault
            );

            Assert.Equal(1, callCount);
            Assert.Equal(1, contentDisposeCount);

            await Task.Delay(25);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            Assert.Equal(0, Volatile.Read(ref sawUnobserved));
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
        }
    }

    [Fact]
    public async Task Deferred_stream_completing_before_timeout_succeeds_and_response_disposes_it_once()
    {
        var clock = new ManualTimeProvider(
            new DateTimeOffset(2026, 12, 31, 6, 7, 0, TimeSpan.Zero)
        );
        var streamRequested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var deferredStreamTcs = new TaskCompletionSource<Stream>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var content = new DeferredStreamContent(streamRequested, deferredStreamTcs.Task);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var handler = new RecordingHandler(
            (_, _) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content })
        );
        using var model = new ChatCompletionHttpModel(
            ChatCompletionHttpModelTests.apiKeyCanary,
            ChatCompletionHttpModelTests.modelCanary,
            ChatCompletionHttpModelTests.defaultMaxCompletionTokens,
            TimeSpan.FromSeconds(5),
            handler,
            clock
        );

        var stream = new TrackingStream(Encoding.UTF8.GetBytes(CreateValidStopJson("deferred-ok")));
        var callTask = model.StepAsync(CreateStepRequest(20000));
        await streamRequested.Task.WaitAsync(TimeSpan.FromSeconds(5));
        deferredStreamTcs.SetResult(stream);

        var result = await callTask.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal("deferred-ok", result.FinalText);
        Assert.Equal(1, handler.CallCount);
        Assert.Equal(1, content.DisposeCount);
        Assert.Equal(1, stream.DisposeCount);
        Assert.True(stream.TotalBytesRead > 0);
    }

    [System.Runtime.CompilerServices.MethodImpl(
        System.Runtime.CompilerServices.MethodImplOptions.NoInlining
    )]
    private static async Task<(
        int CallCount,
        int ContentDisposeCount
    )> TriggerTimedOutPendingStreamFaultAsync(Exception injectedFault)
    {
        var clock = new ManualTimeProvider(
            new DateTimeOffset(2026, 12, 31, 6, 8, 0, TimeSpan.Zero)
        );
        var streamRequested = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var deferredStreamTcs = new TaskCompletionSource<Stream>(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var content = new DeferredStreamContent(streamRequested, deferredStreamTcs.Task);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using var handler = new RecordingHandler(
            (_, _) =>
                Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = content })
        );
        using var model = new ChatCompletionHttpModel(
            ChatCompletionHttpModelTests.apiKeyCanary,
            ChatCompletionHttpModelTests.modelCanary,
            ChatCompletionHttpModelTests.defaultMaxCompletionTokens,
            TimeSpan.FromSeconds(5),
            handler,
            clock
        );

        var callTask = model.StepAsync(CreateStepRequest(20000));
        await streamRequested.Task.WaitAsync(TimeSpan.FromSeconds(5));
        clock.Advance(TimeSpan.FromSeconds(5));

        var ex = await Assert.ThrowsAsync<ChatCompletionHttpException>(() =>
            callTask.WaitAsync(TimeSpan.FromSeconds(5))
        );
        AssertSanitizedException(ex);

        deferredStreamTcs.SetException(injectedFault);
        return (handler.CallCount, content.DisposeCount);
    }

    [Fact]
    public async Task Concurrent_overlapping_calls_stay_isolated_with_distinct_requests()
    {
        var call1Entered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var call2Entered = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var releaseCall1 = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously
        );
        var requests = new System.Collections.Concurrent.ConcurrentBag<HttpRequestMessage>();
        var callIndex = 0;

        using var handler = new RecordingHandler(
            async (req, _) =>
            {
                requests.Add(req);
                var current = Interlocked.Increment(ref callIndex);
                if (current == 1)
                {
                    call1Entered.SetResult();
                    await releaseCall1.Task;
                    return CreateJsonResponse(CreateValidStopJson("reply-first"));
                }

                call2Entered.SetResult();
                return CreateJsonResponse(CreateValidStopJson("reply-second"));
            }
        );
        using var model = CreateModel(handler);

        var firstTask = model.SelectDomainAsync(CreateDiscoveryRequest(20000));
        await call1Entered.Task;
        var secondTask = model.StepAsync(CreateStepRequest(20000));
        await call2Entered.Task;

        var secondResult = await secondTask;
        releaseCall1.SetResult();
        var firstResult = await firstTask;

        Assert.Equal("reply-first", firstResult.FinalText);
        Assert.Equal("reply-second", secondResult.FinalText);
        Assert.Equal(2, handler.CallCount);
        var requestArray = requests.ToArray();
        Assert.NotSame(requestArray[0], requestArray[1]);
    }

    [Fact]
    public async Task Dispose_is_idempotent_disposes_handler_once_and_blocks_subsequent_calls()
    {
        using var handler = new RecordingHandler(
            (_, _) => Task.FromResult(CreateJsonResponse(CreateValidStopJson("ok")))
        );
        var model = CreateModel(handler);

        model.Dispose();
        model.Dispose();

        Assert.Equal(1, handler.DisposeCalls);
        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            model.SelectDomainAsync(CreateDiscoveryRequest(20000))
        );
        await Assert.ThrowsAsync<ObjectDisposedException>(() =>
            model.StepAsync(CreateStepRequest(20000))
        );
        Assert.Equal(0, handler.CallCount);
    }

    private static ChatCompletionHttpModel CreateModel(HttpMessageHandler handler) =>
        new(
            ChatCompletionHttpModelTests.apiKeyCanary,
            ChatCompletionHttpModelTests.modelCanary,
            ChatCompletionHttpModelTests.defaultMaxCompletionTokens,
            ChatCompletionHttpModelTests.defaultTimeout,
            handler
        );

    private static InventoryDomainDiscoveryRequest CreateDiscoveryRequest(
        int remainingTokenBudget
    ) =>
        new(
            CorrelationId: ChatCompletionHttpModelTests.correlationId,
            UserText: ChatCompletionHttpModelTests.userTextCanary,
            AvailableDomains: ChatCompletionHttpModelTests.defaultDomains,
            RemainingTokenBudget: remainingTokenBudget
        );

    private static InventoryTurnModelRequest CreateStepRequest(int remainingTokenBudget) =>
        new(
            CorrelationId: ChatCompletionHttpModelTests.correlationId,
            UserText: ChatCompletionHttpModelTests.userTextCanary,
            AvailableTools: ChatCompletionHttpModelTests.toolBinder.DiscoverTools(
                ChatCompletionHttpModelTests.readOnlyInventoryPolicy
            ),
            RemainingTokenBudget: remainingTokenBudget,
            ToolObservations: []
        );

    private static string CreateValidStopJson(string content) =>
        "{\"object\":\"chat.completion\",\"choices\":[{\"index\":0,\"finish_reason\":\"stop\",\"message\":{\"role\":\"assistant\",\"content\":\""
        + content
        + "\"}}],\"usage\":{\"prompt_tokens\":20,\"completion_tokens\":5,\"total_tokens\":25}}";

    private static HttpResponseMessage CreateJsonResponse(string json)
    {
        var content = new ByteArrayContent(Encoding.UTF8.GetBytes(json));
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static HttpResponseMessage CreateJsonResponseWithStream(Stream stream)
    {
        var content = new StreamContent(stream);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static void AssertWireRequest(CapturedRequest captured, byte[] expectedBody)
    {
        Assert.Equal(HttpMethod.Post, captured.Method);
        Assert.Equal(ChatCompletionHttpModelTests.expectedEndpoint, captured.RequestUri);
        Assert.Equal(HttpVersion.Version11, captured.Version);
        Assert.Equal(HttpVersionPolicy.RequestVersionExact, captured.VersionPolicy);
        Assert.Equal("Bearer", captured.AuthScheme);
        Assert.Equal(ChatCompletionHttpModelTests.apiKeyCanary, captured.AuthParameter);
        Assert.Equal(["application/json"], captured.AcceptValues);
        Assert.Equal("application/json", captured.ContentType);
        Assert.Null(captured.ContentTypeCharSet);
        Assert.Equal(["Accept", "Authorization"], captured.HeaderNames);
        Assert.Equal(["Content-Length", "Content-Type"], captured.ContentHeaderNames);
        Assert.Equal(expectedBody, captured.Body);
        var bodyText = Encoding.UTF8.GetString(captured.Body);
        Assert.DoesNotContain(ChatCompletionHttpModelTests.correlationId.ToString("D"), bodyText);
    }

    private static void AssertSanitizedException(Exception ex)
    {
        Assert.IsType<ChatCompletionHttpException>(ex);
        Assert.Null(ex.InnerException);
        Assert.Empty(ex.Data);
        var text = ex.ToString();
        Assert.DoesNotContain(ChatCompletionHttpModelTests.apiKeyCanary, text);
        Assert.DoesNotContain(ChatCompletionHttpModelTests.modelCanary, text);
        Assert.DoesNotContain(ChatCompletionHttpModelTests.userTextCanary, text);
        Assert.DoesNotContain(ChatCompletionHttpModelTests.errorBodyCanary, text);
        Assert.DoesNotContain(ChatCompletionHttpModelTests.exceptionCanary, text);
        Assert.DoesNotContain(ChatCompletionHttpModelTests.headerCanary, text);
        Assert.DoesNotContain("api.openai.com", text);
    }

    private static async Task<CapturedRequest> CaptureAsync(
        HttpRequestMessage req,
        CancellationToken ct
    )
    {
        var body = req.Content is null
            ? []
            : await req.Content.ReadAsByteArrayAsync(ct).ConfigureAwait(false);
        var contentHeaderNames = req.Content is null
            ? Array.Empty<string>()
            : req
                .Content.Headers.Select(h => h.Key)
                .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        return new CapturedRequest(
            RequestRef: req,
            Method: req.Method,
            RequestUri: req.RequestUri?.AbsoluteUri,
            Version: req.Version,
            VersionPolicy: req.VersionPolicy,
            AuthScheme: req.Headers.Authorization?.Scheme,
            AuthParameter: req.Headers.Authorization?.Parameter,
            AcceptValues: req.Headers.Accept.Select(a => a.ToString()).ToArray(),
            ContentType: req.Content?.Headers.ContentType?.MediaType,
            ContentTypeCharSet: req.Content?.Headers.ContentType?.CharSet,
            HeaderNames: req.Headers.Select(h => h.Key)
                .OrderBy(k => k, StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            ContentHeaderNames: contentHeaderNames,
            Body: body
        );
    }

    private static async Task<bool> WaitUntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 100; i++)
        {
            if (condition())
            {
                return true;
            }

            await Task.Delay(5);
        }

        return condition();
    }

    private sealed class CapturedRequest
    {
        public CapturedRequest(
            HttpRequestMessage RequestRef,
            HttpMethod Method,
            string? RequestUri,
            Version Version,
            HttpVersionPolicy VersionPolicy,
            string? AuthScheme,
            string? AuthParameter,
            string[] AcceptValues,
            string? ContentType,
            string? ContentTypeCharSet,
            string[] HeaderNames,
            string[] ContentHeaderNames,
            byte[] Body
        )
        {
            this.RequestRef = RequestRef;
            this.Method = Method;
            this.RequestUri = RequestUri;
            this.Version = Version;
            this.VersionPolicy = VersionPolicy;
            this.AuthScheme = AuthScheme;
            this.AuthParameter = AuthParameter;
            this.AcceptValues = AcceptValues;
            this.ContentType = ContentType;
            this.ContentTypeCharSet = ContentTypeCharSet;
            this.HeaderNames = HeaderNames;
            this.ContentHeaderNames = ContentHeaderNames;
            this.Body = Body;
        }

        public HttpRequestMessage RequestRef { get; }
        public HttpMethod Method { get; }
        public string? RequestUri { get; }
        public Version Version { get; }
        public HttpVersionPolicy VersionPolicy { get; }
        public string? AuthScheme { get; }
        public string? AuthParameter { get; }
        public string[] AcceptValues { get; }
        public string? ContentType { get; }
        public string? ContentTypeCharSet { get; }
        public string[] HeaderNames { get; }
        public string[] ContentHeaderNames { get; }
        public byte[] Body { get; }

        public int RequestDisposeObserved
        {
            get
            {
                try
                {
                    _ = this.RequestRef.Content?.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                    return 0;
                }
                catch (ObjectDisposedException)
                {
                    return 1;
                }
            }
        }
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        private readonly Func<
            HttpRequestMessage,
            CancellationToken,
            Task<HttpResponseMessage>
        > send;
        private int callCount;
        private int disposeCalls;

        public RecordingHandler(
            Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send
        )
        {
            this.send = send;
        }

        public int CallCount => Volatile.Read(ref this.callCount);
        public int DisposeCalls => Volatile.Read(ref this.disposeCalls);

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            Interlocked.Increment(ref this.callCount);
            return this.send(request, cancellationToken);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Interlocked.Increment(ref this.disposeCalls);
            }

            base.Dispose(disposing);
        }
    }

    private sealed class TrackingStream : Stream
    {
        private readonly byte[] data;
        private int position;
        private int totalBytesRead;
        private int disposeCount;

        public TrackingStream(byte[] data)
        {
            this.data = data;
        }

        public int TotalBytesRead => Volatile.Read(ref this.totalBytesRead);
        public int DisposeCount => Volatile.Read(ref this.disposeCount);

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
            var remaining = this.data.Length - this.position;
            if (remaining <= 0)
            {
                return ValueTask.FromResult(0);
            }

            var toCopy = Math.Min(remaining, buffer.Length);
            this.data.AsSpan(this.position, toCopy).CopyTo(buffer.Span);
            this.position += toCopy;
            Interlocked.Add(ref this.totalBytesRead, toCopy);
            return ValueTask.FromResult(toCopy);
        }

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Interlocked.Increment(ref this.disposeCount);
            }

            base.Dispose(disposing);
        }
    }

    private sealed class NonBufferingStreamContent : HttpContent
    {
        private readonly Func<Stream> streamFactory;
        private readonly long? declaredLength;

        public NonBufferingStreamContent(Func<Stream> streamFactory, long? declaredLength)
        {
            this.streamFactory = streamFactory;
            this.declaredLength = declaredLength;
            if (declaredLength.HasValue)
            {
                this.Headers.ContentLength = declaredLength.Value;
            }
        }

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            throw new NotSupportedException();

        protected override bool TryComputeLength(out long length)
        {
            if (this.declaredLength.HasValue)
            {
                length = this.declaredLength.Value;
                return true;
            }

            length = 0;
            return false;
        }

        protected override Task<Stream> CreateContentReadStreamAsync(
            CancellationToken cancellationToken
        ) => Task.FromResult(this.streamFactory());
    }

    private sealed class DeferredStreamContent : HttpContent
    {
        private readonly TaskCompletionSource streamRequested;
        private readonly Task<Stream> streamTask;
        private int disposeCount;

        public DeferredStreamContent(TaskCompletionSource streamRequested, Task<Stream> streamTask)
        {
            this.streamRequested = streamRequested;
            this.streamTask = streamTask;
        }

        public int DisposeCount => Volatile.Read(ref this.disposeCount);

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            throw new NotSupportedException();

        protected override bool TryComputeLength(out long length)
        {
            length = 0;
            return false;
        }

        protected override Task<Stream> CreateContentReadStreamAsync(
            CancellationToken cancellationToken
        )
        {
            this.streamRequested.TrySetResult();
            return this.streamTask;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Interlocked.Increment(ref this.disposeCount);
            }

            base.Dispose(disposing);
        }
    }

    private sealed class FaultingStream : Stream
    {
        private readonly Exception exception;

        public FaultingStream(Exception exception)
        {
            this.exception = exception;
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

        public override ValueTask<int> ReadAsync(
            Memory<byte> buffer,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromException<int>(this.exception);

        public override int Read(byte[] buffer, int offset, int count) => throw this.exception;

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }

    private sealed class ControlledStream : Stream
    {
        private readonly Func<Memory<byte>, CancellationToken, Task<int>> onRead;
        private int disposeCount;

        public ControlledStream(Func<CancellationToken, Task<int>> onRead)
            : this((_, ct) => onRead(ct)) { }

        public ControlledStream(Func<Memory<byte>, CancellationToken, Task<int>> onRead)
        {
            this.onRead = onRead;
        }

        public int DisposeCount => Volatile.Read(ref this.disposeCount);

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
        ) => new(this.onRead(buffer, cancellationToken));

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override void Flush() => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) =>
            throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                Interlocked.Increment(ref this.disposeCount);
            }

            base.Dispose(disposing);
        }
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        private readonly object syncRoot = new();
        private readonly List<ManualTimer> timers = [];
        private DateTimeOffset utcNow;

        public ManualTimeProvider(DateTimeOffset startUtc)
        {
            this.utcNow = startUtc;
        }

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public override DateTimeOffset GetUtcNow()
        {
            lock (this.syncRoot)
            {
                return this.utcNow;
            }
        }

        public override long GetTimestamp()
        {
            lock (this.syncRoot)
            {
                return this.utcNow.UtcTicks;
            }
        }

        public override ITimer CreateTimer(
            TimerCallback callback,
            object? state,
            TimeSpan dueTime,
            TimeSpan period
        )
        {
            lock (this.syncRoot)
            {
                var timer = new ManualTimer(this, callback, state, this.utcNow, dueTime);
                this.timers.Add(timer);
                return timer;
            }
        }

        public void Advance(TimeSpan delta)
        {
            List<ManualTimer> toFire;
            lock (this.syncRoot)
            {
                this.utcNow = this.utcNow.Add(delta);
                toFire = this
                    .timers.Where(t =>
                        !t.Disposed && t.DueUtc.HasValue && t.DueUtc.Value <= this.utcNow
                    )
                    .ToList();
                foreach (var timer in toFire)
                {
                    timer.ClearDue();
                }
            }

            foreach (var timer in toFire)
            {
                timer.Fire();
            }
        }

        private void RemoveTimer(ManualTimer timer)
        {
            lock (this.syncRoot)
            {
                this.timers.Remove(timer);
            }
        }

        private sealed class ManualTimer : ITimer
        {
            private readonly ManualTimeProvider owner;
            private readonly TimerCallback callback;
            private readonly object? state;

            public ManualTimer(
                ManualTimeProvider owner,
                TimerCallback callback,
                object? state,
                DateTimeOffset now,
                TimeSpan dueTime
            )
            {
                this.owner = owner;
                this.callback = callback;
                this.state = state;
                this.DueUtc = dueTime == Timeout.InfiniteTimeSpan ? null : now.Add(dueTime);
            }

            public DateTimeOffset? DueUtc { get; private set; }
            public bool Disposed { get; private set; }

            public void ClearDue() => this.DueUtc = null;

            public void Fire()
            {
                if (!this.Disposed)
                {
                    this.callback(this.state);
                }
            }

            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                if (this.Disposed)
                {
                    return false;
                }

                this.DueUtc =
                    dueTime == Timeout.InfiniteTimeSpan
                        ? null
                        : this.owner.GetUtcNow().Add(dueTime);
                return true;
            }

            public void Dispose()
            {
                this.Disposed = true;
                this.DueUtc = null;
                this.owner.RemoveTimer(this);
            }

            public ValueTask DisposeAsync()
            {
                this.Dispose();
                return ValueTask.CompletedTask;
            }
        }
    }

    private sealed class FakeActorContext : IApplicationActorContext
    {
        public FakeActorContext(Guid userId)
        {
            this.UserId = userId;
        }

        public Guid UserId { get; }
        public bool CanMutateDomain => false;
    }

    private sealed class RecordingTokenMeter : IInventoryTokenMeter
    {
        public int ReserveCount { get; private set; }
        public List<long> SettledTokens { get; } = [];

        public Task<InventoryTokenAdmission> ReserveAsync(
            Guid ownerUserId,
            Guid correlationId,
            int requestedTokens,
            CancellationToken cancellationToken = default
        )
        {
            this.ReserveCount++;
            return Task.FromResult(
                InventoryTokenAdmission.Granted(
                    Guid.NewGuid(),
                    requestedTokens,
                    new DateOnly(2026, 12, 31)
                )
            );
        }

        public Task<InventoryTokenSettlementStatus> SettleAsync(
            Guid ownerUserId,
            InventoryTokenAdmission admission,
            long chargedTokens,
            CancellationToken cancellationToken = default
        )
        {
            this.SettledTokens.Add(chargedTokens);
            return Task.FromResult(InventoryTokenSettlementStatus.Settled);
        }
    }

    private sealed class UnusedToolAdapter : IInventoryToolAdapter
    {
        public Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
            InventoryDetailedQuery query,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Must not dispatch tools.");

        public Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
            InventoryPackageHistoryQuery query,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Must not dispatch tools.");

        public Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
            InventoryReceiptArguments arguments,
            string idempotencyKey,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Must not dispatch tools.");
    }

    private sealed class UnusedCanonicalQueries : ICanonicalIngredientQueries
    {
        public Task<QueryResult<CanonicalIngredientSearchPage>> SearchAsync(
            CanonicalIngredientSearchQuery query,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Must not dispatch canonical queries.");
    }
}
