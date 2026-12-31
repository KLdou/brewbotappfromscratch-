using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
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
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Filters;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Inventory.Queries;
using BrewBotApp.Application.Inventory.Receipts;
using BrewBotApp.Infrastructure.Ai;

namespace BrewBotApp.Infrastructure.Tests.Ai;

internal sealed class ChatCompletionDialogueHarness : IDisposable
{
    public const string ApiKey = "sk-synthetic-dialogue-test-key";
    public const string ModelName = "gpt-synthetic-dialogue-1";
    public const int DefaultMaxCompletionTokens = 256;
    public const int DefaultTotalTokenBudget = 20000;
    public const string ServerIdempotencyKey = "srv-dialogue-receipt-key-01";
    public const string SecretInternalReasonCanary = "SECRET_INTERNAL_REASON_CANARY_991";
    public const string ExpectedEndpoint = "https://api.openai.com/v1/chat/completions";

    public static readonly Guid OwnerUserId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid OtherUserId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public static readonly Guid MagnumCanonicalId = Guid.Parse(
        "05df9845-6c03-4be8-ba7c-000000000001"
    );
    public static readonly Guid PilsnerCanonicalId = Guid.Parse(
        "05df9845-6c03-4be8-ba7c-000000000002"
    );
    public static readonly Guid OtherPackageId = Guid.Parse("05df9845-6c03-4be8-ba7c-000000000003");
    public static readonly Guid SelectedPackageId = Guid.Parse(
        "05df9845-6c03-4be8-ba7c-000000000004"
    );
    public static readonly Guid InternalInventoryItemIdCanary = Guid.Parse(
        "99999999-8888-7777-6666-555555555555"
    );
    public static readonly DateOnly DefaultUsageDay = new(2026, 12, 31);
    public static readonly InventoryTurnConversationScope DefaultScope = new(
        BotKey: "telegram:synthetic",
        ChatKey: "chat-42",
        ChannelOrThreadKey: "main"
    );

    private readonly ScriptedHttpHandler httpHandler;
    private readonly ChatCompletionHttpModel model;

    public ChatCompletionDialogueHarness(Guid? actorUserId = null, bool canMutateDomain = false)
    {
        this.Events = [];
        this.Actor = new SyntheticActorContext(
            actorUserId ?? ChatCompletionDialogueHarness.OwnerUserId,
            canMutateDomain
        );
        this.InventoryQueries = new RecordingInventoryQueries(this.Events);
        this.PackageQueries = new RecordingInventoryPackageQueries(this.Events);
        this.ReceiptCommands = new RecordingInventoryReceiptCommands(this.Events);
        this.CanonicalQueries = new RecordingCanonicalIngredientQueries(this.Events);
        this.Meter = new RecordingTokenMeter(this.Events);
        this.ToolBinder = new InventoryToolBinder();
        this.ToolAdapter = new InventoryToolAdapter(
            this.InventoryQueries,
            this.PackageQueries,
            this.ReceiptCommands,
            this.Actor
        );
        this.httpHandler = new ScriptedHttpHandler(this.Events);
        this.model = new ChatCompletionHttpModel(
            ChatCompletionDialogueHarness.ApiKey,
            ChatCompletionDialogueHarness.ModelName,
            ChatCompletionDialogueHarness.DefaultMaxCompletionTokens,
            TimeSpan.FromSeconds(10),
            this.httpHandler
        );
        this.Handler = new InventoryTextTurnHandler(
            this.Actor,
            this.ToolBinder,
            this.ToolAdapter,
            this.CanonicalQueries,
            this.model,
            this.model,
            this.Meter
        );
    }

    public List<string> Events { get; }
    public SyntheticActorContext Actor { get; }
    public RecordingInventoryQueries InventoryQueries { get; }
    public RecordingInventoryPackageQueries PackageQueries { get; }
    public RecordingInventoryReceiptCommands ReceiptCommands { get; }
    public RecordingCanonicalIngredientQueries CanonicalQueries { get; }
    public RecordingTokenMeter Meter { get; }
    public InventoryToolBinder ToolBinder { get; }
    public InventoryToolAdapter ToolAdapter { get; }
    public InventoryTextTurnHandler Handler { get; }
    public IReadOnlyList<CapturedHttpRequest> Requests => this.httpHandler.Requests;

