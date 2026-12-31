using System.Reflection;
using BrewBotApp.Application.Communication.Turns;
using BrewBotApp.Infrastructure.Ai;
using BrewBotApp.Infrastructure.Telegram;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Ai;

public sealed class ChatCompletionHttpDiTests
{
    private const string unusedConnectionString =
        "Host=localhost;Database=unused_model_di_test;Username=unused";
    private const string validBotToken = "424242:synthetic_model_di_token-01";
    private const string validWebhookSecret = "Wh_ModelDi_Secret-01_Az9";
    private const string validApiKey = "sk-proj_Test-01.safe~+Ab==";
    private const string validModel = "ft:gpt-4o-mini:org:name:2026";
    private const int validMaxCompletionTokens = 256;
    private static readonly TimeSpan validTimeout = TimeSpan.FromSeconds(30);

    [Fact]
    public void Public_surface_is_minimal_and_adapter_types_are_internal()
    {
        Assert.True(typeof(ChatCompletionModelServiceCollectionExtensions).IsPublic);
        Assert.False(typeof(ChatCompletionHttpModel).IsPublic);
        Assert.False(typeof(ChatCompletionHttpConfiguration).IsPublic);
        Assert.False(typeof(ChatCompletionHttpException).IsPublic);

        var methods = typeof(ChatCompletionModelServiceCollectionExtensions)
            .GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .ToArray();
        Assert.Single(methods);
        Assert.Equal("AddChatCompletionModels", methods[0].Name);
        Assert.Equal(typeof(IServiceCollection), methods[0].ReturnType);
        Assert.Equal(
            [
                typeof(IServiceCollection),
                typeof(string),
                typeof(string),
                typeof(int),
                typeof(TimeSpan),
            ],
            methods[0].GetParameters().Select(p => p.ParameterType).ToArray()
        );

        var infraAssembly = typeof(ChatCompletionModelServiceCollectionExtensions).Assembly;
        var friendAssemblies = infraAssembly
            .GetCustomAttributes<System.Runtime.CompilerServices.InternalsVisibleToAttribute>()
            .Select(a => a.AssemblyName)
            .ToArray();
        Assert.DoesNotContain(
            friendAssemblies,
            name => name.Contains("Api", StringComparison.OrdinalIgnoreCase)
        );
    }

    [Fact]
    public void AddChatCompletionModels_rejects_null_services()
    {
        IServiceCollection? services = null;
        Assert.Throws<ArgumentNullException>(() =>
            ChatCompletionModelServiceCollectionExtensions.AddChatCompletionModels(
                services!,
                ChatCompletionHttpDiTests.validApiKey,
                ChatCompletionHttpDiTests.validModel,
                ChatCompletionHttpDiTests.validMaxCompletionTokens,
                ChatCompletionHttpDiTests.validTimeout
            )
        );
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(" sk-abc")]
    [InlineData("sk-abc ")]
    [InlineData("Bearer sk-abc")]
    [InlineData("sk-abc\r\nX-Test:1")]
    [InlineData("sk-abc\tdef")]
    [InlineData("sk-тест")]
    [InlineData("sk:abc")]
    [InlineData("sk;abc")]
    [InlineData("sk,abc")]
    [InlineData("sk\"abc")]
    [InlineData("sk'abc")]
    [InlineData("sk\\abc")]
    [InlineData("sk?abc")]
    [InlineData("sk=abc")]
    [InlineData("=")]
    public void AddChatCompletionModels_rejects_invalid_api_keys_without_mutation_or_leak(
        string? invalidKey
    )
    {
        var services = new ServiceCollection();
        var ex = Assert.Throws<ArgumentException>(() =>
            services.AddChatCompletionModels(
                invalidKey!,
                ChatCompletionHttpDiTests.validModel,
                ChatCompletionHttpDiTests.validMaxCompletionTokens,
                ChatCompletionHttpDiTests.validTimeout
            )
        );

        Assert.Empty(services);
        if (!string.IsNullOrEmpty(invalidKey))
        {
            Assert.DoesNotContain(invalidKey, ex.Message);
        }
    }

