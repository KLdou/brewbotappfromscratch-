using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Tests.BrewMeasurements;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionHopFormTests
{
    private static BrewActualResultSnapshot CalculateWithForm(string? form)
    {
        var calc = BrewActualResultTestData.CreateRealCalculator();
        var usage = BrewActualResultTestData.HopUsage(
            name: "Cascade",
            amount: 50m,
            unit: "g",
            form: form,
            alphaAcidPercent: 8.0m,
            occurredAt: BrewActualResultTestData.BoilStartUtc.AddMinutes(30)
        );
        var res = calc.Calculate(BrewActualResultTestData.BaseFactsWithUsages(usage));
        Assert.True(res.IsSuccess, $"Unexpected error for form '{form}': {res.Error}");
        return res.Value!;
    }

    [Theory]
    [InlineData("pellet", "Pellet")]
    [InlineData("Pellets", "Pellet")]
    [InlineData("  PELLET  ", "Pellet")]
    [InlineData("plug", "Plug")]
    [InlineData("plugs", "Plug")]
    [InlineData(" Plugs ", "Plug")]
    [InlineData("whole", "WholeLeaf")]
    [InlineData("wholecone", "WholeLeaf")]
    [InlineData("WholeCone", "WholeLeaf")]
    [InlineData("wholeleaf", "WholeLeaf")]
    [InlineData("whole leaf", "WholeLeaf")]
    [InlineData(" Whole Leaf ", "WholeLeaf")]
    [InlineData("cone", "WholeLeaf")]
    [InlineData("cones", "WholeLeaf")]
    [InlineData(" cones ", "WholeLeaf")]
    [InlineData("leaf", "WholeLeaf")]
    [InlineData("LEAF", "WholeLeaf")]
    public void Session_and_actual_result_hop_form_aliases_match_canonical_ibu_case_insensitively_with_trimming(
        string alias,
        string canonicalForm
    )
    {
        var canonical = CalculateWithForm(canonicalForm);
        var actual = CalculateWithForm(alias);

        Assert.NotNull(canonical.Ibu);
        Assert.True(canonical.Ibu > 0m);
        Assert.Equal(canonical.Ibu, actual.Ibu);
        Assert.DoesNotContain("HOP_FORM_MISSING", actual.MissingInputCodes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("cryo")]
    [InlineData("extract")]
    [InlineData("LeafWithoutMatch")]
    public void Session_and_actual_result_hop_form_unknown_or_blank_returns_null_ibu(string? raw)
    {
        var actual = CalculateWithForm(raw);
        Assert.Null(actual.Ibu);
    }
}
