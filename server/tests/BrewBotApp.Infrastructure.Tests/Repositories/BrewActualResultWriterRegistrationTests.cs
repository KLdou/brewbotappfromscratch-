using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultWriterRegistrationTests
{
    private const string dummyConnectionString = "Host=localhost;Database=unused;Username=u";

    [Fact]
    public async Task AddBrewBotPersistence_alone_registers_writer_and_calculator_and_resolves_in_scope_without_io()
    {
        var services = new ServiceCollection();
        services.AddBrewBotPersistence(dummyConnectionString);

        var writerDesc = Assert.Single(
            services,
            d => d.ServiceType == typeof(IBrewActualResultWriter)
        );
        Assert.Equal(ServiceLifetime.Scoped, writerDesc.Lifetime);
        Assert.Equal(typeof(BrewActualResultWriter), writerDesc.ImplementationType);

        var calcDesc = Assert.Single(
            services,
            d => d.ServiceType == typeof(IBrewActualResultCalculator)
        );
        Assert.Equal(ServiceLifetime.Scoped, calcDesc.Lifetime);

        var recipeCalcDesc = Assert.Single(
            services,
            d => d.ServiceType == typeof(IBrewRecipeAndBatchCalculator)
        );
        Assert.Equal(ServiceLifetime.Singleton, recipeCalcDesc.Lifetime);

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = false }
        );
        await using var scope1 = provider.CreateAsyncScope();
        var w1a = scope1.ServiceProvider.GetRequiredService<IBrewActualResultWriter>();
        var w1b = scope1.ServiceProvider.GetRequiredService<IBrewActualResultWriter>();
        Assert.IsType<BrewActualResultWriter>(w1a);
        Assert.Same(w1a, w1b);

        await using var scope2 = provider.CreateAsyncScope();
        var w2 = scope2.ServiceProvider.GetRequiredService<IBrewActualResultWriter>();
        Assert.NotSame(w1a, w2);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Both_registration_orders_keep_single_calculator_descriptor_and_resolve_writer(
        bool applicationFirst
    )
    {
        var services = new ServiceCollection();
        if (applicationFirst)
        {
            services.AddBrewBotApplication();
            services.AddBrewBotPersistence(dummyConnectionString);
        }
        else
        {
            services.AddBrewBotPersistence(dummyConnectionString);
            services.AddBrewBotApplication();
        }

        Assert.Single(services, d => d.ServiceType == typeof(IBrewActualResultCalculator));
        Assert.Single(services, d => d.ServiceType == typeof(IBrewRecipeAndBatchCalculator));
        Assert.Single(services, d => d.ServiceType == typeof(IBrewActualResultWriter));

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = false }
        );
        await using var scope = provider.CreateAsyncScope();
        var writer = scope.ServiceProvider.GetRequiredService<IBrewActualResultWriter>();
        Assert.IsType<BrewActualResultWriter>(writer);
    }

    [Fact]
    public async Task Pre_registered_calculator_implementations_are_not_overridden_by_AddBrewBotApplication_or_AddBrewBotPersistence()
    {
        var customCalc = new StubActualResultCalculator();
        var customRecipeCalc = new StubRecipeCalculator();

        var services = new ServiceCollection();
        services.AddScoped<IBrewActualResultCalculator>(_ => customCalc);
        services.AddSingleton<IBrewRecipeAndBatchCalculator>(customRecipeCalc);
        services.AddBrewBotPersistence(dummyConnectionString);
        services.AddBrewBotApplication();

        Assert.Single(services, d => d.ServiceType == typeof(IBrewActualResultCalculator));
        Assert.Single(services, d => d.ServiceType == typeof(IBrewRecipeAndBatchCalculator));

        await using var provider = services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = false }
        );
        await using var scope = provider.CreateAsyncScope();
        Assert.Same(
            customCalc,
            scope.ServiceProvider.GetRequiredService<IBrewActualResultCalculator>()
        );
        Assert.Same(
            customRecipeCalc,
            scope.ServiceProvider.GetRequiredService<IBrewRecipeAndBatchCalculator>()
        );
        Assert.IsType<BrewActualResultWriter>(
            scope.ServiceProvider.GetRequiredService<IBrewActualResultWriter>()
        );
    }

    private sealed class StubActualResultCalculator : IBrewActualResultCalculator
    {
        public CommandResult<BrewActualResultSnapshot> Calculate(BrewActualResultFacts facts) =>
            CommandResult<BrewActualResultSnapshot>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "Stub")
            );
    }

    private sealed class StubRecipeCalculator : IBrewRecipeAndBatchCalculator
    {
        private readonly BrewRecipeAndBatchCalculator inner = new();

        public CalculationResult<OriginalGravityData> CalculateOriginalGravity(
            OriginalGravityRequest request
        ) => this.inner.CalculateOriginalGravity(request);

        public CalculationResult<FermentationAndAlcoholData> CalculateFermentationAndAlcohol(
            FermentationAndAlcoholRequest request
        ) => this.inner.CalculateFermentationAndAlcohol(request);

        public CalculationResult<BitternessData> CalculateBitterness(BitternessRequest request) =>
            this.inner.CalculateBitterness(request);

        public CalculationResult<BatchRecalculationData> RecalculateBatchForGrainBillChange(
            BatchRecalculationRequest request
        ) => this.inner.RecalculateBatchForGrainBillChange(request);

        public CalculationResult<ColorData> CalculateColor(ColorRequest request) =>
            this.inner.CalculateColor(request);

        public CalculationResult<HopSubstitutionData> SubstituteHop(
            HopSubstitutionRequest request
        ) => this.inner.SubstituteHop(request);

        public CalculationResult<FermentableSubstitutionData> SubstituteFermentable(
            FermentableSubstitutionRequest request
        ) => this.inner.SubstituteFermentable(request);

        public CalculationResult<HopAgingData> CalculateAgedHopAlphaAcid(HopAgingRequest request) =>
            this.inner.CalculateAgedHopAlphaAcid(request);

        public CalculationResult<RecipeScalingData> ScaleRecipe(RecipeScalingRequest request) =>
            this.inner.ScaleRecipe(request);

        public CalculationResult<RecipeSummaryData> CalculateRecipeSummary(
            RecipeSummaryRequest request
        ) => this.inner.CalculateRecipeSummary(request);
    }
}
