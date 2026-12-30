using System.Collections.ObjectModel;
using BrewBotApp.BrewingCalculations.Common;
using BrewBotApp.BrewingCalculations.Recipes;

namespace BrewBotApp.Application.Tests.BrewSessions;

internal sealed class BrewSessionForecastCalculatorSpy : IBrewRecipeAndBatchCalculator
{
    private readonly BrewRecipeAndBatchCalculator inner = new();
    private readonly Func<
        RecipeSummaryRequest,
        int,
        CalculationResult<RecipeSummaryData>?
    >? summaryOverride;
    private readonly List<BatchRecalculationRequest> batchRequests = [];
    private readonly List<RecipeSummaryRequest> summaryRequests = [];
    private readonly List<BitternessRequest> bitternessRequests = [];
    private readonly List<ColorRequest> colorRequests = [];
    private readonly ReadOnlyCollection<BatchRecalculationRequest> batchRequestsView;
    private readonly ReadOnlyCollection<RecipeSummaryRequest> summaryRequestsView;
    private readonly ReadOnlyCollection<BitternessRequest> bitternessRequestsView;
    private readonly ReadOnlyCollection<ColorRequest> colorRequestsView;

    public BrewSessionForecastCalculatorSpy(
        Func<RecipeSummaryRequest, int, CalculationResult<RecipeSummaryData>?>? summaryOverride =
            null
    )
    {
        this.summaryOverride = summaryOverride;
        this.batchRequestsView = this.batchRequests.AsReadOnly();
        this.summaryRequestsView = this.summaryRequests.AsReadOnly();
        this.bitternessRequestsView = this.bitternessRequests.AsReadOnly();
        this.colorRequestsView = this.colorRequests.AsReadOnly();
    }

    public IReadOnlyList<BatchRecalculationRequest> BatchRequests => this.batchRequestsView;
    public IReadOnlyList<RecipeSummaryRequest> SummaryRequests => this.summaryRequestsView;
    public IReadOnlyList<BitternessRequest> BitternessRequests => this.bitternessRequestsView;
    public IReadOnlyList<ColorRequest> ColorRequests => this.colorRequestsView;

    public int BatchCallCount => this.batchRequests.Count;
    public int SummaryCallCount => this.summaryRequests.Count;
    public int BitternessCallCount => this.bitternessRequests.Count;
    public int ColorCallCount => this.colorRequests.Count;

    public BatchRecalculationRequest? LastBatchRequest =>
        this.batchRequests.Count > 0 ? this.batchRequests[^1] : null;

    public RecipeSummaryRequest? LastSummaryRequest =>
        this.summaryRequests.Count > 0 ? this.summaryRequests[^1] : null;

    public BitternessRequest? LastBitternessRequest =>
        this.bitternessRequests.Count > 0 ? this.bitternessRequests[^1] : null;

    public ColorRequest? LastColorRequest =>
        this.colorRequests.Count > 0 ? this.colorRequests[^1] : null;

    public CalculationResult<OriginalGravityData> CalculateOriginalGravity(
        OriginalGravityRequest request
    ) => this.inner.CalculateOriginalGravity(request);

    public CalculationResult<BatchRecalculationData> RecalculateBatchForGrainBillChange(
        BatchRecalculationRequest request
    )
    {
        this.batchRequests.Add(request);
        return this.inner.RecalculateBatchForGrainBillChange(request);
    }

    public CalculationResult<BitternessData> CalculateBitterness(BitternessRequest request)
    {
        this.bitternessRequests.Add(request);
        return this.inner.CalculateBitterness(request);
    }

    public CalculationResult<ColorData> CalculateColor(ColorRequest request)
    {
        this.colorRequests.Add(request);
        return this.inner.CalculateColor(request);
    }

    public CalculationResult<FermentationAndAlcoholData> CalculateFermentationAndAlcohol(
        FermentationAndAlcoholRequest request
    ) => this.inner.CalculateFermentationAndAlcohol(request);

    public CalculationResult<HopSubstitutionData> SubstituteHop(HopSubstitutionRequest request) =>
        this.inner.SubstituteHop(request);

    public CalculationResult<FermentableSubstitutionData> SubstituteFermentable(
        FermentableSubstitutionRequest request
    ) => this.inner.SubstituteFermentable(request);

    public CalculationResult<HopAgingData> CalculateAgedHopAlphaAcid(HopAgingRequest request) =>
        this.inner.CalculateAgedHopAlphaAcid(request);

    public CalculationResult<RecipeScalingData> ScaleRecipe(RecipeScalingRequest request) =>
        this.inner.ScaleRecipe(request);

    public CalculationResult<RecipeSummaryData> CalculateRecipeSummary(RecipeSummaryRequest request)
    {
        this.summaryRequests.Add(request);
        if (this.summaryOverride is not null)
        {
            var injected = this.summaryOverride(request, this.summaryRequests.Count);
            if (injected is not null)
            {
                return injected;
            }
        }

        return this.inner.CalculateRecipeSummary(request);
    }
}
