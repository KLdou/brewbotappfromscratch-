using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;
using static BrewBotApp.Infrastructure.Tests.Repositories.BrewActualResultWriterTestData;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewActualResultWriterMissingCodesTests
{
    private sealed class OverrideMissingCodesCalculator(
        IBrewActualResultCalculator inner,
        IReadOnlyList<string>? overrideCodes
    ) : IBrewActualResultCalculator
    {
        public CommandResult<BrewActualResultSnapshot> Calculate(BrewActualResultFacts facts)
        {
            var real = inner.Calculate(facts);
            if (!real.IsSuccess || real.Value is null)
            {
                return real;
            }

            return CommandResult<BrewActualResultSnapshot>.Success(
                real.Value with
                {
                    MissingInputCodes = overrideCodes!,
                }
            );
        }
    }

    public static IEnumerable<object?[]> InvalidMissingCodeSets()
    {
        yield return [null];
        yield return [new string?[] { "OG_MISSING", null }];
        yield return [new[] { "OG_MISSING", string.Empty }];
        yield return [new[] { "OG_MISSING", "   \t " }];
        yield return [new[] { "CODE_A", "CODE_B", "CODE_A" }];
    }

    [Theory]
    [MemberData(nameof(InvalidMissingCodeSets))]
    public async Task StageAsync_rejects_invalid_missing_input_codes_before_first_add(
        IReadOnlyList<string>? invalidCodes
    )
    {
        var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: null));
        var calculator = new OverrideMissingCodesCalculator(CreateRealCalculator(), invalidCodes);
        var writer = new BrewActualResultWriter(uow, calculator);

        var res = await writer.StageAsync(DefaultContext());

        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error?.Kind);
        Assert.Equal("CalculationSnapshot", res.Error?.Field);
        Assert.Empty(uow.AddedEntities);
    }

    [Fact]
    public async Task StageAsync_accepts_empty_and_distinct_ordinal_missing_codes_preserving_exact_contents_and_order()
    {
        // 1. Empty collection
        {
            var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: null));
            var calculator = new OverrideMissingCodesCalculator(CreateRealCalculator(), []);
            var writer = new BrewActualResultWriter(uow, calculator);

            var res = await writer.StageAsync(DefaultContext());

            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            Assert.Empty(res.Value!.Snapshot.MissingInputCodes);
            var calcRow = Assert.Single(uow.AddedEntities.OfType<BrewCalculationRow>());
            Assert.Empty(calcRow.MissingInputCodes);
        }

        // 2. Distinct ordinal codes including case variants and non-sorted order
        {
            string[] expectedCodes = ["Z_CODE", "og_missing", "OG_MISSING", "A_CODE"];
            var uow = CreateBaseUnitOfWork(session: MakeSession(boilStepId: null));
            var calculator = new OverrideMissingCodesCalculator(
                CreateRealCalculator(),
                expectedCodes.ToArray()
            );
            var writer = new BrewActualResultWriter(uow, calculator);

            var res = await writer.StageAsync(DefaultContext());

            Assert.True(res.IsSuccess, $"Unexpected error: {res.Error}");
            Assert.Equal(expectedCodes, res.Value!.Snapshot.MissingInputCodes);
            var calcRow = Assert.Single(uow.AddedEntities.OfType<BrewCalculationRow>());
            Assert.Equal(expectedCodes, calcRow.MissingInputCodes);
        }
    }
}