    public void EnqueueJsonResponse(string json) => this.httpHandler.EnqueueJson(json);

    public void EnqueueToolCallResponse(
        string callId,
        string toolName,
        string argumentsJson,
        int promptTokens,
        int completionTokens
    )
    {
        var totalTokens = promptTokens + completionTokens;
        var payload = JsonSerializer.Serialize(
            new
            {
                @object = "chat.completion",
                choices = new[]
                {
                    new
                    {
                        index = 0,
                        finish_reason = "tool_calls",
                        message = new
                        {
                            role = "assistant",
                            content = (string?)null,
                            tool_calls = new[]
                            {
                                new
                                {
                                    id = callId,
                                    type = "function",
                                    function = new { name = toolName, arguments = argumentsJson },
                                },
                            },
                        },
                    },
                },
                usage = new
                {
                    prompt_tokens = promptTokens,
                    completion_tokens = completionTokens,
                    total_tokens = totalTokens,
                },
            }
        );
        this.EnqueueJsonResponse(payload);
    }

    public void EnqueueSelectDomainResponse(
        string callId,
        string domain,
        int promptTokens,
        int completionTokens
    )
    {
        var argumentsJson = JsonSerializer.Serialize(new { domain });
        this.EnqueueToolCallResponse(
            callId,
            "select_domain",
            argumentsJson,
            promptTokens,
            completionTokens
        );
    }

    public void EnqueueTextResponse(string content, int promptTokens, int completionTokens)
    {
        var totalTokens = promptTokens + completionTokens;
        var payload = JsonSerializer.Serialize(
            new
            {
                @object = "chat.completion",
                choices = new[]
                {
                    new
                    {
                        index = 0,
                        finish_reason = "stop",
                        message = new { role = "assistant", content },
                    },
                },
                usage = new
                {
                    prompt_tokens = promptTokens,
                    completion_tokens = completionTokens,
                    total_tokens = totalTokens,
                },
            }
        );
        this.EnqueueJsonResponse(payload);
    }

    public static InventoryVerifiedTurnEnvelope CreateEnvelope(
        string text,
        InventoryTurnContextSelection? selection = null,
        Guid? correlationId = null,
        Guid? resolvedUserId = null,
        Guid? contextOwnerUserId = null,
        bool isIdentityAllowed = true,
        bool isIdentityActive = true
    )
    {
        var userId = resolvedUserId ?? ChatCompletionDialogueHarness.OwnerUserId;
        InventoryTrustedTurnContext? trustedContext = selection is null
            ? null
            : new InventoryTrustedTurnContext(
                OwnerUserId: contextOwnerUserId ?? userId,
                ConversationScope: ChatCompletionDialogueHarness.DefaultScope,
                Selection: selection
            );

        return new InventoryVerifiedTurnEnvelope(
            CorrelationId: correlationId ?? Guid.Parse("11111111-1111-1111-1111-111111111111"),
            ResolvedUserId: userId,
            IsIdentityAllowed: isIdentityAllowed,
            IsIdentityActive: isIdentityActive,
            UpdateKind: InventoryTurnUpdateKind.TextMessage,
            Text: text,
            ConversationScope: ChatCompletionDialogueHarness.DefaultScope,
            TrustedContext: trustedContext
        );
    }

    public static InventoryTurnControls CreateControls(
        bool writesEnabled = false,
        string? mutationIdempotencyKey = null,
        bool inventoryGroupEnabled = true,
        bool canonicalGroupEnabled = true,
        int maxModelSteps = 5,
        int maxToolCalls = 3,
        int totalTokenBudget = ChatCompletionDialogueHarness.DefaultTotalTokenBudget
    ) =>
        new(
            InventoryGroupEnabled: inventoryGroupEnabled,
            WritesEnabled: writesEnabled,
            MutationIdempotencyKey: mutationIdempotencyKey,
            MaxModelSteps: maxModelSteps,
            MaxToolCalls: maxToolCalls,
            TotalTokenBudget: totalTokenBudget,
            CanonicalGroupEnabled: canonicalGroupEnabled
        );

