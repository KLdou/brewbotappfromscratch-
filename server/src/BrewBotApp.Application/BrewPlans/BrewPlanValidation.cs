using System.Text;
using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewPlans;

internal static class BrewPlanValidation
{
    internal const decimal MaxNumeric18Scale6 = 999_999_999_999.999999m;
    internal const decimal MinTemperatureC = -273.15m;
    internal const decimal MaxPh = 14m;
    internal const int MaxIngredients = 500;
    internal const int MaxSteps = 500;
    internal const int MaxEquipment = 50;
    internal const int MaxWaterAdditionsPerGroup = 100;

    private const int maxIdempotencyKeyBytes = 256;
    private const int maxNameLength = 200;
    private const int maxNotesLength = 4000;
    private const int maxClientKeyLength = 100;
    private const int maxShortTextLength = 200;

    internal static readonly string[] AllowedVolumeBases =
    [
        "PreBoil",
        "PostBoil",
        "IntoFermenter",
        "Packaged",
    ];

    internal static readonly string[] AllowedEfficiencyBases = ["MashExtraction", "IntoFermenter"];

    internal static readonly string[] AllowedUnits = ["g", "ml", "each"];

    internal static readonly string[] AllowedIngredientKinds =
    [
        "Malt",
        "Hop",
        "Yeast",
        "WaterAddition",
        "Adjunct",
        "FiningOrProcessingAid",
        "Other",
    ];

    internal static readonly string[] AllowedStages =
    [
        "Mash",
        "Boil",
        "Whirlpool",
        "Fermentation",
        "Packaging",
        "WaterTreatment",
        "Other",
    ];

    internal static readonly string[] AllowedExtractBases = ["AsIs", "DryBasis", "Unknown"];

    internal static readonly string[] AllowedConcentrationBases =
    [
        "MassFraction",
        "VolumeFraction",
        "Unknown",
    ];

    internal static readonly string[] AllowedGrainStates = ["Whole", "Milled"];

    internal static readonly string[] AllowedPropertyBases =
    [
        "Package",
        "Recipe",
        "Reference",
        "Explicit",
        "Unknown",
    ];

    internal static readonly string[] AllowedStockModes = ["Tracked", "AssumedAvailable"];

    internal static readonly string[] AllowedStepKinds =
    [
        "Action",
        "Timed",
        "Wait",
        "Measurement",
        "Heating",
        "Fermentation",
    ];

    internal static readonly string[] AllowedExpectedMeasurements =
    [
        "Density",
        "PH",
        "Temperature",
        "Volume",
        "Other",
    ];

    internal static readonly string[] AllowedWaterKinds = ["Mash", "Sparge"];

    internal static readonly string[] AllowedWaterTreatmentStates =
    [
        "NotCalculated",
        "Calculated",
        "UnknownSource",
        "Incomplete",
    ];

    internal static readonly string[] AllowedIbuMethods = ["Tinseth", "Rager"];

    internal static readonly string[] AllowedSchedulePrecisions =
    [
        "Unscheduled",
        "Date",
        "Instant",
    ];

    private const int maxTimeZoneLength = 100;
    private const int maxReasonLength = 500;

    public static bool TryValidateIdempotencyKey(
        string? rawKey,
        out string normalizedKey,
        out CommandError? error
    )
    {
        if (string.IsNullOrWhiteSpace(rawKey))
        {
            normalizedKey = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey");
            return false;
        }

        var trimmed = rawKey.Trim();
        if (
            trimmed.Contains('\0', StringComparison.Ordinal)
            || Encoding.UTF8.GetByteCount(trimmed) > maxIdempotencyKeyBytes
        )
        {
            normalizedKey = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, "IdempotencyKey");
            return false;
        }

