using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewMeasurementPreBoilGravityTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid calcId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("  preboilgravity  ", "PreBoilGravity", " set ", "Set")]
    [InlineData("PREBOILGRAVITY", "PreBoilGravity", "CLEAR", "Clear")]
    [InlineData("og", "OG", "Set", "Set")]
    [InlineData("fg", "FG", "Clear", "Clear")]
    [InlineData("preboilvolume", "PreBoilVolume", "Set", "Set")]
    [InlineData("postboilvolume", "PostBoilVolume", "Set", "Set")]
    [InlineData("intofermentervolume", "IntoFermenterVolume", "Set", "Set")]
    [InlineData("packagedvolume", "PackagedVolume", "Clear", "Clear")]
    public void TryValidateChangeSelection_normalizes_PreBoilGravity_and_preserves_six_existing_roles(
        string rawRole,
        string expectedRole,
        string rawAction,
        string expectedAction
    )
    {
        var cmd = new ChangeBrewMeasurementSelectionCommand(
            "sel-key-1",
            sessionId,
            1,
            rawRole,
            rawAction,
            Guid.NewGuid(),
            Guid.NewGuid()
        );
        var ok = BrewMeasurementSelectionValidation.TryValidateChangeSelection(
            cmd,
            out var normalized,
            out var error
        );
        Assert.True(ok, $"Expected valid role {rawRole}: {error}");
        Assert.Equal(expectedRole, normalized!.Role);
        Assert.Equal(expectedAction, normalized.Action);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("PreBoilGravity\0")]
    [InlineData("PostBoilGravity")]
    [InlineData("UnknownRole")]
    public void TryValidateChangeSelection_rejects_empty_and_unknown_roles(string rawRole)
    {
        var cmd = new ChangeBrewMeasurementSelectionCommand(
            "sel-key-bad",
            sessionId,
            1,
            rawRole,
            "Set",
            Guid.NewGuid(),
            Guid.NewGuid()
        );
        var ok = BrewMeasurementSelectionValidation.TryValidateChangeSelection(
            cmd,
            out var normalized,
            out var error
        );
        Assert.False(ok);
        Assert.Null(normalized);
        Assert.Equal(CommandFailureKind.InvalidRequest, error?.Kind);
        Assert.Equal("Role", error?.Field);
    }

    [Theory]
    [InlineData("PreBoilGravity", "Density", "PreBoil", "BeforeAlcohol", true)]
    [InlineData("PreBoilGravity", "Volume", "PreBoil", "BeforeAlcohol", false)]
    [InlineData("PreBoilGravity", "Density", "PostBoil", "BeforeAlcohol", false)]
    [InlineData("PreBoilGravity", "Density", "IntoFermenter", "BeforeAlcohol", false)]
    [InlineData("PreBoilGravity", "Density", "Fermentation", "BeforeAlcohol", false)]
    [InlineData("PreBoilGravity", "Density", "PreBoil", "AlcoholPresent", false)]
    [InlineData("PreBoilGravity", "Density", "PreBoil", "Unknown", false)]
    [InlineData("OG", "Density", "PreBoil", "BeforeAlcohol", false)]
    public void RoleRules_IsCompatible_enforces_exact_PreBoilGravity_matrix(
        string role,
        string kind,
        string stage,
        string context,
        bool expected
    )
    {
        Assert.Equal(expected, BrewMeasurementRoleRules.IsCompatible(role, kind, stage, context));
    }

    [Fact]
    public void Consequences_and_codes_for_PreBoilGravity_and_PostBoilVolume_explain_Tinseth_IBU_and_preserve_volume_code()
    {
        var revId = Guid.NewGuid();

        var revPbgText = BrewMeasurementRoleRules.BuildRevisionConsequences(
            revId,
            ["PreBoilGravity"],
            calcId
        );
        var revPbgCodes = BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(
            calcId,
            ["PreBoilGravity"]
        );
        Assert.Contains(
            revPbgText,
            c => c.Contains("Tinseth IBU", StringComparison.OrdinalIgnoreCase)
        );
        Assert.Contains("RolePreBoilGravityAffectsIbu", revPbgCodes);
        Assert.DoesNotContain(
            revPbgText,
            c =>
                c.Contains("ABV", StringComparison.OrdinalIgnoreCase)
                || c.Contains("efficiency", StringComparison.OrdinalIgnoreCase)
        );

        var revPbvText = BrewMeasurementRoleRules.BuildRevisionConsequences(
            revId,
            ["PostBoilVolume"],
            calcId
        );
        var revPbvCodes = BrewMeasurementRoleRules.BuildRevisionConsequenceCodes(
            calcId,
            ["PostBoilVolume"]
        );
        Assert.Contains("RoleVolumeCheckpointAffected:PostBoilVolume", revPbvCodes);
        Assert.Contains("RolePostBoilVolumeAffectsIbu", revPbvCodes);
        Assert.Contains(
            revPbvText,
            c => c.Contains("Tinseth IBU", StringComparison.OrdinalIgnoreCase)
        );

        var selPbgSetCodes = BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
            "PreBoilGravity",
            "Set",
            calcId
        );
        var selPbgClearText = BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
            "PreBoilGravity",
            "Clear",
            calcId
        );
        var selPbgClearCodes = BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
            "PreBoilGravity",
            "Clear",
            calcId
        );
        Assert.Contains("RolePreBoilGravityAffectsIbu", selPbgSetCodes);
        Assert.Contains("RolePreBoilGravityAffectsIbu", selPbgClearCodes);
        Assert.Contains("IbuUnavailableWithoutPreBoilGravity", selPbgClearCodes);
        Assert.Contains(
            selPbgClearText,
            c =>
                c.Contains("IBU", StringComparison.OrdinalIgnoreCase)
                && c.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
        );

        var selPbvSetCodes = BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
            "PostBoilVolume",
            "Set",
            calcId
        );
        var selPbvSetText = BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
            "PostBoilVolume",
            "Set",
            calcId
        );
        Assert.Contains("RoleVolumeCheckpointAffected:PostBoilVolume", selPbvSetCodes);
        Assert.Contains("RolePostBoilVolumeAffectsIbu", selPbvSetCodes);
        Assert.Contains(
            selPbvSetText,
            c => c.Contains("Tinseth IBU", StringComparison.OrdinalIgnoreCase)
        );

        var selPbvClearText = BrewMeasurementRoleRules.BuildSelectionChangeConsequences(
            "PostBoilVolume",
            "Clear",
            calcId
        );
        var selPbvClearCodes = BrewMeasurementRoleRules.BuildSelectionChangeConsequenceCodes(
            "PostBoilVolume",
            "Clear",
            calcId
        );
        Assert.Contains("RoleVolumeCheckpointAffected:PostBoilVolume", selPbvClearCodes);
        Assert.Contains("RolePostBoilVolumeAffectsIbu", selPbvClearCodes);
        Assert.Contains("IbuUnavailableWithoutPostBoilVolume", selPbvClearCodes);
        Assert.Contains(
            selPbvClearText,
            c =>
                c.Contains("IBU", StringComparison.OrdinalIgnoreCase)
                && c.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
        );
    }

    [Fact]
    public void ActualResultCalculator_requires_PreBoilGravity_and_positive_PostBoilVolume_for_IBU_and_keeps_ABV_independent()
    {
        var calc = new BrewActualResultCalculator(
            new BrewMeasurementCorrectionService(
                new MeasurementCorrectionCalculator(),
                new UnitConversionCalculator()
            ),
            new MeasurementCorrectionCalculator(),
            new BrewRecipeAndBatchCalculator()
        );

        var boilStep = new BrewActualResultBoilStep(
            ownerId,
            sessionId,
            Guid.NewGuid(),
            ConcurrencyVersion: 1,
            Kind: "Timed",
            Status: "Completed",
            ActualStartAt: baseNow,
            ActualEndAt: baseNow.AddMinutes(60)
        );
        var hopRevId = Guid.NewGuid();
        var hopUsage = new BrewActualResultUsage(
            ownerId,
            sessionId,
            Guid.NewGuid(),
            hopRevId,
            hopRevId,
            IsVoid: false,
            IngredientKind: "Hop",
            CanonicalAtUseId: null,
            OriginalName: "Magnum",
            Amount: 30m,
            Unit: "g",
            Form: "Pellet",
            AlphaAcidPercent: 10m,
            OccurredAt: baseNow.AddMinutes(60), // 0-minute boil addition
            EventStepId: boilStep.StepId
        );

        var pbg = MakeGravitySelection("PreBoilGravity", "PreBoil", 12.5m);
        var og = MakeGravitySelection("OG", "PostBoil", 13.0m);
        var fg = MakeGravitySelection("FG", "Fermentation", 3.0m, context: "AlcoholPresent");
        var postBoilVol = MakeVolumeSelection("PostBoilVolume", "PostBoil", 20m);
        var preBoilVol = MakeVolumeSelection("PreBoilVolume", "PreBoil", 25m);

        // 1. Valid PreBoilGravity + positive PostBoilVolume + 0-min hop -> IBU calculated (0), ABV independent of PreBoilGravity
        var full = calc.Calculate(
            new BrewActualResultFacts(
                ownerId,
                sessionId,
                [pbg, og, fg, postBoilVol],
                boilStep,
                [hopUsage]
            )
        );
        Assert.True(full.IsSuccess, $"Full calc failed: {full.Error}");
        Assert.True(
            full.Value!.Ibu.HasValue,
            $"Expected IBU; missing=[{string.Join(",", full.Value.MissingInputCodes)}], method={full.Value.IbuMethod}"
        );
        Assert.Equal(0m, full.Value.Ibu);
        Assert.NotNull(full.Value.AbvPercent);

        // 2. Without PreBoilGravity (even with OG present!) -> IBU is null, ABV unchanged
        var noPbg = calc.Calculate(
            new BrewActualResultFacts(
                ownerId,
                sessionId,
                [og, fg, postBoilVol],
                boilStep,
                [hopUsage]
            )
        );
        Assert.True(noPbg.IsSuccess);
        Assert.Null(noPbg.Value!.Ibu);
        Assert.Equal(full.Value.AbvPercent, noPbg.Value.AbvPercent);

        // 3. Unavailable PreBoilGravity (no raw fallback) -> IBU is null
        var unavailPbgRevId = Guid.NewGuid();
        var unavailPbgCorrId = Guid.NewGuid();
        var unavailPbg = new BrewActualResultSelection(
            ownerId,
            sessionId,
            "PreBoilGravity",
            Guid.NewGuid(),
            unavailPbgRevId,
            CurrentRevisionIsVoid: false,
            new BrewMeasurementCorrectionInput(
                unavailPbgRevId,
                "Density",
                12.5m,
                "Brix",
                "Refractometer",
                "PreBoil",
                "BeforeAlcohol",
                null,
                null,
                null,
                null,
                WortCorrectionFactor: null
            ),
            [
                new BrewMeasurementCorrection(
                    unavailPbgCorrId,
                    unavailPbgRevId,
                    "refractometer_wcf",
                    "1.0.0",
                    "Unavailable",
                    null,
                    null,
                    null,
                    null,
                    "MissingWortCorrectionFactor",
                    baseNow
                ),
            ],
            null,
            unavailPbgCorrId
        );
        var withUnavailPbg = calc.Calculate(
            new BrewActualResultFacts(
                ownerId,
                sessionId,
                [unavailPbg, og, fg, postBoilVol],
                boilStep,
                [hopUsage]
            )
        );
        Assert.True(withUnavailPbg.IsSuccess);
        Assert.Null(withUnavailPbg.Value!.Ibu);
        Assert.Null(withUnavailPbg.Value.IbuMethod);
        Assert.Null(withUnavailPbg.Value.IbuFormulaVersion);

        // 4. Without PostBoilVolume (even with PreBoilVolume present!) -> IBU is null
        var noPbv = calc.Calculate(
            new BrewActualResultFacts(
                ownerId,
                sessionId,
                [pbg, og, fg, preBoilVol],
                boilStep,
                [hopUsage]
            )
        );
        Assert.True(noPbv.IsSuccess);
        Assert.Null(noPbv.Value!.Ibu);

        // 5. Non-positive PostBoilVolume (0 L) -> IBU is null
        var zeroPbv = MakeVolumeSelection("PostBoilVolume", "PostBoil", 0m);
        var withZeroPbv = calc.Calculate(
            new BrewActualResultFacts(
                ownerId,
                sessionId,
                [pbg, og, fg, zeroPbv],
                boilStep,
                [hopUsage]
            )
        );
        Assert.True(withZeroPbv.IsSuccess);
        Assert.Null(withZeroPbv.Value!.Ibu);
        Assert.Contains("POST_BOIL_VOLUME_NOT_POSITIVE", withZeroPbv.Value.MissingInputCodes);

        // 6. Unknown usage kind -> IBU, method, and formula version all null + clarification missing code
        var unknownRevId = Guid.NewGuid();
        var unknownUsage = hopUsage with
        {
            UsageId = Guid.NewGuid(),
            CurrentRevisionId = unknownRevId,
            RevisionId = unknownRevId,
            IngredientKind = "Unknown",
        };
        var withUnknown = calc.Calculate(
            new BrewActualResultFacts(
                ownerId,
                sessionId,
                [pbg, og, fg, postBoilVol],
                boilStep,
                [hopUsage, unknownUsage]
            )
        );
        Assert.True(withUnknown.IsSuccess);
        Assert.Null(withUnknown.Value!.Ibu);
        Assert.Null(withUnknown.Value.IbuMethod);
        Assert.Null(withUnknown.Value.IbuFormulaVersion);
        Assert.Contains(
            $"USAGE_INGREDIENT_KIND_UNKNOWN:{unknownUsage.UsageId:D}",
            withUnknown.Value.MissingInputCodes
        );

        // 7. Incompatible PreBoilGravity (PostBoil) rejected by unified role rules
        var badPbg = MakeGravitySelection("PreBoilGravity", "PostBoil", 12.5m);
        var badPbgRes = calc.Calculate(
            new BrewActualResultFacts(
                ownerId,
                sessionId,
                [badPbg, og, fg, postBoilVol],
                boilStep,
                [hopUsage]
            )
        );
        Assert.False(badPbgRes.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, badPbgRes.Error?.Kind);
        Assert.Equal("Role", badPbgRes.Error?.Field);
    }

    private static BrewActualResultSelection MakeGravitySelection(
        string role,
        string stage,
        decimal brix,
        string context = "BeforeAlcohol"
    )
    {
        var revId = Guid.NewGuid();
        var corrId = Guid.NewGuid();
        var rev = new BrewMeasurementCorrectionInput(
            revId,
            "Density",
            brix,
            "Brix",
            "Refractometer",
            stage,
            context,
            TemperatureC: null,
            InstrumentOffset: null,
            InstrumentOffsetUnit: null,
            CalibrationTemperatureC: null,
            WortCorrectionFactor: 1.0m
        );
        var corr =
            context == "AlcoholPresent"
                ? new BrewMeasurementCorrection(
                    corrId,
                    revId,
                    "refractometer_terrill_cubic",
                    "1.0.0",
                    "Calculated",
                    1.012m,
                    "SG",
                    Guid.NewGuid(),
                    13.0m,
                    null,
                    baseNow
                )
                : new BrewMeasurementCorrection(
                    corrId,
                    revId,
                    "refractometer_wcf",
                    "1.0.0",
                    "Calculated",
                    brix,
                    "Brix",
                    null,
                    null,
                    null,
                    baseNow
                );
        return new BrewActualResultSelection(
            ownerId,
            sessionId,
            role,
            Guid.NewGuid(),
            revId,
            CurrentRevisionIsVoid: false,
            rev,
            CandidateCorrections: [corr],
            PreviousCalculationCorrectionId: null,
            OperationCreatedCorrectionId: corrId
        );
    }

    private static BrewActualResultSelection MakeVolumeSelection(
        string role,
        string stage,
        decimal liters
    )
    {
        var revId = Guid.NewGuid();
        var corrId = Guid.NewGuid();
        var rev = new BrewMeasurementCorrectionInput(
            revId,
            "Volume",
            liters,
            "L",
            "Volumetric",
            stage,
            "Unknown",
            null,
            null,
            null,
            null,
            null
        );
        var corr = new BrewMeasurementCorrection(
            corrId,
            revId,
            "unit_conversion_volume",
            "1.0.0",
            "Calculated",
            liters * 1000m,
            "ml",
            null,
            null,
            null,
            baseNow
        );
        return new BrewActualResultSelection(
            ownerId,
            sessionId,
            role,
            Guid.NewGuid(),
            revId,
            CurrentRevisionIsVoid: false,
            rev,
            CandidateCorrections: [corr],
            PreviousCalculationCorrectionId: null,
            OperationCreatedCorrectionId: corrId
        );
    }
}
