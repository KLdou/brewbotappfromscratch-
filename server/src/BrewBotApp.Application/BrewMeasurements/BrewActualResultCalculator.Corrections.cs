using BrewBotApp.Application.BrewMeasurements.Models.Results;

namespace BrewBotApp.Application.BrewMeasurements;

public sealed partial class BrewActualResultCalculator
{
    private BrewActualResultMeasurementInput[] EvaluateSelections(
        Dictionary<string, BrewActualResultSelection> selectionsByRole
    )
    {
        selectionsByRole.TryGetValue("OG", out var ogSelection);
        var selectedOgInput = ogSelection?.CurrentRevision;

        var results = new List<BrewActualResultMeasurementInput>(selectionsByRole.Count);
        foreach (
            var selection in selectionsByRole.Values.OrderBy(s => s.Role, StringComparer.Ordinal)
        )
        {
            var passSelectedOg =
                string.Equals(selection.Role, "FG", StringComparison.Ordinal)
                && string.Equals(
                    selection.CurrentRevision.Method,
                    "Refractometer",
                    StringComparison.Ordinal
                )
                && string.Equals(
                    selection.CurrentRevision.FermentationContext,
                    "AlcoholPresent",
                    StringComparison.Ordinal
                )
                    ? selectedOgInput
                    : null;

            var outcome = this.correctionService.ComputeCorrection(
                selection.CurrentRevision,
                passSelectedOg
            );
            var matchedCorrectionId = MatchCandidateCorrectionId(selection, outcome);

            results.Add(
                new BrewActualResultMeasurementInput(
                    selection.Role,
                    selection.MeasurementId,
                    selection.CurrentRevisionId,
                    matchedCorrectionId,
                    outcome
                )
            );
        }

        return results.ToArray();
    }

    private static Guid? MatchCandidateCorrectionId(
        BrewActualResultSelection selection,
        BrewMeasurementCorrectionOutcome outcome
    )
    {
        var matches = new List<BrewMeasurementCorrection>();
        foreach (var candidate in selection.CandidateCorrections)
        {
            if (IsExactMatch(candidate, outcome))
            {
                matches.Add(candidate);
            }
        }

        if (matches.Count == 0)
        {
            return null;
        }

        if (selection.PreviousCalculationCorrectionId.HasValue)
        {
            var prev = matches.FirstOrDefault(c =>
                c.CorrectionId == selection.PreviousCalculationCorrectionId.Value
            );
            if (prev is not null)
            {
                return prev.CorrectionId;
            }
        }

        if (selection.OperationCreatedCorrectionId.HasValue)
        {
            var opCreated = matches.FirstOrDefault(c =>
                c.CorrectionId == selection.OperationCreatedCorrectionId.Value
            );
            if (opCreated is not null)
            {
                return opCreated.CorrectionId;
            }
        }

        return matches
            .OrderBy(c => c.CorrectionId.ToString("D"), StringComparer.Ordinal)
            .First()
            .CorrectionId;
    }

    private static bool IsExactMatch(
        BrewMeasurementCorrection candidate,
        BrewMeasurementCorrectionOutcome outcome
    ) =>
        candidate.MeasurementRevisionId == outcome.MeasurementRevisionId
        && string.Equals(candidate.FormulaKey, outcome.FormulaKey, StringComparison.Ordinal)
        && string.Equals(candidate.FormulaVersion, outcome.FormulaVersion, StringComparison.Ordinal)
        && string.Equals(candidate.State, outcome.State, StringComparison.Ordinal)
        && candidate.CorrectedValue == outcome.CorrectedValue
        && string.Equals(candidate.CorrectedUnit, outcome.CorrectedUnit, StringComparison.Ordinal)
        && candidate.OriginalExtractRevisionId == outcome.OriginalExtractRevisionId
        && candidate.OriginalExtractBrix == outcome.OriginalExtractBrix
        && string.Equals(
            candidate.UnavailableReason,
            outcome.UnavailableReason,
            StringComparison.Ordinal
        );

    private static bool AreCorrectionsIdentical(
        BrewMeasurementCorrection left,
        BrewMeasurementCorrection right
    ) =>
        left.CorrectionId == right.CorrectionId
        && left.MeasurementRevisionId == right.MeasurementRevisionId
        && string.Equals(left.FormulaKey, right.FormulaKey, StringComparison.Ordinal)
        && string.Equals(left.FormulaVersion, right.FormulaVersion, StringComparison.Ordinal)
        && string.Equals(left.State, right.State, StringComparison.Ordinal)
        && left.CorrectedValue == right.CorrectedValue
        && string.Equals(left.CorrectedUnit, right.CorrectedUnit, StringComparison.Ordinal)
        && left.OriginalExtractRevisionId == right.OriginalExtractRevisionId
        && left.OriginalExtractBrix == right.OriginalExtractBrix
        && string.Equals(left.UnavailableReason, right.UnavailableReason, StringComparison.Ordinal)
        && left.CreatedAt == right.CreatedAt;
}