    [Fact]
    public void AddChatCompletionModels_enforces_api_key_and_model_length_boundaries()
    {
        var key512 = new string('a', 512);
        var key513 = new string('a', 513);
        var model128 = new string('m', 128);
        var model129 = new string('m', 129);

        var okServices = new ServiceCollection();
        okServices.AddChatCompletionModels(key512, model128, 1, TimeSpan.FromSeconds(60));
        Assert.NotEmpty(okServices);

        var tooLongKey = new ServiceCollection();
        var keyEx = Assert.Throws<ArgumentException>(() =>
            tooLongKey.AddChatCompletionModels(key513, model128, 1, TimeSpan.FromSeconds(60))
        );
        Assert.Empty(tooLongKey);
        Assert.DoesNotContain(key513, keyEx.Message);

        var tooLongModel = new ServiceCollection();
        var modelEx = Assert.Throws<ArgumentException>(() =>
            tooLongModel.AddChatCompletionModels(key512, model129, 1, TimeSpan.FromSeconds(60))
        );
        Assert.Empty(tooLongModel);
        Assert.DoesNotContain(model129, modelEx.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("gpt 4o")]
    [InlineData("gpt/4o")]
    [InlineData("gpt?4o")]
    [InlineData("gpt-тест")]
    [InlineData("gpt\n4o")]
    public void AddChatCompletionModels_rejects_invalid_models_without_mutation_or_leak(
        string? invalidModel
    )
    {
        var services = new ServiceCollection();
        var ex = Assert.Throws<ArgumentException>(() =>
            services.AddChatCompletionModels(
                ChatCompletionHttpDiTests.validApiKey,
                invalidModel!,
                ChatCompletionHttpDiTests.validMaxCompletionTokens,
                ChatCompletionHttpDiTests.validTimeout
            )
        );

        Assert.Empty(services);
        if (!string.IsNullOrEmpty(invalidModel))
        {
            Assert.DoesNotContain(invalidModel, ex.Message);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void AddChatCompletionModels_rejects_nonpositive_max_completion_tokens_without_mutation(
        int invalidCap
    )
    {
        var services = new ServiceCollection();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            services.AddChatCompletionModels(
                ChatCompletionHttpDiTests.validApiKey,
                ChatCompletionHttpDiTests.validModel,
                invalidCap,
                ChatCompletionHttpDiTests.validTimeout
            )
        );
        Assert.Empty(services);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(60001)]
    public void AddChatCompletionModels_rejects_invalid_timeout_without_mutation(int timeoutMs)
    {
        var services = new ServiceCollection();
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            services.AddChatCompletionModels(
                ChatCompletionHttpDiTests.validApiKey,
                ChatCompletionHttpDiTests.validModel,
                ChatCompletionHttpDiTests.validMaxCompletionTokens,
                TimeSpan.FromMilliseconds(timeoutMs)
            )
        );
        Assert.Empty(services);
    }

    [Fact]
    public void AddChatCompletionModels_rejects_unkeyed_conflicts_without_partial_mutation_and_allows_keyed()
    {
        var discoveryConflict = new ServiceCollection();
        discoveryConflict.AddSingleton<IInventoryDomainDiscoveryModel>(new StubModel());
        Assert.Throws<InvalidOperationException>(() =>
            discoveryConflict.AddChatCompletionModels(
                ChatCompletionHttpDiTests.validApiKey,
                ChatCompletionHttpDiTests.validModel,
                ChatCompletionHttpDiTests.validMaxCompletionTokens,
                ChatCompletionHttpDiTests.validTimeout
            )
        );
        Assert.Single(discoveryConflict);

        var stepConflict = new ServiceCollection();
        stepConflict.AddScoped<IInventoryTextTurnModel>(_ => new StubModel());
        Assert.Throws<InvalidOperationException>(() =>
            stepConflict.AddChatCompletionModels(
                ChatCompletionHttpDiTests.validApiKey,
                ChatCompletionHttpDiTests.validModel,
                ChatCompletionHttpDiTests.validMaxCompletionTokens,
                ChatCompletionHttpDiTests.validTimeout
            )
        );
        Assert.Single(stepConflict);

        var adapterConflict = new ServiceCollection();
        adapterConflict.AddSingleton(
            ChatCompletionHttpModel.Create(
                ChatCompletionHttpDiTests.validApiKey,
                ChatCompletionHttpDiTests.validModel,
                ChatCompletionHttpDiTests.validMaxCompletionTokens,
                ChatCompletionHttpDiTests.validTimeout
            )
        );
        Assert.Throws<InvalidOperationException>(() =>
            adapterConflict.AddChatCompletionModels(
                ChatCompletionHttpDiTests.validApiKey,
                ChatCompletionHttpDiTests.validModel,
                ChatCompletionHttpDiTests.validMaxCompletionTokens,
                ChatCompletionHttpDiTests.validTimeout
            )
        );
        Assert.Single(adapterConflict);

        var duplicate = new ServiceCollection();
        duplicate.AddChatCompletionModels(
            ChatCompletionHttpDiTests.validApiKey,
            ChatCompletionHttpDiTests.validModel,
            ChatCompletionHttpDiTests.validMaxCompletionTokens,
            ChatCompletionHttpDiTests.validTimeout
        );
        var beforeCount = duplicate.Count;
        Assert.Throws<InvalidOperationException>(() =>
            duplicate.AddChatCompletionModels(
                ChatCompletionHttpDiTests.validApiKey,
                ChatCompletionHttpDiTests.validModel,
                ChatCompletionHttpDiTests.validMaxCompletionTokens,
                ChatCompletionHttpDiTests.validTimeout
            )
        );
        Assert.Equal(beforeCount, duplicate.Count);

        var keyed = new ServiceCollection();
        keyed.AddKeyedSingleton<IInventoryDomainDiscoveryModel>("other", new StubModel());
        keyed.AddKeyedSingleton<IInventoryTextTurnModel>("other", new StubModel());
        keyed.AddChatCompletionModels(
            ChatCompletionHttpDiTests.validApiKey,
            ChatCompletionHttpDiTests.validModel,
            ChatCompletionHttpDiTests.validMaxCompletionTokens,
            ChatCompletionHttpDiTests.validTimeout
        );
        using var provider = keyed.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var d1 = provider.GetRequiredService<IInventoryDomainDiscoveryModel>();
        var s1 = provider.GetRequiredService<IInventoryTextTurnModel>();
        Assert.Same(d1, s1);
        Assert.IsType<ChatCompletionHttpModel>(d1);
    }

    [Fact]
    public void AddChatCompletionModels_registers_lazy_singleton_aliases_with_no_extra_services_and_idempotent_disposal()
    {
        var services = new ServiceCollection();
        services.AddChatCompletionModels(
            ChatCompletionHttpDiTests.validApiKey,
            ChatCompletionHttpDiTests.validModel,
            ChatCompletionHttpDiTests.validMaxCompletionTokens,
            ChatCompletionHttpDiTests.validTimeout
        );

        Assert.DoesNotContain(services, d => d.ServiceType == typeof(IConfiguration));
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(HttpClient));
        Assert.DoesNotContain(
            services,
            d => d.ServiceType.FullName == "Microsoft.Extensions.Hosting.IHostedService"
        );
        Assert.DoesNotContain(
            services,
            d => d.ServiceType.FullName == "System.Net.Http.IHttpClientFactory"
        );
        Assert.All(services, d => Assert.Equal(ServiceLifetime.Singleton, d.Lifetime));

        var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var discovery = provider.GetRequiredService<IInventoryDomainDiscoveryModel>();
        var step = provider.GetRequiredService<IInventoryTextTurnModel>();
        Assert.Same(discovery, step);

        provider.Dispose();
    }