    public static void AssertWireBasics(CapturedHttpRequest request)
    {
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal(
            ChatCompletionDialogueHarness.ExpectedEndpoint,
            request.RequestUri?.AbsoluteUri
        );
        Assert.Equal(HttpVersion.Version11, request.Version);
        Assert.Equal("Bearer", request.AuthorizationScheme);
        Assert.Equal(ChatCompletionDialogueHarness.ApiKey, request.AuthorizationParameter);
        Assert.Equal("application/json", request.ContentTypeMediaType);

        using var doc = request.ParseBody();
        var root = doc.RootElement;
        Assert.Equal(
            ChatCompletionDialogueHarness.ModelName,
            root.GetProperty("model").GetString()
        );
        Assert.False(root.GetProperty("stream").GetBoolean());
        Assert.False(root.GetProperty("store").GetBoolean());
        Assert.Equal(1, root.GetProperty("n").GetInt32());
        Assert.Equal("auto", root.GetProperty("tool_choice").GetString());
        Assert.False(root.GetProperty("parallel_tool_calls").GetBoolean());
        Assert.True(root.GetProperty("max_completion_tokens").GetInt32() > 0);
    }

    public static string[] ReadToolNames(JsonElement root)
    {
        if (!root.TryGetProperty("tools", out var tools))
        {
            return [];
        }

        var names = new List<string>();
        foreach (var tool in tools.EnumerateArray())
        {
            Assert.Equal("function", tool.GetProperty("type").GetString());
            names.Add(tool.GetProperty("function").GetProperty("name").GetString()!);
        }

        return names.ToArray();
    }

    public static string[] ReadSelectDomainEnum(JsonElement root)
    {
        var tool = root.GetProperty("tools")[0].GetProperty("function");
        Assert.Equal("select_domain", tool.GetProperty("name").GetString());
        var enumValues = tool.GetProperty("parameters")
            .GetProperty("properties")
            .GetProperty("domain")
            .GetProperty("enum");

        var domains = new List<string>();
        foreach (var value in enumValues.EnumerateArray())
        {
            domains.Add(value.GetString()!);
        }

        return domains.ToArray();
    }

    public static JsonDocument ParseUserContent(JsonElement root)
    {
        var messages = root.GetProperty("messages");
        var userMessage = messages[1];
        Assert.Equal("user", userMessage.GetProperty("role").GetString());
        return JsonDocument.Parse(userMessage.GetProperty("content").GetString()!);
    }

    public static (
        string CallId,
        string ToolName,
        string ArgumentsJson,
        string ToolCallId,
        string Content
    ) ReadObservationPair(JsonElement root, int assistantMessageIndex)
    {
        var messages = root.GetProperty("messages");
        var assistant = messages[assistantMessageIndex];
        var tool = messages[assistantMessageIndex + 1];

        Assert.Equal("assistant", assistant.GetProperty("role").GetString());
        Assert.Equal(JsonValueKind.Null, assistant.GetProperty("content").ValueKind);
        var toolCalls = assistant.GetProperty("tool_calls");
        Assert.Equal(1, toolCalls.GetArrayLength());

        var call = toolCalls[0];
        Assert.Equal("function", call.GetProperty("type").GetString());
        var function = call.GetProperty("function");

        Assert.Equal("tool", tool.GetProperty("role").GetString());
        return (
            call.GetProperty("id").GetString()!,
            function.GetProperty("name").GetString()!,
            function.GetProperty("arguments").GetString()!,
            tool.GetProperty("tool_call_id").GetString()!,
            tool.GetProperty("content").GetString()!
        );
    }

