using System.Text;
using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Recipes.Models.Commands;

namespace BrewBotApp.Application.Recipes;

internal static class RecipeValidation
{
    internal const decimal MaxNumeric18Scale6 = 999_999_999_999.999999m;
    internal const decimal MinNumeric18Scale6 = -999_999_999_999.999999m;
    internal const decimal MinTemperatureC = -273.15m;
    internal const decimal MaxPh = 14m;
    internal const int MaxIngredients = 500;
    internal const int MaxSteps = 500;

    private const int maxIdempotencyKeyBytes = 256;
    private const int maxNameLength = 200;
    private const int maxNotesLength = 4000;
    private const int maxClientKeyLength = 100;
    private const int maxSourceKindLength = 100;
    private const int maxSourceUrlLength = 2000;
    private const int maxSourceFormatLength = 100;
    private const int maxSourceRawJsonLength = 65536;

    internal static readonly string[] AllowedVisibilities = ["Private", "Unlisted", "Public"];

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

    public static bool TryNormalizeVisibility(
        string? raw,
        out string normalized,
        out CommandError? error
    ) =>
        TryCanonicalizeVocabulary(
            raw,
            AllowedVisibilities,
            "Visibility",
            out normalized,
            out error
        );

    public static bool TryNormalizeOptionalNotes(
        string? raw,
        string fieldName,
        out string? normalized,
        out CommandError? error
    ) => TryNormalizeOptionalText(raw, fieldName, maxNotesLength, out normalized, out error);

    public static bool TryNormalizeNotesPatch(
        RecipeFieldPatch<string?> patch,
        string fieldName,
        out RecipeFieldPatch<string?> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = RecipeFieldPatch<string?>.Unchanged;
            error = null;
            return true;
        }

        if (patch.Value is null)
        {
            normalized = RecipeFieldPatch<string?>.Clear;
            error = null;
            return true;
        }

        if (
            !TryNormalizeRequiredText(
                patch.Value,
                fieldName,
                maxNotesLength,
                out var trimmed,
                out error
            )
        )
        {
            normalized = RecipeFieldPatch<string?>.Unchanged;
            return false;
        }