    [Fact]
    public void Opt_in_graph_integrates_with_telegram_ordinary_runtime_and_validates_scopes_without_live_io()
    {
        var defaultServices = new ServiceCollection();
        defaultServices.AddBrewBotPersistence(ChatCompletionHttpDiTests.unusedConnectionString);
        defaultServices.AddBrewBotApplication();
        Assert.DoesNotContain(
            defaultServices,
            d => d.ServiceType == typeof(IInventoryDomainDiscoveryModel)
        );
        Assert.DoesNotContain(
            defaultServices,
            d => d.ServiceType == typeof(IInventoryTextTurnModel)
        );
        Assert.DoesNotContain(
            defaultServices,
            d => d.ServiceType == typeof(ChatCompletionHttpModel)
        );

        var optInServices = new ServiceCollection();
        optInServices.AddBrewBotPersistence(ChatCompletionHttpDiTests.unusedConnectionString);
        optInServices.AddBrewBotApplication();
        optInServices.AddChatCompletionModels(
            ChatCompletionHttpDiTests.validApiKey,
            ChatCompletionHttpDiTests.validModel,
            ChatCompletionHttpDiTests.validMaxCompletionTokens,
            ChatCompletionHttpDiTests.validTimeout
        );
        optInServices.AddTelegramRuntime(
            ChatCompletionHttpDiTests.validBotToken,
            ChatCompletionHttpDiTests.validWebhookSecret,
            new TelegramOrdinaryTextSettings(
                maxModelSteps: 4,
                maxToolCalls: 2,
                turnTokenBudget: 2000,
                dailyTokenLimit: 10000
            )
        );

        using var provider = optInServices.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
        var discovery = provider.GetRequiredService<IInventoryDomainDiscoveryModel>();
        var step = provider.GetRequiredService<IInventoryTextTurnModel>();
        var runtime = provider.GetRequiredService<ITelegramOrdinaryTextRuntime>();

        Assert.NotNull(runtime);
        Assert.Same(discovery, step);
        Assert.IsType<ChatCompletionHttpModel>(discovery);
    }

    private sealed class StubModel : IInventoryDomainDiscoveryModel, IInventoryTextTurnModel
    {
        public Task<InventoryDomainDiscoveryResult> SelectDomainAsync(
            InventoryDomainDiscoveryRequest request,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Stub must not run.");

        public Task<InventoryTurnModelStepResult> StepAsync(
            InventoryTurnModelRequest request,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Stub must not run.");
    }
}
