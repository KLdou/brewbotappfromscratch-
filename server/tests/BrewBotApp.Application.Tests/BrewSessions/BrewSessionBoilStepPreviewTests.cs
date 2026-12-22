using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Results;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionBoilStepPreviewTests
{
    private static readonly Guid calcId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    private static BrewSessionBoilStepSnapshot CompletedBoilStep() =>
        new(
            Guid.Parse("33333333-3333-3333-3333-333333333333"),
            1L,
            "Timed",
            "Boil",
            "Completed",
            baseNow.AddHours(-1),
            baseNow
        );

    private static BrewSessionBoilStepSnapshot ActiveBoilStep() =>
        new(
            Guid.Parse("44444444-4444-4444-4444-444444444444"),
            1L,
            "Timed",
            "Boil",
            "Active",
            baseNow.AddHours(-1),
            null
        );

    [Fact]
    public void BoilStep_preview_reflects_automatic_ActualResult_creation_and_replaces_CurrentCalculationCleared()
    {
        foreach (var action in new[] { "Set", "Clear" })
        {
            var proposed = action == "Set" ? CompletedBoilStep() : null;

            var codesWithCalc = BrewSessionBoilStepValidation.BuildConsequenceCodes(
                action,
                calcId,
                proposed
            );
            Assert.Contains("CurrentCalculationReplaced", codesWithCalc);
            Assert.DoesNotContain("CurrentCalculationCleared", codesWithCalc);
            Assert.DoesNotContain("ActualResultCreated", codesWithCalc);

            var msgsWithCalc = BrewSessionBoilStepValidation.BuildConsequences(
                action,
                calcId,
                proposed
            );
            Assert.Contains(
                msgsWithCalc,
                m =>
                    m.Contains(calcId.ToString("D"), StringComparison.Ordinal)
                    && m.Contains("ActualResult", StringComparison.Ordinal)
            );
            Assert.DoesNotContain(
                msgsWithCalc,
                m =>
                    m.Contains(
                        "recalculation is not performed automatically",
                        StringComparison.OrdinalIgnoreCase
                    )
            );

            var codesWithoutCalc = BrewSessionBoilStepValidation.BuildConsequenceCodes(
                action,
                null,
                proposed
            );
            Assert.Contains("ActualResultCreated", codesWithoutCalc);
            Assert.DoesNotContain("CurrentCalculationCleared", codesWithoutCalc);
            Assert.DoesNotContain("CurrentCalculationReplaced", codesWithoutCalc);

            var msgsWithoutCalc = BrewSessionBoilStepValidation.BuildConsequences(
                action,
                null,
                proposed
            );
            Assert.Contains(
                msgsWithoutCalc,
                m => m.Contains("ActualResult", StringComparison.Ordinal)
            );
            Assert.DoesNotContain(
                msgsWithoutCalc,
                m =>
                    m.Contains(
                        "recalculation is not performed automatically",
                        StringComparison.OrdinalIgnoreCase
                    )
            );
        }

        // Preserve IBU unavailability codes for Clear and incomplete boil interval
        var clearCodes = BrewSessionBoilStepValidation.BuildConsequenceCodes("Clear", calcId, null);
        Assert.Contains("IbuUnavailableWithoutBoilStep", clearCodes);

        var activeCodes = BrewSessionBoilStepValidation.BuildConsequenceCodes(
            "Set",
            null,
            ActiveBoilStep()
        );
        Assert.Contains("IbuUnavailableWithoutCompletedPositiveBoilInterval", activeCodes);
    }
}
