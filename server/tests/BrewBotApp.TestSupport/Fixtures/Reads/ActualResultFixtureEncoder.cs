using System.Text;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class ActualResultFixtureEncoder
{
    public static string EncodeAppUser(AppUserRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.DisplayName,
            row.IsAdmin,
            row.CreatedAt,
            row.UpdatedAt,
            row.ConcurrencyVersion,
            row.ArchivedAt
        );
    }

    public static string EncodeCalculation(BrewCalculationRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.BrewPlanId,
            row.BrewSessionId,
            row.Scope,
            row.PlanVersion,
            row.SessionVersion,
            row.CalculationPolicyId,
            row.EngineVersion,
            row.IbuMethod,
            row.IbuFormulaVersion,
            row.AbvMethod,
            row.AbvFormulaVersion,
            row.EffectiveEfficiencyPercent,
            row.EffectiveEfficiencyBasis,
            row.EfficiencySource,
            row.PreBoilMl,
            row.PostBoilMl,
            row.IntoFermenterMl,
            row.PackagedMl,
            row.PredictedIntoFermenterMl,
            row.Ibu,
            row.ColorEbc,
            row.OgBrix,
            row.FgBrix,
            row.AbvPercent,
            EncodeOrderedStrings(row.MissingInputCodes),
            row.CreatedAt,
            row.PlanRevisionId,
            row.BoilStepId,
            row.BoilStepVersion,
            row.BoilStepStatus,
            row.BoilStartedAt,
            row.BoilEndedAt
        );
    }

    public static string EncodeMeasurementInput(CalculationMeasurementInputRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.CalculationId,
            row.BrewSessionId,
            row.MeasurementRevisionId,
            row.CorrectionId,
            row.CreatedAt,
            row.Role
        );
    }

    public static string EncodeUsageInput(CalculationUsageInputRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        return DeterministicRowEncoder.EncodeRow(
            row.Id,
            row.UserId,
            row.CalculationId,
            row.BrewSessionId,
            row.UsageRevisionId,
            row.CreatedAt,
            row.CanonicalAtCalculationId,
            row.IngredientReferenceId,
            row.EffectiveExtractAsIsPercent,
            row.EffectiveExtractAsIsPercentSource,
            row.EffectiveAlphaAcidPercent,
            row.EffectiveAlphaAcidPercentSource,
            row.EffectiveColorEbc,
            row.EffectiveColorEbcSource
        );
    }

    private static string? EncodeOrderedStrings(string[]? values)
    {
        if (values is null)
        {
            return null;
        }

        var sb = new StringBuilder();
        sb.Append("ORD_ARR:").Append(values.Length).Append(':');
        foreach (var value in values)
        {
            if (value is null)
            {
                sb.Append("-1:;");
            }
            else
            {
                sb.Append(value.Length).Append(':').Append(value).Append(';');
            }
        }

        return sb.ToString();
    }
}