        normalizedKey = trimmed;
        error = null;
        return true;
    }

    public static bool TryNormalizeName(
        string? raw,
        string fieldName,
        out string normalized,
        out CommandError? error
    ) => TryNormalizeRequiredText(raw, fieldName, maxNameLength, out normalized, out error);

    public static bool TryNormalizeOptionalNotes(
        string? raw,
        string fieldName,
        out string? normalized,
        out CommandError? error
    ) => TryNormalizeOptionalText(raw, fieldName, maxNotesLength, out normalized, out error);

    public static bool TryNormalizeNotesPatch(
        BrewPlanFieldPatch<string?> patch,
        string fieldName,
        out BrewPlanFieldPatch<string?> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = BrewPlanFieldPatch<string?>.Unchanged;
            error = null;
            return true;
        }

        if (!TryNormalizeOptionalNotes(patch.Value, fieldName, out var value, out error))
        {
            normalized = default;
            return false;
        }

        normalized = value is null
            ? BrewPlanFieldPatch<string?>.Clear
            : BrewPlanFieldPatch<string?>.Set(value);
        return true;
    }

    public static bool TryNormalizeTargets(
        BrewPlanTargetsInput? raw,
        out PreparedBrewPlanTargets normalized,
        out CommandError? error
    )
    {
        if (raw is null)
        {
            normalized = new PreparedBrewPlanTargets(
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null
            );
            error = null;
            return true;
        }

        if (
            !TryNormalizeNumeric(
                raw.TargetVolumeMl,
                "Targets.TargetVolumeMl",
                0.000001m,
                MaxNumeric18Scale6,
                out var targetVolumeMl,
                out error
            )
        )
        {
            normalized = null!;
            return false;
        }

        string? volumeBasis = null;
        if (targetVolumeMl.HasValue)
        {
            var rawBasis = string.IsNullOrWhiteSpace(raw.TargetVolumeBasis)
                ? "IntoFermenter"
                : raw.TargetVolumeBasis;
            if (
                !TryCanonicalizeVocabulary(
                    rawBasis,
                    AllowedVolumeBases,
                    "Targets.TargetVolumeBasis",
                    out var canonicalBasis,
                    out error
                )
            )
            {
                normalized = null!;
                return false;
            }

            volumeBasis = canonicalBasis;
        }
        else if (!string.IsNullOrWhiteSpace(raw.TargetVolumeBasis))
        {
            normalized = null!;
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "Targets.TargetVolumeBasis"
            );
            return false;
        }

        if (
            !TryNormalizeNumeric(
                raw.TargetOgBrix,
                "Targets.TargetOgBrix",
                0m,
                100m,
                out var ogBrix,
                out error
            )
            || !TryNormalizeNumeric(
                raw.TargetFgBrix,
                "Targets.TargetFgBrix",
                -50m,
                100m,
                out var fgBrix,
                out error
            )
            || !TryNormalizeNumeric(
                raw.TargetAbvPercent,
                "Targets.TargetAbvPercent",
                0m,
                100m,
                out var abv,
                out error
            )
            || !TryNormalizeNumeric(
                raw.TargetIbu,
                "Targets.TargetIbu",
                0m,
                MaxNumeric18Scale6,
                out var ibu,
                out error
            )
            || !TryNormalizeNumeric(
                raw.TargetColorEbc,
                "Targets.TargetColorEbc",
                0m,
                MaxNumeric18Scale6,
                out var colorEbc,
                out error
            )
            || !TryNormalizeNumeric(
                raw.EfficiencyPercent,
                "Targets.EfficiencyPercent",
                0.000001m,
                100m,
                out var efficiency,
                out error
            )
        )
        {
            normalized = null!;
            return false;
        }

        string? efficiencyBasis = null;
        if (efficiency.HasValue)
        {
            var rawEffBasis = string.IsNullOrWhiteSpace(raw.EfficiencyBasis)
                ? "IntoFermenter"
                : raw.EfficiencyBasis;
            if (
                !TryCanonicalizeVocabulary(
                    rawEffBasis,
                    AllowedEfficiencyBases,
                    "Targets.EfficiencyBasis",
                    out var canonicalEffBasis,
                    out error
                )
            )
            {
                normalized = null!;
                return false;
            }

            efficiencyBasis = canonicalEffBasis;
        }
        else if (!string.IsNullOrWhiteSpace(raw.EfficiencyBasis))
        {
            normalized = null!;
            error = new CommandError(CommandFailureKind.InvalidRequest, "Targets.EfficiencyBasis");
            return false;
        }

        normalized = new PreparedBrewPlanTargets(
            targetVolumeMl,
            volumeBasis,
            ogBrix,
            fgBrix,
            abv,
            ibu,
            colorEbc,
            efficiency,
            efficiencyBasis
        );
        error = null;
        return true;
    }

    public static bool TryNormalizeIngredientsAndSteps(
        IReadOnlyList<BrewPlanIngredientInput>? rawIngredients,
        IReadOnlyList<BrewPlanStepInput>? rawSteps,
        out IReadOnlyList<PreparedBrewPlanIngredient> ingredients,
        out IReadOnlyList<PreparedBrewPlanStep> steps,
        out CommandError? error
    )
    {
        ingredients = [];
        steps = [];
        error = null;

        var ingredientList = rawIngredients ?? [];
        if (ingredientList.Count > MaxIngredients)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "Ingredients");
            return false;
        }

        var normalizedIngredients = new List<PreparedBrewPlanIngredient>(ingredientList.Count);
        var ingredientKeyMap = new Dictionary<string, int>(StringComparer.Ordinal);
        var usedPositions = new HashSet<int>();

        for (var i = 0; i < ingredientList.Count; i++)
        {
            var raw = ingredientList[i];
            if (
                !TryNormalizeSingleIngredient(
                    raw,
                    $"Ingredients[{i}]",
                    ingredientKeyMap,
                    usedPositions,
                    i,
                    out var prepared,
                    out error
                )
            )
            {
                return false;
            }

            normalizedIngredients.Add(prepared);
        }

        var stepList = rawSteps ?? [];
        if (stepList.Count > MaxSteps)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "Steps");
            return false;
        }

        var normalizedSteps = new List<PreparedBrewPlanStep>(stepList.Count);
        var stepKeyMap = new Dictionary<string, int>(StringComparer.Ordinal);
        var stepPositions = new HashSet<int>();

        for (var i = 0; i < stepList.Count; i++)
        {
            var raw = stepList[i];
            if (raw is null)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, $"Steps[{i}]");
                return false;
            }

            if (raw.SourceStepId == Guid.Empty)
            {
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Steps[{i}].SourceStepId"
                );
                return false;
            }

            if (
                !TryCanonicalizeVocabulary(
                    raw.Kind,
                    AllowedStepKinds,
                    $"Steps[{i}].Kind",
                    out var kind,
                    out error
                )
            )
            {
                return false;
            }

            if (raw.Position < 0 || !stepPositions.Add(raw.Position))
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, $"Steps[{i}].Position");
                return false;
            }

            if (
                !TryNormalizeRequiredText(
                    raw.Name,
                    $"Steps[{i}].Name",
                    maxNameLength,
                    out var name,
                    out error
                )
            )
            {
                return false;
            }

            if (
                !TryNormalizeOptionalText(
                    raw.Description,
                    $"Steps[{i}].Description",
                    maxNotesLength,
                    out var description,
                    out error
                )
            )
            {
                return false;
            }

            if (
                !TryNormalizeOptionalClientKey(
                    raw.ClientKey,
                    $"Steps[{i}].ClientKey",
                    out var clientKey,
                    out error
                )
            )
            {
                return false;
            }

            if (clientKey is not null && !stepKeyMap.TryAdd(clientKey, i))
            {
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Steps[{i}].ClientKey"
                );
                return false;
            }

            if (raw.DurationSeconds.HasValue && raw.DurationSeconds.Value < 0)
            {
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Steps[{i}].DurationSeconds"
                );
                return false;
            }

            if (raw.RelativeOffsetSeconds.HasValue && raw.RelativeOffsetSeconds.Value < 0)
            {
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Steps[{i}].RelativeOffsetSeconds"
                );
                return false;
            }

            if (
                !TryNormalizeNumeric(
                    raw.TemperatureMinC,
                    $"Steps[{i}].TemperatureMinC",
                    MinTemperatureC,
                    MaxNumeric18Scale6,
                    out var tempMin,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.TemperatureMaxC,
                    $"Steps[{i}].TemperatureMaxC",
                    MinTemperatureC,
                    MaxNumeric18Scale6,
                    out var tempMax,
                    out error
                )
            )
            {
                return false;
            }

            if (tempMin.HasValue && tempMax.HasValue && tempMin.Value > tempMax.Value)
            {
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Steps[{i}].TemperatureMinC"
                );
                return false;
            }

            if (
                !TryNormalizeNumeric(
                    raw.PhMin,
                    $"Steps[{i}].PhMin",
                    0m,
                    MaxPh,
                    out var phMin,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.PhMax,
                    $"Steps[{i}].PhMax",
                    0m,
                    MaxPh,
                    out var phMax,
                    out error
                )
            )
            {
                return false;
            }

            if (phMin.HasValue && phMax.HasValue && phMin.Value > phMax.Value)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, $"Steps[{i}].PhMin");
                return false;
            }

            string? expectedMeasurement = null;
            if (!string.IsNullOrWhiteSpace(raw.ExpectedMeasurement))
            {
                if (
                    !TryCanonicalizeVocabulary(
                        raw.ExpectedMeasurement,
                        AllowedExpectedMeasurements,
                        $"Steps[{i}].ExpectedMeasurement",
                        out var canonicalMeasurement,
                        out error
                    )
                )
                {
                    return false;
                }

                expectedMeasurement = canonicalMeasurement;
            }
            else if (
                raw.ExpectedMeasurement is not null
                && raw.ExpectedMeasurement.Contains('\0', StringComparison.Ordinal)
            )
            {
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Steps[{i}].ExpectedMeasurement"
                );
                return false;
            }

            int? ingredientIndex = null;
            if (!string.IsNullOrWhiteSpace(raw.IngredientClientKey))
            {
                var ingKey = raw.IngredientClientKey.Trim();
                if (!ingredientKeyMap.TryGetValue(ingKey, out var resolvedIngIndex))
                {
                    error = new CommandError(
                        CommandFailureKind.InvalidRequest,
                        $"Steps[{i}].IngredientClientKey"
                    );
                    return false;
                }

                ingredientIndex = resolvedIngIndex;
            }
            else if (
                raw.IngredientClientKey is not null
                && raw.IngredientClientKey.Contains('\0', StringComparison.Ordinal)
            )
            {
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Steps[{i}].IngredientClientKey"
                );
                return false;
            }

            normalizedSteps.Add(
                new PreparedBrewPlanStep(
                    clientKey,
                    ParentStepIndex: null,
                    ingredientIndex,
                    raw.SourceStepId,
                    kind,
                    raw.Position,
                    name,
                    description,
                    raw.DurationSeconds,
                    raw.RelativeOffsetSeconds,
                    tempMin,
                    tempMax,
                    phMin,
                    phMax,
                    expectedMeasurement
                )
            );
        }

        for (var i = 0; i < stepList.Count; i++)
        {
            var rawParentKey = stepList[i].ParentStepClientKey;
            if (string.IsNullOrWhiteSpace(rawParentKey))
            {
                if (
                    rawParentKey is not null
                    && rawParentKey.Contains('\0', StringComparison.Ordinal)
                )
                {
                    error = new CommandError(
                        CommandFailureKind.InvalidRequest,
                        $"Steps[{i}].ParentStepClientKey"
                    );
                    return false;
                }

                continue;
            }

            var parentKey = rawParentKey.Trim();
            if (!stepKeyMap.TryGetValue(parentKey, out var parentIndex) || parentIndex == i)
            {
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Steps[{i}].ParentStepClientKey"
                );
                return false;
            }

            normalizedSteps[i] = normalizedSteps[i] with { ParentStepIndex = parentIndex };
        }

        if (HasStepCycle(normalizedSteps))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "Steps");
            return false;
        }

        ingredients = normalizedIngredients;
        steps = normalizedSteps;
        return true;
    }

    public static bool TryNormalizeEquipmentSelections(
        IReadOnlyList<BrewPlanEquipmentSelectionInput>? rawEquipment,
        out IReadOnlyList<PreparedBrewPlanEquipmentSelection> equipment,
        out CommandError? error
    )
    {
        equipment = [];
        error = null;

        var list = rawEquipment ?? [];
        if (list.Count > MaxEquipment)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "Equipment");
            return false;
        }

        var normalized = new List<PreparedBrewPlanEquipmentSelection>(list.Count);
        var seenPairs = new HashSet<(string Role, Guid EquipmentId)>();

        for (var i = 0; i < list.Count; i++)
        {
            var item = list[i];
            if (item is null)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, $"Equipment[{i}]");
                return false;
            }

            if (item.EquipmentId == Guid.Empty)
            {
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Equipment[{i}].EquipmentId"
                );
                return false;
            }

            if (item.PowerId == Guid.Empty)
            {
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Equipment[{i}].PowerId"
                );
                return false;
            }

            if (
                !TryNormalizeRequiredText(
                    item.Role,
                    $"Equipment[{i}].Role",
                    maxShortTextLength,
                    out var role,
                    out error
                )
            )
            {
                return false;
            }

            if (!seenPairs.Add((role, item.EquipmentId)))
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, $"Equipment[{i}].Role");
                return false;
            }

            normalized.Add(
                new PreparedBrewPlanEquipmentSelection(item.EquipmentId, role, item.PowerId)
            );
        }

        equipment = normalized;
        return true;
    }

    public static bool TryNormalizeWaterGroups(
        IReadOnlyList<BrewPlanWaterGroupInput>? rawGroups,
        IReadOnlyList<PreparedBrewPlanIngredient> existingIngredients,
        out IReadOnlyList<PreparedBrewPlanWaterGroup> groups,
        out CommandError? error
    )
    {
        groups = [];
        error = null;

        var list = rawGroups ?? [];
        if (list.Count > 2)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "WaterGroups");
            return false;
        }

        var ingredientKeyMap = new Dictionary<string, int>(StringComparer.Ordinal);
        for (var i = 0; i < existingIngredients.Count; i++)
        {
            var clientKey = existingIngredients[i].ClientKey;
            if (!string.IsNullOrWhiteSpace(clientKey))
            {
                ingredientKeyMap[clientKey] = i;
            }
        }

        var normalizedGroups = new List<PreparedBrewPlanWaterGroup>(list.Count);
        var seenKinds = new HashSet<string>(StringComparer.Ordinal);
        var linkedIngredientIndices = new HashSet<int>();

        for (var i = 0; i < list.Count; i++)
        {
            var raw = list[i];
            if (raw is null)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, $"WaterGroups[{i}]");
                return false;
            }

            var prefix = $"WaterGroups[{i}]";
            if (
                !TryCanonicalizeVocabulary(
                    raw.Kind,
                    AllowedWaterKinds,
                    $"{prefix}.Kind",
                    out var kind,
                    out error
                )
            )
            {
                return false;
            }

            if (!seenKinds.Add(kind))
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.Kind");
                return false;
            }

            if (raw.WaterProfileId == Guid.Empty)
            {
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"{prefix}.WaterProfileId"
                );
                return false;
            }

            if (
                !TryNormalizeOptionalText(
                    raw.SourceName,
                    $"{prefix}.SourceName",
                    maxNameLength,
                    out var sourceName,
                    out error
                )
                || !TryNormalizeOptionalText(
                    raw.CalculationMethod,
                    $"{prefix}.CalculationMethod",
                    maxShortTextLength,
                    out var calculationMethod,
                    out error
                )
                || !TryNormalizeOptionalText(
                    raw.Notes,
                    $"{prefix}.Notes",
                    maxNotesLength,
                    out var notes,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.VolumeMl,
                    $"{prefix}.VolumeMl",
                    0m,
                    MaxNumeric18Scale6,
                    out var volumeMl,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.SourceCaPpm,
                    $"{prefix}.SourceCaPpm",
                    0m,
                    MaxNumeric18Scale6,
                    out var sCa,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.SourceMgPpm,
                    $"{prefix}.SourceMgPpm",
                    0m,
                    MaxNumeric18Scale6,
                    out var sMg,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.SourceNaPpm,
                    $"{prefix}.SourceNaPpm",
                    0m,
                    MaxNumeric18Scale6,
                    out var sNa,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.SourceClPpm,
                    $"{prefix}.SourceClPpm",
                    0m,
                    MaxNumeric18Scale6,
                    out var sCl,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.SourceSo4Ppm,
                    $"{prefix}.SourceSo4Ppm",
                    0m,
                    MaxNumeric18Scale6,
                    out var sSo4,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.SourceHco3Ppm,
                    $"{prefix}.SourceHco3Ppm",
                    0m,
                    MaxNumeric18Scale6,
                    out var sHco3,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.SourcePh,
                    $"{prefix}.SourcePh",
                    0m,
                    MaxPh,
                    out var sPh,
                    out error
                )
                || !TryNormalizeIonRange(
                    raw.TargetCaMinPpm,
                    raw.TargetCaMaxPpm,
                    $"{prefix}.TargetCa",
                    out var tCaMin,
                    out var tCaMax,
                    out error
                )
                || !TryNormalizeIonRange(
                    raw.TargetMgMinPpm,
                    raw.TargetMgMaxPpm,
                    $"{prefix}.TargetMg",
                    out var tMgMin,
                    out var tMgMax,
                    out error
                )
                || !TryNormalizeIonRange(
                    raw.TargetNaMinPpm,
                    raw.TargetNaMaxPpm,
                    $"{prefix}.TargetNa",
                    out var tNaMin,
                    out var tNaMax,
                    out error
                )
                || !TryNormalizeIonRange(
                    raw.TargetClMinPpm,
                    raw.TargetClMaxPpm,
                    $"{prefix}.TargetCl",
                    out var tClMin,
                    out var tClMax,
                    out error
                )
                || !TryNormalizeIonRange(
                    raw.TargetSo4MinPpm,
                    raw.TargetSo4MaxPpm,
                    $"{prefix}.TargetSo4",
                    out var tSo4Min,
                    out var tSo4Max,
                    out error
                )
                || !TryNormalizeIonRange(
                    raw.TargetHco3MinPpm,
                    raw.TargetHco3MaxPpm,
                    $"{prefix}.TargetHco3",
                    out var tHco3Min,
                    out var tHco3Max,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.PredictedCaPpm,
                    $"{prefix}.PredictedCaPpm",
                    0m,
                    MaxNumeric18Scale6,
                    out var pCa,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.PredictedMgPpm,
                    $"{prefix}.PredictedMgPpm",
                    0m,
                    MaxNumeric18Scale6,
                    out var pMg,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.PredictedNaPpm,
                    $"{prefix}.PredictedNaPpm",
                    0m,
                    MaxNumeric18Scale6,
                    out var pNa,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.PredictedClPpm,
                    $"{prefix}.PredictedClPpm",
                    0m,
                    MaxNumeric18Scale6,
                    out var pCl,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.PredictedSo4Ppm,
                    $"{prefix}.PredictedSo4Ppm",
                    0m,
                    MaxNumeric18Scale6,
                    out var pSo4,
                    out error
                )
                || !TryNormalizeNumeric(
                    raw.PredictedHco3Ppm,
                    $"{prefix}.PredictedHco3Ppm",
                    0m,
                    MaxNumeric18Scale6,
                    out var pHco3,
                    out error
                )
            )
            {
                return false;
            }

            string treatmentState;
            if (string.IsNullOrWhiteSpace(raw.TreatmentState))
            {
                var hasInlineChemistry =
                    sCa.HasValue
                    || sMg.HasValue
                    || sNa.HasValue
                    || sCl.HasValue
                    || sSo4.HasValue
                    || sHco3.HasValue;
                treatmentState =
                    raw.WaterProfileId.HasValue || hasInlineChemistry
                        ? "NotCalculated"
                        : "UnknownSource";
            }
            else if (
                !TryCanonicalizeVocabulary(
                    raw.TreatmentState,
                    AllowedWaterTreatmentStates,
                    $"{prefix}.TreatmentState",
                    out treatmentState,
                    out error
                )
            )
            {
                return false;
            }

            var rawAdditions = raw.Additions ?? [];
            if (rawAdditions.Count > MaxWaterAdditionsPerGroup)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.Additions");
                return false;
            }

            var normalizedAdditions = new List<PreparedBrewPlanWaterAddition>(rawAdditions.Count);
            for (var j = 0; j < rawAdditions.Count; j++)
            {
                var add = rawAdditions[j];
                var addPrefix = $"{prefix}.Additions[{j}]";
                if (add is null)
                {
                    error = new CommandError(CommandFailureKind.InvalidRequest, addPrefix);
                    return false;
                }

                if (!string.IsNullOrWhiteSpace(add.IngredientClientKey))
                {
                    var key = add.IngredientClientKey.Trim();
                    if (
                        !ingredientKeyMap.TryGetValue(key, out var ingIdx)
                        || !linkedIngredientIndices.Add(ingIdx)
                    )
                    {
                        error = new CommandError(
                            CommandFailureKind.InvalidRequest,
                            $"{addPrefix}.IngredientClientKey"
                        );
                        return false;
                    }

                    normalizedAdditions.Add(new PreparedBrewPlanWaterAddition(ingIdx, null));
                }
                else
                {
                    if (
                        add.IngredientClientKey is not null
                        && add.IngredientClientKey.Contains('\0', StringComparison.Ordinal)
                    )
                    {
                        error = new CommandError(
                            CommandFailureKind.InvalidRequest,
                            $"{addPrefix}.IngredientClientKey"
                        );
                        return false;
                    }

                    if (
                        string.IsNullOrWhiteSpace(add.OriginalName)
                        || !add.Amount.HasValue
                        || string.IsNullOrWhiteSpace(add.Unit)
                    )
                    {
                        error = new CommandError(CommandFailureKind.InvalidRequest, addPrefix);
                        return false;
                    }

                    var inlineInput = new BrewPlanIngredientInput(
                        add.OriginalName,
                        add.Amount.Value,
                        add.Unit,
                        Position: j,
                        Stage: "WaterTreatment",
                        PropertyBasis: add.PropertyBasis ?? "Explicit",
                        StockMode: add.StockMode ?? "Tracked",
                        CanonicalIngredientId: add.CanonicalIngredientId,
                        UnmappedPackageId: add.UnmappedPackageId,
                        IngredientReferenceId: add.IngredientReferenceId,
                        IngredientKind: "WaterAddition",
                        ManufacturerName: add.ManufacturerName,
                        CountryOfOrigin: add.CountryOfOrigin,
                        Form: add.Form,
                        ConcentrationPercent: add.ConcentrationPercent,
                        ConcentrationBasis: add.ConcentrationBasis,
                        DensityGPerMl: add.DensityGPerMl
                    );

                    if (
                        !TryNormalizeSingleIngredient(
                            inlineInput,
                            addPrefix,
                            new Dictionary<string, int>(StringComparer.Ordinal),
                            new HashSet<int>(),
                            j,
                            out var preparedInline,
                            out error
                        )
                    )
                    {
                        return false;
                    }

                    normalizedAdditions.Add(
                        new PreparedBrewPlanWaterAddition(null, preparedInline)
                    );
                }
            }

            normalizedGroups.Add(
                new PreparedBrewPlanWaterGroup(
                    kind,
                    raw.WaterProfileId,
                    sourceName,
                    volumeMl,
                    sCa,
                    sMg,
                    sNa,
                    sCl,
                    sSo4,
                    sHco3,
                    sPh,
                    tCaMin,
                    tCaMax,
                    tMgMin,
                    tMgMax,
                    tNaMin,
                    tNaMax,
                    tClMin,
                    tClMax,
                    tSo4Min,
                    tSo4Max,
                    tHco3Min,
                    tHco3Max,
                    pCa,
                    pMg,
                    pNa,
                    pCl,
                    pSo4,
                    pHco3,
                    treatmentState,
                    calculationMethod,
                    notes,
                    normalizedAdditions
                )
            );
        }

        groups = normalizedGroups;
        return true;
    }

    public static bool TryNormalizeSingleIngredient(
        BrewPlanIngredientInput? raw,
        string prefix,
        IDictionary<string, int> ingredientKeyMap,
        ISet<int> usedPositions,
        int index,
        out PreparedBrewPlanIngredient prepared,
        out CommandError? error
    )
    {
        prepared = null!;
        error = null;

        if (raw is null)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, prefix);
            return false;
        }

        if (raw.SourceIngredientId == Guid.Empty)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                $"{prefix}.SourceIngredientId"
            );
            return false;
        }

        if (raw.CanonicalIngredientId == Guid.Empty)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                $"{prefix}.CanonicalIngredientId"
            );
            return false;
        }

        if (raw.UnmappedPackageId == Guid.Empty)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                $"{prefix}.UnmappedPackageId"
            );
            return false;
        }

        if (raw.IngredientReferenceId == Guid.Empty)
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                $"{prefix}.IngredientReferenceId"
            );
            return false;
        }

        if (
            !TryNormalizeRequiredText(
                raw.OriginalName,
                $"{prefix}.OriginalName",
                maxNameLength,
                out var originalName,
                out error
            )
        )
        {
            return false;
        }

        if (
            !TryNormalizeNumeric(
                raw.Amount,
                $"{prefix}.Amount",
                0.000001m,
                MaxNumeric18Scale6,
                out var normalizedAmount,
                out error
            )
        )
        {
            return false;
        }

        var amount = normalizedAmount!.Value;
        if (
            !TryCanonicalizeVocabulary(
                raw.Unit,
                AllowedUnits,
                $"{prefix}.Unit",
                out var unit,
                out error
            )
        )
        {
            return false;
        }

        if (
            string.Equals(unit, "each", StringComparison.Ordinal)
            && amount != Math.Truncate(amount)
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.Amount");
            return false;
        }

        if (raw.Position < 0 || !usedPositions.Add(raw.Position))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.Position");
            return false;
        }

        if (
            !TryCanonicalizeVocabulary(
                raw.Stage,
                AllowedStages,
                $"{prefix}.Stage",
                out var stage,
                out error
            )
        )
        {
            return false;
        }

        if (
            !TryCanonicalizeVocabulary(
                raw.PropertyBasis,
                AllowedPropertyBases,
                $"{prefix}.PropertyBasis",
                out var propertyBasis,
                out error
            )
        )
        {
            return false;
        }

        if (
            !TryCanonicalizeVocabulary(
                raw.StockMode,
                AllowedStockModes,
                $"{prefix}.StockMode",
                out var stockMode,
                out error
            )
        )
        {
            return false;
        }

        if (
            !raw.CanonicalIngredientId.HasValue
            && !raw.UnmappedPackageId.HasValue
            && string.Equals(stockMode, "Tracked", StringComparison.Ordinal)
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.StockMode");
            return false;
        }

        string? ingredientKind = null;
        if (!string.IsNullOrWhiteSpace(raw.IngredientKind))
        {
            if (
                !TryCanonicalizeVocabulary(
                    raw.IngredientKind,
                    AllowedIngredientKinds,
                    $"{prefix}.IngredientKind",
                    out var canonicalKind,
                    out error
                )
            )
            {
                return false;
            }

            ingredientKind = canonicalKind;
        }
        else if (
            raw.IngredientKind is not null
            && raw.IngredientKind.Contains('\0', StringComparison.Ordinal)
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.IngredientKind");
            return false;
        }

        if (
            !TryNormalizeOptionalClientKey(
                raw.ClientKey,
                $"{prefix}.ClientKey",
                out var clientKey,
                out error
            )
        )
        {
            return false;
        }

        if (clientKey is not null && !ingredientKeyMap.TryAdd(clientKey, index))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.ClientKey");
            return false;
        }

        if (
            !TryNormalizeOptionalText(
                raw.ManufacturerName,
                $"{prefix}.ManufacturerName",
                maxShortTextLength,
                out var manufacturerName,
                out error
            )
            || !TryNormalizeOptionalText(
                raw.CountryOfOrigin,
                $"{prefix}.CountryOfOrigin",
                maxShortTextLength,
                out var countryOfOrigin,
                out error
            )
            || !TryNormalizeOptionalText(
                raw.Form,
                $"{prefix}.Form",
                maxShortTextLength,
                out var form,
                out error
            )
        )
        {
            return false;
        }

        if (raw.CropYear.HasValue && raw.CropYear.Value < 1900)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.CropYear");
            return false;
        }

        if (
            !TryNormalizeNumeric(
                raw.AlphaAcidPercent,
                $"{prefix}.AlphaAcidPercent",
                0m,
                100m,
                out var alphaAcid,
                out error
            )
            || !TryNormalizeNumeric(
                raw.ColorEbc,
                $"{prefix}.ColorEbc",
                0m,
                MaxNumeric18Scale6,
                out var colorEbc,
                out error
            )
            || !TryNormalizeNumeric(
                raw.ExtractPercent,
                $"{prefix}.ExtractPercent",
                0m,
                100m,
                out var extractPercent,
                out error
            )
            || !TryNormalizeNumeric(
                raw.MoisturePercent,
                $"{prefix}.MoisturePercent",
                0m,
                100m,
                out var moisturePercent,
                out error
            )
            || !TryNormalizeNumeric(
                raw.ConcentrationPercent,
                $"{prefix}.ConcentrationPercent",
                0m,
                100m,
                out var concentrationPercent,
                out error
            )
            || !TryNormalizeNumeric(
                raw.DensityGPerMl,
                $"{prefix}.DensityGPerMl",
                0.000001m,
                MaxNumeric18Scale6,
                out var densityGPerMl,
                out error
            )
        )
        {
            return false;
        }

        string? extractBasis = null;
        if (!string.IsNullOrWhiteSpace(raw.ExtractBasis))
        {
            if (
                !TryCanonicalizeVocabulary(
                    raw.ExtractBasis,
                    AllowedExtractBases,
                    $"{prefix}.ExtractBasis",
                    out var canonicalExtractBasis,
                    out error
                )
            )
            {
                return false;
            }

            extractBasis = canonicalExtractBasis;
        }
        else if (
            raw.ExtractBasis is not null
            && raw.ExtractBasis.Contains('\0', StringComparison.Ordinal)
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.ExtractBasis");
            return false;
        }
        else if (extractPercent.HasValue)
        {
            extractBasis = "Unknown";
        }

        string? concentrationBasis = null;
        if (!string.IsNullOrWhiteSpace(raw.ConcentrationBasis))
        {
            if (
                !TryCanonicalizeVocabulary(
                    raw.ConcentrationBasis,
                    AllowedConcentrationBases,
                    $"{prefix}.ConcentrationBasis",
                    out var canonicalConcentrationBasis,
                    out error
                )
            )
            {
                return false;
            }

            concentrationBasis = canonicalConcentrationBasis;
        }
        else if (
            raw.ConcentrationBasis is not null
            && raw.ConcentrationBasis.Contains('\0', StringComparison.Ordinal)
        )
        {
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                $"{prefix}.ConcentrationBasis"
            );
            return false;
        }
        else if (concentrationPercent.HasValue)
        {
            concentrationBasis = "Unknown";
        }

        string? grainState = null;
        if (!string.IsNullOrWhiteSpace(raw.GrainState))
        {
            if (
                !TryCanonicalizeVocabulary(
                    raw.GrainState,
                    AllowedGrainStates,
                    $"{prefix}.GrainState",
                    out var canonicalGrainState,
                    out error
                )
            )
            {
                return false;
            }

            grainState = canonicalGrainState;
        }
        else if (
            raw.GrainState is not null
            && raw.GrainState.Contains('\0', StringComparison.Ordinal)
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.GrainState");
            return false;
        }

        prepared = new PreparedBrewPlanIngredient(
            clientKey,
            raw.SourceIngredientId,
            raw.CanonicalIngredientId,
            raw.UnmappedPackageId,
            raw.IngredientReferenceId,
            originalName,
            amount,
            unit,
            ingredientKind,
            manufacturerName,
            countryOfOrigin,
            form,
            raw.CropYear,
            alphaAcid,
            colorEbc,
            extractPercent,
            extractBasis,
            moisturePercent,
            concentrationPercent,
            concentrationBasis,
            densityGPerMl,
            grainState,
            propertyBasis,
            stockMode,
            raw.Position,
            stage
        );
        return true;
    }

    public static bool TryCanonicalizeVocabulary(
        string? raw,
        string[] allowed,
        string fieldName,
        out string canonical,
        out CommandError? error
    )
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            canonical = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var trimmed = raw.Trim();
        foreach (var candidate in allowed)
        {
            if (string.Equals(trimmed, candidate, StringComparison.OrdinalIgnoreCase))
            {
                canonical = candidate;
                error = null;
                return true;
            }
        }

        canonical = string.Empty;
        error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
        return false;
    }

    public static bool TryNormalizeNumeric(
        decimal? raw,
        string fieldName,
        decimal minInclusive,
        decimal maxInclusive,
        out decimal? normalized,
        out CommandError? error
    )
    {
        if (!raw.HasValue)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (raw.Value < minInclusive || raw.Value > maxInclusive)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var rounded = Math.Round(raw.Value, 6, MidpointRounding.AwayFromZero);
        if (rounded < minInclusive || rounded > maxInclusive)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = rounded;
        error = null;
        return true;
    }

    public static bool TryNormalizeRequiredText(
        string? raw,
        string fieldName,
        int maxLength,
        out string normalized,
        out CommandError? error
    )
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            normalized = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Contains('\0', StringComparison.Ordinal) || trimmed.Length > maxLength)
        {
            normalized = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }

    public static bool TryNormalizeOptionalText(
        string? raw,
        string fieldName,
        int maxLength,
        out string? normalized,
        out CommandError? error
    )
    {
        if (raw is null)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (raw.Contains('\0', StringComparison.Ordinal))
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (trimmed.Length > maxLength)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }

    private static bool TryNormalizeIonRange(
        decimal? rawMin,
        decimal? rawMax,
        string fieldPrefix,
        out decimal? min,
        out decimal? max,
        out CommandError? error
    )
    {
        if (
            !TryNormalizeNumeric(
                rawMin,
                $"{fieldPrefix}MinPpm",
                0m,
                MaxNumeric18Scale6,
                out min,
                out error
            )
            || !TryNormalizeNumeric(
                rawMax,
                $"{fieldPrefix}MaxPpm",
                0m,
                MaxNumeric18Scale6,
                out max,
                out error
            )
        )
        {
            min = null;
            max = null;
            return false;
        }

        if (min.HasValue && max.HasValue && min.Value > max.Value)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, $"{fieldPrefix}MinPpm");
            return false;
        }

        return true;
    }

    private static bool TryNormalizeOptionalClientKey(
        string? raw,
        string fieldName,
        out string? normalized,
        out CommandError? error
    )
    {
        if (raw is null)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (raw.Contains('\0', StringComparison.Ordinal))
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (trimmed.Length > maxClientKeyLength)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }

    private static bool HasStepCycle(IReadOnlyList<PreparedBrewPlanStep> steps)
    {
        var states = new int[steps.Count]; // 0 = unvisited, 1 = visiting, 2 = visited
        for (var i = 0; i < steps.Count; i++)
        {
            if (states[i] != 0)
            {
                continue;
            }

            var current = i;
            var path = new List<int>();
            while (current >= 0)
            {
                if (states[current] == 1)
                {
                    return true;
                }

                if (states[current] == 2)
                {
                    break;
                }

                states[current] = 1;
                path.Add(current);
                current = steps[current].ParentStepIndex ?? -1;
            }

            foreach (var node in path)
            {
                states[node] = 2;
            }
        }

        return false;
    }

    public static bool TryNormalizeSchedule(
        string? rawPrecision,
        DateOnly? rawScheduledOn,
        DateTimeOffset? rawScheduledAt,
        string? rawTimeZone,
        out string precision,
        out DateOnly? scheduledOn,
        out DateTimeOffset? scheduledAt,
        out string? timeZone,
        out CommandError? error
    )
    {
        precision = string.Empty;
        scheduledOn = null;
        scheduledAt = null;
        timeZone = null;

        if (
            string.IsNullOrWhiteSpace(rawPrecision)
            || rawPrecision.Contains('\0', StringComparison.Ordinal)
        )
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "SchedulePrecision");
            return false;
        }

        var trimmedPrecision = rawPrecision.Trim();
        var canonicalPrecision = Array.Find(
            AllowedSchedulePrecisions,
            p => string.Equals(p, trimmedPrecision, StringComparison.OrdinalIgnoreCase)
        );
        if (canonicalPrecision is null)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "SchedulePrecision");
            return false;
        }

        if (string.Equals(canonicalPrecision, "Unscheduled", StringComparison.Ordinal))
        {
            if (rawScheduledOn.HasValue)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "ScheduledOn");
                return false;
            }

            if (rawScheduledAt.HasValue)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "ScheduledAt");
                return false;
            }

            if (rawTimeZone is not null)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "ScheduleTimeZone");
                return false;
            }

            precision = canonicalPrecision;
            error = null;
            return true;
        }

        string? normalizedTz = null;
        if (rawTimeZone is not null)
        {
            if (
                string.IsNullOrWhiteSpace(rawTimeZone)
                || rawTimeZone.Contains('\0', StringComparison.Ordinal)
            )
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "ScheduleTimeZone");
                return false;
            }

            var trimmedTz = rawTimeZone.Trim();
            if (trimmedTz.Length > maxTimeZoneLength)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "ScheduleTimeZone");
                return false;
            }

            if (string.Equals(trimmedTz, "UTC", StringComparison.OrdinalIgnoreCase))
            {
                normalizedTz = "UTC";
            }
            else if (TimeZoneInfo.TryConvertIanaIdToWindowsId(trimmedTz, out _))
            {
                normalizedTz = trimmedTz;
            }
            else
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "ScheduleTimeZone");
                return false;
            }
        }

        if (string.Equals(canonicalPrecision, "Date", StringComparison.Ordinal))
        {
            if (!rawScheduledOn.HasValue)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "ScheduledOn");
                return false;
            }

            if (rawScheduledAt.HasValue)
            {
                error = new CommandError(CommandFailureKind.InvalidRequest, "ScheduledAt");
                return false;
            }

            precision = canonicalPrecision;
            scheduledOn = rawScheduledOn;
            timeZone = normalizedTz;
            error = null;
            return true;
        }

        // Instant
        if (!rawScheduledAt.HasValue)
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, "ScheduledAt");
            return false;
        }

        precision = canonicalPrecision;
        scheduledOn = rawScheduledOn;
        scheduledAt = rawScheduledAt.Value.ToUniversalTime();
        timeZone = normalizedTz;
        error = null;
        return true;
    }

    public static bool TryNormalizeOptionalReason(
        string? raw,
        out string? normalized,
        out CommandError? error
    )
    {
        if (raw is null)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (raw.Contains('\0', StringComparison.Ordinal))
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, "Reason");
            return false;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length == 0)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (trimmed.Length > maxReasonLength)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, "Reason");
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }
}