    public static void AssertAllRequestsDistinct(IReadOnlyList<CapturedHttpRequest> requests)
    {
        for (var i = 0; i < requests.Count; i++)
        {
            Assert.True(requests[i].Body.Length > 0);
            for (var j = i + 1; j < requests.Count; j++)
            {
                Assert.NotSame(requests[i].RequestRef, requests[j].RequestRef);
            }
        }
    }

    public void Dispose() => this.model.Dispose();

    internal sealed record CapturedHttpRequest(
        HttpRequestMessage RequestRef,
        HttpMethod Method,
        Uri? RequestUri,
        Version Version,
        string? AuthorizationScheme,
        string? AuthorizationParameter,
        string? ContentTypeMediaType,
        byte[] Body
    )
    {
        public JsonDocument ParseBody() => JsonDocument.Parse(this.Body);
    }

    internal sealed class ScriptedHttpHandler : HttpMessageHandler
    {
        private readonly List<string> events;
        private readonly Queue<string> responses = new();
        private readonly List<CapturedHttpRequest> requests = [];

        public ScriptedHttpHandler(List<string> events)
        {
            this.events = events;
        }

        public IReadOnlyList<CapturedHttpRequest> Requests => this.requests;

        public void EnqueueJson(string json) => this.responses.Enqueue(json);

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken
        )
        {
            var body = request.Content is null
                ? []
                : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            this.requests.Add(
                new CapturedHttpRequest(
                    request,
                    request.Method,
                    request.RequestUri,
                    request.Version,
                    request.Headers.Authorization?.Scheme,
                    request.Headers.Authorization?.Parameter,
                    request.Content?.Headers.ContentType?.MediaType,
                    body
                )
            );
            this.events.Add("http");

            if (this.responses.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Unexpected HTTP request #{this.requests.Count} with no scripted response queued."
                );
            }

