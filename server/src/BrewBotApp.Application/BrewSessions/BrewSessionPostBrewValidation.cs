using BrewBotApp.Application.BrewSessions.Models.Commands;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewSessions;

internal static class BrewSessionPostBrewValidation
{
    internal const decimal MaxVolumeMl = 1_000_000_000m;
    private const int maxRoleLength = 100;
    private const int maxContainerKindLength = 100;
    private const int maxPackagingEntries = 50;
    private const int maxReleaseEquipmentUseIds = 20;

    internal static readonly DateOnly MinDate = new(1970, 1, 1);
    internal static readonly DateOnly MaxDate = new(2999, 12, 31);

    private static readonly IReadOnlyDictionary<string, string> targetStatusMap = new Dictionary<
        string,
        string
    >(StringComparer.OrdinalIgnoreCase)
    {
        ["Fermenting"] = "Fermenting",
        ["Packaging"] = "Packaging",
    };

    private static readonly IReadOnlyDictionary<string, string> stageKindMap = new Dictionary<
        string,
        string
    >(StringComparer.OrdinalIgnoreCase)
    {
        ["PrimaryFermentation"] = "PrimaryFermentation",
        ["SecondaryFermentation"] = "SecondaryFermentation",
        ["DiacetylRest"] = "DiacetylRest",
        ["DryHopping"] = "DryHopping",
        ["ColdCrash"] = "ColdCrash",
        ["Conditioning"] = "Conditioning",
        ["PackagingPrep"] = "PackagingPrep",
        ["Custom"] = "Custom",
    };

    private static readonly IReadOnlyDictionary<string, string> transferKindMap = new Dictionary<
        string,
        string
    >(StringComparer.OrdinalIgnoreCase)
    {
        ["Fill"] = "Fill",
        ["FullTransfer"] = "FullTransfer",
        ["PartialTransfer"] = "PartialTransfer",
        ["Release"] = "Release",
    };

    public static bool TryNormalizeTargetStatus(
        string? raw,
        out string normalized,
        out CommandError? error
    )
    {
        if (
            string.IsNullOrWhiteSpace(raw)
            || !targetStatusMap.TryGetValue(raw.Trim(), out var canonical)
        )
        {
            normalized = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, "TargetStatus");
            return false;
        }

        normalized = canonical;
        error = null;
        return true;
    }

    public static bool TryNormalizeOptionalStageKind(
        string? raw,
        out string? normalized,
        out CommandError? error
    )
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            normalized = null;
            error = null;
            return true;
        }

        if (!stageKindMap.TryGetValue(raw.Trim(), out var canonical))
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, "StageKind");
            return false;
        }

        normalized = canonical;
        error = null;
        return true;
    }

    public static bool TryNormalizeTransferKind(
        string? raw,
        out string normalized,
        out CommandError? error
    )
    {
        if (
            string.IsNullOrWhiteSpace(raw)
            || !transferKindMap.TryGetValue(raw.Trim(), out var canonical)
        )
        {
            normalized = string.Empty;
            error = new CommandError(CommandFailureKind.InvalidRequest, "TransferKind");
            return false;
        }

        normalized = canonical;
        error = null;
        return true;
    }

    public static bool TryNormalizeOptionalRole(
        string? raw,
        string fieldName,
        out string? normalized,
        out CommandError? error
    )
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            normalized = null;
            error = null;
            return true;
        }

        var trimmed = raw.Trim();
        if (trimmed.Contains('\0', StringComparison.Ordinal) || trimmed.Length > maxRoleLength)
        {
            normalized = null;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = trimmed;
        error = null;
        return true;
    }

    public static bool TryValidateOptionalPositiveVolumeMl(
        decimal? volumeMl,
        string fieldName,
        out CommandError? error
    )
    {
        if (volumeMl.HasValue && (volumeMl.Value <= 0m || volumeMl.Value > MaxVolumeMl))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        error = null;
        return true;
    }

    public static bool TryValidateOptionalDateOnly(
        DateOnly? value,
        string fieldName,
        out CommandError? error
    )
    {
        if (value.HasValue && (value.Value < MinDate || value.Value > MaxDate))
        {
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        error = null;
        return true;
    }

    public static bool TryNormalizePackagingEntries(
        IReadOnlyList<BrewPackagingEntryInput>? entries,
        out IReadOnlyList<BrewPackagingEntryInput> normalized,
        out CommandError? error
    )
    {
        if (entries is null || entries.Count == 0 || entries.Count > maxPackagingEntries)
        {
            normalized = [];
            error = new CommandError(CommandFailureKind.InvalidRequest, "Entries");
            return false;
        }

        var list = new List<BrewPackagingEntryInput>(entries.Count);
        foreach (var entry in entries)
        {
            if (entry is null || string.IsNullOrWhiteSpace(entry.ContainerKind))
            {
                normalized = [];
                error = new CommandError(CommandFailureKind.InvalidRequest, "Entries");
                return false;
            }

            var kind = entry.ContainerKind.Trim();
            if (
                kind.Contains('\0', StringComparison.Ordinal)
                || kind.Length > maxContainerKindLength
                || entry.FilledCount < 1
                || entry.NominalVolumeMl <= 0m
                || entry.NominalVolumeMl > MaxVolumeMl
                || decimal.Round(entry.NominalVolumeMl, 6, MidpointRounding.AwayFromZero)
                    != entry.NominalVolumeMl
            )
            {
                normalized = [];
                error = new CommandError(CommandFailureKind.InvalidRequest, "Entries");
                return false;
            }

            list.Add(new BrewPackagingEntryInput(kind, entry.FilledCount, entry.NominalVolumeMl));
        }

        normalized = list;
        error = null;
        return true;
    }

    public static bool TryNormalizeReleaseEquipmentUseIds(
        IReadOnlyList<Guid>? ids,
        out IReadOnlyList<Guid> normalized,
        out CommandError? error
    )
    {
        if (ids is null || ids.Count == 0)
        {
            normalized = [];
            error = null;
            return true;
        }

        if (ids.Count > maxReleaseEquipmentUseIds)
        {
            normalized = [];
            error = new CommandError(CommandFailureKind.InvalidRequest, "ReleaseEquipmentUseIds");
            return false;
        }

        var seen = new HashSet<Guid>();
        var list = new List<Guid>(ids.Count);
        foreach (var id in ids)
        {
            if (id == Guid.Empty || !seen.Add(id))
            {
                normalized = [];
                error = new CommandError(
                    CommandFailureKind.InvalidRequest,
                    "ReleaseEquipmentUseIds"
                );
                return false;
            }

            list.Add(id);
        }

        normalized = list;
        error = null;
        return true;
    }
}