        normalized = RecipeFieldPatch<string?>.Set(trimmed);
        error = null;
        return true;
    }

    public static bool TryNormalizeOptionalGuid(
        Guid? raw,
        string fieldName,
        out Guid? normalized,
        out CommandError? error
    )
    {
        if (!raw.HasValue)
        {
            normalized = null;
            error = null;
            return true;
        }

        if (raw.Value == Guid.Empty)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = raw.Value;
        error = null;
        return true;
    }

    public static bool TryNormalizeGuidPatch(
        RecipeFieldPatch<Guid?> patch,
        string fieldName,
        out RecipeFieldPatch<Guid?> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = RecipeFieldPatch<Guid?>.Unchanged;
            error = null;
            return true;
        }

        if (!patch.Value.HasValue)
        {
            normalized = RecipeFieldPatch<Guid?>.Clear;
            error = null;
            return true;
        }

        if (patch.Value.Value == Guid.Empty)
        {
            normalized = RecipeFieldPatch<Guid?>.Unchanged;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = RecipeFieldPatch<Guid?>.Set(patch.Value.Value);
        error = null;
        return true;
    }

    public static bool TryNormalizeTargets(
        RecipeTargetsInput? raw,
        out PreparedRecipeTargets normalized,
        out CommandError? error
    )
    {
        if (raw is null)
        {
            normalized = new PreparedRecipeTargets(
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
            !TryNormalizeBoundedDecimal(
                raw.TargetVolumeMl,
                0m,
                MaxNumeric18Scale6,
                "Targets.TargetVolumeMl",
                out var targetVolumeMl,
                out error
            )
        )
        {
            normalized = null!;
            return false;
        }

        string? volumeBasis = null;
        if (raw.TargetVolumeBasis is not null)
        {
            if (string.IsNullOrWhiteSpace(raw.TargetVolumeBasis))
            {
                if (targetVolumeMl.HasValue)
                {
                    normalized = null!;
                    error = new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "Targets.TargetVolumeBasis"
                    );
                    return false;
                }
            }
            else if (
                !TryCanonicalizeVocabulary(
                    raw.TargetVolumeBasis,
                    AllowedVolumeBases,
                    "Targets.TargetVolumeBasis",
                    out volumeBasis,
                    out error
                )
            )
            {
                normalized = null!;
                return false;
            }
        }

        if (targetVolumeMl.HasValue && volumeBasis is null)
        {
            normalized = null!;
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "Targets.TargetVolumeBasis"
            );
            return false;
        }

        if (!targetVolumeMl.HasValue && volumeBasis is not null)
        {
            normalized = null!;
            error = new CommandError(CommandFailureKind.InvalidRequest, "Targets.TargetVolumeMl");
            return false;
        }

        if (
            !TryNormalizeBoundedDecimal(
                raw.TargetOgBrix,
                0m,
                100m,
                "Targets.TargetOgBrix",
                out var targetOgBrix,
                out error
            )
            || !TryNormalizeBoundedDecimal(
                raw.TargetFgBrix,
                MinNumeric18Scale6,
                100m,
                "Targets.TargetFgBrix",
                out var targetFgBrix,
                out error
            )
            || !TryNormalizeBoundedDecimal(
                raw.TargetAbvPercent,
                0m,
                100m,
                "Targets.TargetAbvPercent",
                out var targetAbvPercent,
                out error
            )
            || !TryNormalizeBoundedDecimal(
                raw.TargetIbu,
                0m,
                MaxNumeric18Scale6,
                "Targets.TargetIbu",
                out var targetIbu,
                out error
            )
            || !TryNormalizeBoundedDecimal(
                raw.TargetColorEbc,
                0m,
                MaxNumeric18Scale6,
                "Targets.TargetColorEbc",
                out var targetColorEbc,
                out error
            )
            || !TryNormalizeBoundedDecimal(
                raw.EfficiencyPercent,
                0m,
                100m,
                "Targets.EfficiencyPercent",
                out var efficiencyPercent,
                out error
            )
        )
        {
            normalized = null!;
            return false;
        }

        string? efficiencyBasis = null;
        if (raw.EfficiencyBasis is not null)
        {
            if (string.IsNullOrWhiteSpace(raw.EfficiencyBasis))
            {
                if (efficiencyPercent.HasValue)
                {
                    normalized = null!;
                    error = new CommandError(
                        CommandFailureKind.InvalidRequest,
                        "Targets.EfficiencyBasis"
                    );
                    return false;
                }
            }
            else if (
                !TryCanonicalizeVocabulary(
                    raw.EfficiencyBasis,
                    AllowedEfficiencyBases,
                    "Targets.EfficiencyBasis",
                    out efficiencyBasis,
                    out error
                )
            )
            {
                normalized = null!;
                return false;
            }
        }

        if (efficiencyPercent.HasValue && efficiencyBasis is null)
        {
            normalized = null!;
            error = new CommandError(CommandFailureKind.InvalidRequest, "Targets.EfficiencyBasis");
            return false;
        }

        if (!efficiencyPercent.HasValue && efficiencyBasis is not null)
        {
            normalized = null!;
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                "Targets.EfficiencyPercent"
            );
            return false;
        }

        normalized = new PreparedRecipeTargets(
            targetVolumeMl,
            volumeBasis,
            targetOgBrix,
            targetFgBrix,
            targetAbvPercent,
            targetIbu,
            targetColorEbc,
            efficiencyPercent,
            efficiencyBasis
        );
        error = null;
        return true;
    }

    public static bool TryNormalizeSource(
        RecipeSourceInput? raw,
        out PreparedRecipeSource normalized,
        out CommandError? error
    )
    {
        if (raw is null)
        {
            normalized = new PreparedRecipeSource("Manual", null, null, null, null, null);
            error = null;
            return true;
        }

        if (
            !TryNormalizeRequiredText(
                raw.SourceKind,
                "Source.SourceKind",
                maxSourceKindLength,
                out var sourceKind,
                out error
            )
            || !TryNormalizeOptionalText(
                raw.SourceUrl,
                "Source.SourceUrl",
                maxSourceUrlLength,
                out var sourceUrl,
                out error
            )
            || !TryNormalizeOptionalText(
                raw.SourceName,
                "Source.SourceName",
                maxNameLength,
                out var sourceName,
                out error
            )
            || !TryNormalizeOptionalText(
                raw.SourceAuthor,
                "Source.SourceAuthor",
                maxNameLength,
                out var sourceAuthor,
                out error
            )
            || !TryNormalizeOptionalText(
                raw.SourceFormat,
                "Source.SourceFormat",
                maxSourceFormatLength,
                out var sourceFormat,
                out error
            )
            || !TryNormalizeOptionalText(
                raw.SourceRawJson,
                "Source.SourceRawJson",
                maxSourceRawJsonLength,
                out var sourceRawJson,
                out error
            )
        )
        {
            normalized = null!;
            return false;
        }

        if (string.Equals(sourceKind, "Manual", StringComparison.OrdinalIgnoreCase))
        {
            sourceKind = "Manual";
        }

        if (sourceRawJson is not null)
        {
            try
            {
                using var parsed = JsonDocument.Parse(sourceRawJson);
            }
            catch (JsonException)
            {
                normalized = null!;
                error = new CommandError(CommandFailureKind.InvalidRequest, "Source.SourceRawJson");
                return false;
            }
        }

        normalized = new PreparedRecipeSource(
            sourceKind,
            sourceUrl,
            sourceName,
            sourceAuthor,
            sourceFormat,
            sourceRawJson
        );
        error = null;
        return true;
    }

    public static bool TryNormalizeIngredientsAndSteps(
        IReadOnlyList<RecipeIngredientInput>? rawIngredients,
        IReadOnlyList<RecipeStepInput>? rawSteps,
        bool requireAtLeastOneIngredient,
        out IReadOnlyList<PreparedRecipeIngredient> preparedIngredients,
        out IReadOnlyList<PreparedRecipeStep> preparedSteps,
        out CommandError? error
    )
    {
        if (rawIngredients is null)
        {
            preparedIngredients = [];
            preparedSteps = [];
            error = new CommandError(CommandFailureKind.InvalidRequest, "Ingredients");
            return false;
        }

        if (
            (requireAtLeastOneIngredient && rawIngredients.Count == 0)
            || rawIngredients.Count > MaxIngredients
        )
        {
            preparedIngredients = [];
            preparedSteps = [];
            error = new CommandError(CommandFailureKind.InvalidRequest, "Ingredients");
            return false;
        }

        var ingredientList = new List<PreparedRecipeIngredient>(rawIngredients.Count);
        var ingredientKeyMap = new Dictionary<string, int>(StringComparer.Ordinal);

        for (var i = 0; i < rawIngredients.Count; i++)
        {
            var item = rawIngredients[i];
            if (item is null)
            {
                preparedIngredients = [];
                preparedSteps = [];
                error = new CommandError(CommandFailureKind.InvalidRequest, $"Ingredients[{i}]");
                return false;
            }

            if (!TryNormalizeIngredient(item, i, out var preparedItem, out error))
            {
                preparedIngredients = [];
                preparedSteps = [];
                return false;
            }

            if (preparedItem.ClientKey is not null)
            {
                if (!ingredientKeyMap.TryAdd(preparedItem.ClientKey, i))
                {
                    preparedIngredients = [];
                    preparedSteps = [];
                    error = new CommandError(
                        CommandFailureKind.InvalidRequest,
                        $"Ingredients[{i}].ClientKey"
                    );
                    return false;
                }
            }

            ingredientList.Add(preparedItem);
        }

        if (rawSteps is null || rawSteps.Count == 0)
        {
            preparedIngredients = ingredientList;
            preparedSteps = [];
            error = null;
            return true;
        }

        if (rawSteps.Count > MaxSteps)
        {
            preparedIngredients = [];
            preparedSteps = [];
            error = new CommandError(CommandFailureKind.InvalidRequest, "Steps");
            return false;
        }

        var stepDrafts = new List<(
            string? ClientKey,
            string? ParentStepClientKey,
            int? IngredientIndex,
            string Kind,
            int Position,
            string Name,
            string? Description,
            int? DurationSeconds,
            int? RelativeOffsetSeconds,
            decimal? TemperatureMinC,
            decimal? TemperatureMaxC,
            decimal? PhMin,
            decimal? PhMax,
            string? ExpectedMeasurement
        )>(rawSteps.Count);
        var stepKeyMap = new Dictionary<string, int>(StringComparer.Ordinal);

        for (var i = 0; i < rawSteps.Count; i++)
        {
            var step = rawSteps[i];
            if (step is null)
            {
                preparedIngredients = [];
                preparedSteps = [];
                error = new CommandError(CommandFailureKind.InvalidRequest, $"Steps[{i}]");
                return false;
            }

            if (
                !TryNormalizeOptionalText(
                    step.ClientKey,
                    $"Steps[{i}].ClientKey",
                    maxClientKeyLength,
                    out var clientKey,
                    out error
                )
                || !TryNormalizeOptionalText(
                    step.ParentStepClientKey,
                    $"Steps[{i}].ParentStepClientKey",
                    maxClientKeyLength,
                    out var parentClientKey,
                    out error
                )
                || !TryNormalizeOptionalText(
                    step.IngredientClientKey,
                    $"Steps[{i}].IngredientClientKey",
                    maxClientKeyLength,
                    out var ingredientClientKey,
                    out error
                )
                || !TryCanonicalizeVocabulary(
                    step.Kind,
                    AllowedStepKinds,
                    $"Steps[{i}].Kind",
                    out var kind,
                    out error
                )
                || !TryNormalizeRequiredText(
                    step.Name,
                    $"Steps[{i}].Name",
                    maxNameLength,
                    out var name,
                    out error
                )
                || !TryNormalizeOptionalText(
                    step.Description,
                    $"Steps[{i}].Description",
                    maxNotesLength,
                    out var description,
                    out error
                )
            )
            {
                preparedIngredients = [];
                preparedSteps = [];
                return false;
            }

            if (step.Position < 0)
            {
                preparedIngredients = [];
                preparedSteps = [];
                error = new CommandError(CommandFailureKind.InvalidRequest, $"Steps[{i}].Position");
                return false;
            }

            if (step.DurationSeconds.HasValue && step.DurationSeconds.Value < 0)
            {
                preparedIngredients = [];
                preparedSteps = [];
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Steps[{i}].DurationSeconds"
                );
                return false;
            }

            if (step.RelativeOffsetSeconds.HasValue && step.RelativeOffsetSeconds.Value < 0)
            {
                preparedIngredients = [];
                preparedSteps = [];
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Steps[{i}].RelativeOffsetSeconds"
                );
                return false;
            }

            if (
                !TryNormalizeBoundedDecimal(
                    step.TemperatureMinC,
                    MinTemperatureC,
                    MaxNumeric18Scale6,
                    $"Steps[{i}].TemperatureMinC",
                    out var tempMinC,
                    out error
                )
                || !TryNormalizeBoundedDecimal(
                    step.TemperatureMaxC,
                    MinTemperatureC,
                    MaxNumeric18Scale6,
                    $"Steps[{i}].TemperatureMaxC",
                    out var tempMaxC,
                    out error
                )
                || !TryNormalizeBoundedDecimal(
                    step.PhMin,
                    0m,
                    MaxPh,
                    $"Steps[{i}].PhMin",
                    out var phMin,
                    out error
                )
                || !TryNormalizeBoundedDecimal(
                    step.PhMax,
                    0m,
                    MaxPh,
                    $"Steps[{i}].PhMax",
                    out var phMax,
                    out error
                )
            )
            {
                preparedIngredients = [];
                preparedSteps = [];
                return false;
            }

            if (tempMinC.HasValue && tempMaxC.HasValue && tempMinC.Value > tempMaxC.Value)
            {
                preparedIngredients = [];
                preparedSteps = [];
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Steps[{i}].TemperatureMaxC"
                );
                return false;
            }

            if (phMin.HasValue && phMax.HasValue && phMin.Value > phMax.Value)
            {
                preparedIngredients = [];
                preparedSteps = [];
                error = new CommandError(CommandFailureKind.InvalidRequest, $"Steps[{i}].PhMax");
                return false;
            }

            string? expectedMeasurement = null;
            if (!string.IsNullOrWhiteSpace(step.ExpectedMeasurement))
            {
                if (
                    !TryCanonicalizeVocabulary(
                        step.ExpectedMeasurement,
                        AllowedExpectedMeasurements,
                        $"Steps[{i}].ExpectedMeasurement",
                        out expectedMeasurement,
                        out error
                    )
                )
                {
                    preparedIngredients = [];
                    preparedSteps = [];
                    return false;
                }
            }

            int? ingredientIndex = null;
            if (ingredientClientKey is not null)
            {
                if (!ingredientKeyMap.TryGetValue(ingredientClientKey, out var resolvedIdx))
                {
                    preparedIngredients = [];
                    preparedSteps = [];
                    error = new CommandError(
                        CommandFailureKind.InvalidRequest,
                        $"Steps[{i}].IngredientClientKey"
                    );
                    return false;
                }

                ingredientIndex = resolvedIdx;
            }

            if (clientKey is not null)
            {
                if (!stepKeyMap.TryAdd(clientKey, i))
                {
                    preparedIngredients = [];
                    preparedSteps = [];
                    error = new CommandError(
                        CommandFailureKind.InvalidRequest,
                        $"Steps[{i}].ClientKey"
                    );
                    return false;
                }
            }

            stepDrafts.Add(
                (
                    clientKey,
                    parentClientKey,
                    ingredientIndex,
                    kind,
                    step.Position,
                    name,
                    description,
                    step.DurationSeconds,
                    step.RelativeOffsetSeconds,
                    tempMinC,
                    tempMaxC,
                    phMin,
                    phMax,
                    expectedMeasurement
                )
            );
        }

        var parentIndices = new int?[stepDrafts.Count];
        for (var i = 0; i < stepDrafts.Count; i++)
        {
            var parentKey = stepDrafts[i].ParentStepClientKey;
            if (parentKey is null)
            {
                continue;
            }

            if (!stepKeyMap.TryGetValue(parentKey, out var parentIdx) || parentIdx == i)
            {
                preparedIngredients = [];
                preparedSteps = [];
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    $"Steps[{i}].ParentStepClientKey"
                );
                return false;
            }

            parentIndices[i] = parentIdx;
        }

        if (!TryComputeStepDepths(parentIndices, out var depths))
        {
            preparedIngredients = [];
            preparedSteps = [];
            error = new CommandError(CommandFailureKind.InvalidRequest, "Steps");
            return false;
        }

        var finalSteps = new List<PreparedRecipeStep>(stepDrafts.Count);
        for (var i = 0; i < stepDrafts.Count; i++)
        {
            var d = stepDrafts[i];
            finalSteps.Add(
                new PreparedRecipeStep(
                    d.ClientKey,
                    parentIndices[i],
                    d.IngredientIndex,
                    depths[i],
                    d.Kind,
                    d.Position,
                    d.Name,
                    d.Description,
                    d.DurationSeconds,
                    d.RelativeOffsetSeconds,
                    d.TemperatureMinC,
                    d.TemperatureMaxC,
                    d.PhMin,
                    d.PhMax,
                    d.ExpectedMeasurement
                )
            );
        }

        preparedIngredients = ingredientList;
        preparedSteps = finalSteps;
        error = null;
        return true;
    }

    private static bool TryComputeStepDepths(int?[] parentIndices, out int[] depths)
    {
        depths = new int[parentIndices.Length];
        var state = new int[parentIndices.Length]; // 0 = unvisited, 1 = visiting, 2 = visited

        for (var i = 0; i < parentIndices.Length; i++)
        {
            if (state[i] == 2)
            {
                continue;
            }

            var path = new List<int>();
            var current = (int?)i;
            while (current.HasValue)
            {
                var node = current.Value;
                if (state[node] == 1)
                {
                    return false;
                }

                if (state[node] == 2)
                {
                    break;
                }

                state[node] = 1;
                path.Add(node);
                current = parentIndices[node];
            }

            for (var p = path.Count - 1; p >= 0; p--)
            {
                var node = path[p];
                var parent = parentIndices[node];
                depths[node] = parent.HasValue ? depths[parent.Value] + 1 : 0;
                state[node] = 2;
            }
        }

        return true;
    }

    private static bool TryNormalizeIngredient(
        RecipeIngredientInput item,
        int index,
        out PreparedRecipeIngredient prepared,
        out CommandError? error
    )
    {
        var prefix = $"Ingredients[{index}]";
        if (
            !TryNormalizeOptionalText(
                item.ClientKey,
                $"{prefix}.ClientKey",
                maxClientKeyLength,
                out var clientKey,
                out error
            )
            || !TryNormalizeOptionalGuid(
                item.CanonicalIngredientId,
                $"{prefix}.CanonicalIngredientId",
                out var canonicalId,
                out error
            )
            || !TryNormalizeRequiredText(
                item.OriginalName,
                $"{prefix}.OriginalName",
                maxNameLength,
                out var originalName,
                out error
            )
            || !TryCanonicalizeVocabulary(
                item.Unit,
                AllowedUnits,
                $"{prefix}.Unit",
                out var unit,
                out error
            )
            || !TryCanonicalizeVocabulary(
                item.Stage,
                AllowedStages,
                $"{prefix}.Stage",
                out var stage,
                out error
            )
        )
        {
            prepared = null!;
            return false;
        }

        if (item.Position < 0)
        {
            prepared = null!;
            error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.Position");
            return false;
        }

        if (
            !TryNormalizePositiveDecimal(item.Amount, $"{prefix}.Amount", out var amount, out error)
        )
        {
            prepared = null!;
            return false;
        }

        if (
            string.Equals(unit, "each", StringComparison.Ordinal)
            && amount != decimal.Truncate(amount)
        )
        {
            prepared = null!;
            error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.Amount");
            return false;
        }

        string? ingredientKind = null;
        if (!string.IsNullOrWhiteSpace(item.IngredientKind))
        {
            if (
                !TryCanonicalizeVocabulary(
                    item.IngredientKind,
                    AllowedIngredientKinds,
                    $"{prefix}.IngredientKind",
                    out ingredientKind,
                    out error
                )
            )
            {
                prepared = null!;
                return false;
            }
        }

        if (
            !TryNormalizeOptionalText(
                item.Notes,
                $"{prefix}.Notes",
                maxNotesLength,
                out var notes,
                out error
            )
            || !TryNormalizeOptionalText(
                item.ManufacturerName,
                $"{prefix}.ManufacturerName",
                maxNameLength,
                out var manufacturerName,
                out error
            )
            || !TryNormalizeOptionalText(
                item.CountryOfOrigin,
                $"{prefix}.CountryOfOrigin",
                maxNameLength,
                out var countryOfOrigin,
                out error
            )
            || !TryNormalizeOptionalText(
                item.Form,
                $"{prefix}.Form",
                maxNameLength,
                out var form,
                out error
            )
        )
        {
            prepared = null!;
            return false;
        }

        if (item.CropYear.HasValue && (item.CropYear.Value < 1900 || item.CropYear.Value > 9999))
        {
            prepared = null!;
            error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.CropYear");
            return false;
        }

        if (
            !TryNormalizeBoundedDecimal(
                item.AlphaAcidPercent,
                0m,
                100m,
                $"{prefix}.AlphaAcidPercent",
                out var alphaAcidPercent,
                out error
            )
            || !TryNormalizeBoundedDecimal(
                item.ColorEbc,
                0m,
                MaxNumeric18Scale6,
                $"{prefix}.ColorEbc",
                out var colorEbc,
                out error
            )
            || !TryNormalizeBoundedDecimal(
                item.ExtractPercent,
                0m,
                100m,
                $"{prefix}.ExtractPercent",
                out var extractPercent,
                out error
            )
            || !TryNormalizeBoundedDecimal(
                item.MoisturePercent,
                0m,
                100m,
                $"{prefix}.MoisturePercent",
                out var moisturePercent,
                out error
            )
            || !TryNormalizeBoundedDecimal(
                item.ConcentrationPercent,
                0m,
                100m,
                $"{prefix}.ConcentrationPercent",
                out var concentrationPercent,
                out error
            )
            || !TryNormalizeOptionalPositiveDecimal(
                item.DensityGPerMl,
                $"{prefix}.DensityGPerMl",
                out var densityGPerMl,
                out error
            )
        )
        {
            prepared = null!;
            return false;
        }

        string? extractBasis = null;
        if (!string.IsNullOrWhiteSpace(item.ExtractBasis))
        {
            if (
                !TryCanonicalizeVocabulary(
                    item.ExtractBasis,
                    AllowedExtractBases,
                    $"{prefix}.ExtractBasis",
                    out extractBasis,
                    out error
                )
            )
            {
                prepared = null!;
                return false;
            }
        }

        if (extractPercent.HasValue && extractBasis is null)
        {
            prepared = null!;
            error = new CommandError(CommandFailureKind.InvalidRequest, $"{prefix}.ExtractBasis");
            return false;
        }

        string? concentrationBasis = null;
        if (!string.IsNullOrWhiteSpace(item.ConcentrationBasis))
        {
            if (
                !TryCanonicalizeVocabulary(
                    item.ConcentrationBasis,
                    AllowedConcentrationBases,
                    $"{prefix}.ConcentrationBasis",
                    out concentrationBasis,
                    out error
                )
            )
            {
                prepared = null!;
                return false;
            }
        }

        if (concentrationPercent.HasValue && concentrationBasis is null)
        {
            prepared = null!;
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                $"{prefix}.ConcentrationBasis"
            );
            return false;
        }

        string? grainState = null;
        if (!string.IsNullOrWhiteSpace(item.GrainState))
        {
            if (
                !TryCanonicalizeVocabulary(
                    item.GrainState,
                    AllowedGrainStates,
                    $"{prefix}.GrainState",
                    out grainState,
                    out error
                )
            )
            {
                prepared = null!;
                return false;
            }
        }

        prepared = new PreparedRecipeIngredient(
            clientKey,
            canonicalId,
            originalName,
            amount,
            unit,
            ingredientKind,
            item.Position,
            stage,
            notes,
            manufacturerName,
            countryOfOrigin,
            form,
            item.CropYear,
            alphaAcidPercent,
            colorEbc,
            extractPercent,
            extractBasis,
            moisturePercent,
            concentrationPercent,
            concentrationBasis,
            densityGPerMl,
            grainState
        );
        error = null;
        return true;
    }

    private static bool TryCanonicalizeVocabulary(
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
        if (trimmed.Contains('\0', StringComparison.Ordinal))
        {
            canonical = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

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

    private static bool TryNormalizeRequiredText(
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
        if (trimmed.Length > maxLength || trimmed.Contains('\0', StringComparison.Ordinal))
        {
            normalized = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }

    private static bool TryNormalizeOptionalText(
        string? raw,
        string fieldName,
        int maxLength,
        out string? normalized,
        out CommandError? error
    )
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            if (raw is not null && raw.Contains('\0', StringComparison.Ordinal))
            {
                normalized = null;
                error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
                return false;
            }

            normalized = null;
            error = null;
            return true;
        }

        var trimmed = raw.Trim();
        if (trimmed.Length > maxLength || trimmed.Contains('\0', StringComparison.Ordinal))
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }

    private static bool TryNormalizeBoundedDecimal(
        decimal? raw,
        decimal minInclusive,
        decimal maxInclusive,
        string fieldName,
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

    private static bool TryNormalizePositiveDecimal(
        decimal raw,
        string fieldName,
        out decimal normalized,
        out CommandError? error
    )
    {
        if (raw <= 0m || raw > MaxNumeric18Scale6)
        {
            normalized = 0m;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var rounded = Math.Round(raw, 6, MidpointRounding.AwayFromZero);
        if (rounded <= 0m || rounded > MaxNumeric18Scale6)
        {
            normalized = 0m;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = rounded;
        error = null;
        return true;
    }

    private static bool TryNormalizeOptionalPositiveDecimal(
        decimal? raw,
        string fieldName,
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

        if (!TryNormalizePositiveDecimal(raw.Value, fieldName, out var positive, out error))
        {
            normalized = null;
            return false;
        }

        normalized = positive;
        error = null;
        return true;
    }
}