            var json = this.responses.Dequeue();
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(json))),
            };
            response.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json")
            {
                CharSet = "utf-8",
            };
            return response;
        }
    }

    internal sealed class SyntheticActorContext : IApplicationActorContext
    {
        public SyntheticActorContext(Guid userId, bool canMutateDomain)
        {
            this.UserId = userId;
            this.CanMutateDomain = canMutateDomain;
        }

        public Guid UserId { get; }
        public bool CanMutateDomain { get; }
    }

    internal sealed class RecordingTokenMeter : IInventoryTokenMeter
    {
        private readonly List<string> events;
        private readonly Queue<InventoryTokenAdmission> queuedReserves = new();
        private int nextAttemptNumber;

        public RecordingTokenMeter(List<string> events)
        {
            this.events = events;
        }

        public List<(
            Guid OwnerUserId,
            Guid CorrelationId,
            int RequestedTokens
        )> ReserveCalls { get; } = [];
        public List<(
            Guid OwnerUserId,
            InventoryTokenAdmission Admission,
            long ChargedTokens
        )> SettleCalls { get; } = [];

        public void EnqueueReserve(InventoryTokenAdmission admission) =>
            this.queuedReserves.Enqueue(admission);

        public Task<InventoryTokenAdmission> ReserveAsync(
            Guid ownerUserId,
            Guid correlationId,
            int requestedTokens,
            CancellationToken cancellationToken = default
        )
        {
            this.events.Add("reserve");
            this.ReserveCalls.Add((ownerUserId, correlationId, requestedTokens));
            if (this.queuedReserves.Count > 0)
            {
                return Task.FromResult(this.queuedReserves.Dequeue());
            }

            this.nextAttemptNumber++;
            var attemptId = Guid.Parse($"aaaaaaaa-0000-0000-0000-{this.nextAttemptNumber:D12}");
            return Task.FromResult(
                InventoryTokenAdmission.Granted(
                    attemptId,
                    requestedTokens,
                    ChatCompletionDialogueHarness.DefaultUsageDay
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
            this.events.Add("settle");
            this.SettleCalls.Add((ownerUserId, admission, chargedTokens));
            return Task.FromResult(InventoryTokenSettlementStatus.Settled);
        }
    }

    internal sealed class RecordingInventoryQueries : IInventoryQueries
    {
        private readonly List<string> events;

        public RecordingInventoryQueries(List<string> events)
        {
            this.events = events;
        }

        public List<InventoryDetailedQuery> DetailedCalls { get; } = [];
        public Func<
            InventoryDetailedQuery,
            QueryResult<InventoryDetailedPage>
        >? DetailedHandler { get; set; }

        public Task<QueryResult<InventoryCommonPage>> GetCommonAsync(
            InventoryCommonQuery query,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Unexpected GetCommonAsync call.");

        public Task<QueryResult<InventoryDetailedPage>> GetDetailedAsync(
            InventoryDetailedQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.events.Add("inventory:detailed");
            this.DetailedCalls.Add(query);
            if (this.DetailedHandler is null)
            {
                throw new InvalidOperationException("Unexpected GetDetailedAsync call.");
            }

            return Task.FromResult(this.DetailedHandler(query));
        }
    }

    internal sealed class RecordingInventoryPackageQueries : IInventoryPackageQueries
    {
        private readonly List<string> events;

        public RecordingInventoryPackageQueries(List<string> events)
        {
            this.events = events;
        }

        public List<InventoryPackageHistoryQuery> HistoryCalls { get; } = [];
        public Func<
            InventoryPackageHistoryQuery,
            QueryResult<InventoryPackageHistoryPage>
        >? HistoryHandler { get; set; }

        public Task<QueryResult<InventoryPackagePage>> ListPackagesAsync(
            InventoryPackageFilter query,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Unexpected ListPackagesAsync call.");

        public Task<QueryResult<InventoryPackageDetails>> GetPackageAsync(
            InventoryPackageQuery query,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Unexpected GetPackageAsync call.");

        public Task<QueryResult<InventoryPackageHistoryPage>> ListPackageHistoryAsync(
            InventoryPackageHistoryQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.events.Add("inventory:history");
            this.HistoryCalls.Add(query);
            if (this.HistoryHandler is null)
            {
                throw new InvalidOperationException("Unexpected ListPackageHistoryAsync call.");
            }

            return Task.FromResult(this.HistoryHandler(query));
        }
    }

    internal sealed class RecordingInventoryReceiptCommands : IInventoryReceiptCommands
    {
        private readonly List<string> events;

        public RecordingInventoryReceiptCommands(List<string> events)
        {
            this.events = events;
        }

        public List<RecordInventoryReceiptCommand> Calls { get; } = [];
        public Func<
            RecordInventoryReceiptCommand,
            CommandResult<RecordInventoryReceiptResult>
        >? ReceiptHandler { get; set; }

        public Task<CommandResult<RecordInventoryReceiptResult>> RecordReceiptAsync(
            RecordInventoryReceiptCommand command,
            CancellationToken cancellationToken = default
        )
        {
            this.events.Add("inventory:receipt");
            this.Calls.Add(command);
            if (this.ReceiptHandler is null)
            {
                throw new InvalidOperationException("Unexpected RecordReceiptAsync call.");
            }

            return Task.FromResult(this.ReceiptHandler(command));
        }
    }

    internal sealed class RecordingCanonicalIngredientQueries : ICanonicalIngredientQueries
    {
        private readonly List<string> events;

        public RecordingCanonicalIngredientQueries(List<string> events)
        {
            this.events = events;
        }

        public List<CanonicalIngredientSearchQuery> Calls { get; } = [];
        public Func<
            CanonicalIngredientSearchQuery,
            QueryResult<CanonicalIngredientSearchPage>
        >? SearchHandler { get; set; }

        public Task<QueryResult<CanonicalIngredientSearchPage>> SearchAsync(
            CanonicalIngredientSearchQuery query,
            CancellationToken cancellationToken = default
        )
        {
            this.events.Add("canonical:search");
            this.Calls.Add(query);
            if (this.SearchHandler is null)
            {
                throw new InvalidOperationException("Unexpected canonical SearchAsync call.");
            }

            return Task.FromResult(this.SearchHandler(query));
        }
    }
}
