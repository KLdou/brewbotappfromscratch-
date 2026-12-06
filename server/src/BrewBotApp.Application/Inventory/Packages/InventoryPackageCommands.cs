using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;

namespace BrewBotApp.Application.Inventory.Packages;

public sealed class InventoryPackageCommands : IInventoryPackageCommands
{
    private const int minCropYear = 1900;
    private const decimal maxPercent = 100m;
    private const decimal maxNumeric18Scale6 = 999999999999.999999m;

    private static readonly Dictionary<string, string> allowedIngredientKinds = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Malt"] = "Malt",
        ["Hop"] = "Hop",
        ["Yeast"] = "Yeast",
        ["WaterAddition"] = "WaterAddition",
        ["Adjunct"] = "Adjunct",
        ["FiningOrProcessingAid"] = "FiningOrProcessingAid",
        ["Other"] = "Other",
    };

    private static readonly Dictionary<string, string> allowedExtractBases = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["AsIs"] = "AsIs",
        ["DryBasis"] = "DryBasis",
        ["Unknown"] = "Unknown",
    };

    private static readonly Dictionary<string, string> allowedConcentrationBases = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["MassFraction"] = "MassFraction",
        ["VolumeFraction"] = "VolumeFraction",
        ["Unknown"] = "Unknown",
    };

    private static readonly Dictionary<string, string> allowedGrainStates = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Whole"] = "Whole",
        ["Milled"] = "Milled",
    };

    private static readonly Dictionary<string, string> allowedPackageStates = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        ["Sealed"] = "Sealed",
        ["Open"] = "Open",
        ["Unknown"] = "Unknown",
    };

    private readonly IInventoryPackageWriteRepository repository;
    private readonly IApplicationActorContext actorContext;

    public InventoryPackageCommands(
        IInventoryPackageWriteRepository repository,
        IApplicationActorContext actorContext
    )
    {
        this.repository = repository ?? throw new ArgumentNullException(nameof(repository));
        this.actorContext = actorContext ?? throw new ArgumentNullException(nameof(actorContext));
    }

    public Task<CommandResult<UpdateInventoryPackageResult>> UpdatePackageAsync(
        UpdateInventoryPackageCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<UpdateInventoryPackageResult>.Failure(
                    new CommandError(CommandFailureKind.AuthenticationRequired)
                )
            );
        }

        if (command is null)
        {
            return Task.FromResult(
                UpdateFailure(CommandFailureKind.InvalidRequest, nameof(command))
            );
        }

        if (
            !InventoryCommandValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var trimmedIdempotencyKey
            )
        )
        {
            return Task.FromResult(
                UpdateFailure(
                    CommandFailureKind.InvalidRequest,
                    nameof(UpdateInventoryPackageCommand.IdempotencyKey)
                )
            );
        }

        if (command.PackageId == Guid.Empty)
        {
            return Task.FromResult(
                UpdateFailure(
                    CommandFailureKind.InvalidRequest,
                    nameof(UpdateInventoryPackageCommand.PackageId)
                )
            );
        }

        if (!HasAnySpecifiedPatch(command))
        {
            return Task.FromResult(
                UpdateFailure(CommandFailureKind.InvalidRequest, nameof(command))
            );
        }

        if (
            !TryNormalizeTextPatch(
                command.OriginalName,
                nameof(UpdateInventoryPackageCommand.OriginalName),
                allowClear: false,
                out var originalName,
                out var error
            )
            || !TryNormalizeEnumPatch(
                command.IngredientKind,
                nameof(UpdateInventoryPackageCommand.IngredientKind),
                allowedIngredientKinds,
                allowClear: true,
                out var ingredientKind,
                out error
            )
            || !TryNormalizeTextPatch(
                command.ManufacturerName,
                nameof(UpdateInventoryPackageCommand.ManufacturerName),
                allowClear: true,
                out var manufacturerName,
                out error
            )
            || !TryNormalizeTextPatch(
                command.CountryOfOrigin,
                nameof(UpdateInventoryPackageCommand.CountryOfOrigin),
                allowClear: true,
                out var countryOfOrigin,
                out error
            )
            || !TryNormalizeTextPatch(
                command.Form,
                nameof(UpdateInventoryPackageCommand.Form),
                allowClear: true,
                out var form,
                out error
            )
            || !TryNormalizeCropYear(command.CropYear, out var cropYear, out error)
            || !TryNormalizeNullableDecimal(
                command.AlphaAcidPercent,
                nameof(UpdateInventoryPackageCommand.AlphaAcidPercent),
                strictPositive: false,
                maxPercent,
                out var alphaAcidPercent,
                out error
            )
            || !TryNormalizeNullableDecimal(
                command.ColorEbc,
                nameof(UpdateInventoryPackageCommand.ColorEbc),
                strictPositive: false,
                maxNumeric18Scale6,
                out var colorEbc,
                out error
            )
            || !TryNormalizeNullableDecimal(
                command.ExtractPercent,
                nameof(UpdateInventoryPackageCommand.ExtractPercent),
                strictPositive: false,
                maxPercent,
                out var extractPercent,
                out error
            )
            || !TryNormalizeEnumPatch(
                command.ExtractBasis,
                nameof(UpdateInventoryPackageCommand.ExtractBasis),
                allowedExtractBases,
                allowClear: true,
                out var extractBasis,
                out error
            )
            || !TryNormalizeNullableDecimal(
                command.MoisturePercent,
                nameof(UpdateInventoryPackageCommand.MoisturePercent),
                strictPositive: false,
                maxPercent,
                out var moisturePercent,
                out error
            )
            || !TryNormalizeNullableDecimal(
                command.ConcentrationPercent,
                nameof(UpdateInventoryPackageCommand.ConcentrationPercent),
                strictPositive: false,
                maxPercent,
                out var concentrationPercent,
                out error
            )
            || !TryNormalizeEnumPatch(
                command.ConcentrationBasis,
                nameof(UpdateInventoryPackageCommand.ConcentrationBasis),
                allowedConcentrationBases,
                allowClear: true,
                out var concentrationBasis,
                out error
            )
            || !TryNormalizeNullableDecimal(
                command.DensityGPerMl,
                nameof(UpdateInventoryPackageCommand.DensityGPerMl),
                strictPositive: true,
                maxNumeric18Scale6,
                out var densityGPerMl,
                out error
            )
            || !TryNormalizeEnumPatch(
                command.GrainState,
                nameof(UpdateInventoryPackageCommand.GrainState),
                allowedGrainStates,
                allowClear: true,
                out var grainState,
                out error
            )
            || !TryNormalizeEnumPatch(
                command.PackageState,
                nameof(UpdateInventoryPackageCommand.PackageState),
                allowedPackageStates,
                allowClear: false,
                out var packageState,
                out error
            )
            || !TryNormalizeTextPatch(
                command.StorageLocation,
                nameof(UpdateInventoryPackageCommand.StorageLocation),
                allowClear: true,
                out var storageLocation,
                out error
            )
            || !TryNormalizeTextPatch(
                command.Notes,
                nameof(UpdateInventoryPackageCommand.Notes),
                allowClear: true,
                out var notes,
                out error
            )
        )
        {
            return Task.FromResult(CommandResult<UpdateInventoryPackageResult>.Failure(error!));
        }

        var purchasedOn = NormalizeDatePatch(command.PurchasedOn);
        var openedOn = NormalizeDatePatch(command.OpenedOn);
        var bestBefore = NormalizeDatePatch(command.BestBefore);
        var milledOn = NormalizeDatePatch(command.MilledOn);

        var crossFieldError = ValidateStatelessCrossFieldRules(
            extractPercent,
            extractBasis,
            concentrationPercent,
            concentrationBasis,
            packageState,
            openedOn,
            grainState,
            milledOn
        );
        if (crossFieldError is not null)
        {
            return Task.FromResult(
                CommandResult<UpdateInventoryPackageResult>.Failure(crossFieldError)
            );
        }

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                UpdateFailure(
                    CommandFailureKind.InvalidRequest,
                    nameof(UpdateInventoryPackageCommand.ExpectedConcurrencyVersion)
                )
            );
        }

        var requestHash = InventoryPackageUpdateRequestHash.Compute(
            command.PackageId,
            command.ExpectedConcurrencyVersion,
            originalName,
            ingredientKind,
            manufacturerName,
            countryOfOrigin,
            form,
            cropYear,
            alphaAcidPercent,
            colorEbc,
            extractPercent,
            extractBasis,
            moisturePercent,
            concentrationPercent,
            concentrationBasis,
            densityGPerMl,
            grainState,
            packageState,
            purchasedOn,
            openedOn,
            bestBefore,
            milledOn,
            storageLocation,
            notes
        );

        var prepared = new PreparedInventoryPackageUpdate(
            trimmedIdempotencyKey,
            requestHash,
            command.PackageId,
            command.ExpectedConcurrencyVersion,
            originalName,
            ingredientKind,
            manufacturerName,
            countryOfOrigin,
            form,
            cropYear,
            alphaAcidPercent,
            colorEbc,
            extractPercent,
            extractBasis,
            moisturePercent,
            concentrationPercent,
            concentrationBasis,
            densityGPerMl,
            grainState,
            packageState,
            purchasedOn,
            openedOn,
            bestBefore,
            milledOn,
            storageLocation,
            notes
        );

        return this.repository.UpdatePackageAsync(ownerId, prepared, cancellationToken);
    }

    public Task<CommandResult<ArchiveInventoryPackageResult>> ArchivePackageAsync(
        ArchiveInventoryPackageCommand command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();

        var ownerId = this.actorContext.UserId;
        if (ownerId == Guid.Empty)
        {
            return Task.FromResult(
                CommandResult<ArchiveInventoryPackageResult>.Failure(
                    new CommandError(CommandFailureKind.AuthenticationRequired)
                )
            );
        }

        if (command is null)
        {
            return Task.FromResult(
                ArchiveFailure(CommandFailureKind.InvalidRequest, nameof(command))
            );
        }

        if (
            !InventoryCommandValidation.TryValidateIdempotencyKey(
                command.IdempotencyKey,
                out var trimmedIdempotencyKey
            )
        )
        {
            return Task.FromResult(
                ArchiveFailure(
                    CommandFailureKind.InvalidRequest,
                    nameof(ArchiveInventoryPackageCommand.IdempotencyKey)
                )
            );
        }

        if (command.PackageId == Guid.Empty)
        {
            return Task.FromResult(
                ArchiveFailure(
                    CommandFailureKind.InvalidRequest,
                    nameof(ArchiveInventoryPackageCommand.PackageId)
                )
            );
        }

        if (command.Reason is not null && command.Reason.Contains('\0'))
        {
            return Task.FromResult(
                ArchiveFailure(
                    CommandFailureKind.InvalidRequest,
                    nameof(ArchiveInventoryPackageCommand.Reason)
                )
            );
        }

        var normalizedReason = string.IsNullOrWhiteSpace(command.Reason)
            ? null
            : command.Reason.Trim();

        if (command.ExpectedConcurrencyVersion < 1L)
        {
            return Task.FromResult(
                ArchiveFailure(
                    CommandFailureKind.InvalidRequest,
                    nameof(ArchiveInventoryPackageCommand.ExpectedConcurrencyVersion)
                )
            );
        }

        var requestHash = InventoryPackageArchiveRequestHash.Compute(
            command.PackageId,
            command.ExpectedConcurrencyVersion,
            normalizedReason
        );

        var prepared = new PreparedInventoryPackageArchive(
            trimmedIdempotencyKey,
            requestHash,
            command.PackageId,
            command.ExpectedConcurrencyVersion,
            normalizedReason
        );

        return this.repository.ArchivePackageAsync(ownerId, prepared, cancellationToken);
    }

    private static CommandError? ValidateStatelessCrossFieldRules(
        InventoryFieldPatch<decimal?> extractPercent,
        InventoryFieldPatch<string> extractBasis,
        InventoryFieldPatch<decimal?> concentrationPercent,
        InventoryFieldPatch<string> concentrationBasis,
        InventoryFieldPatch<string> packageState,
        InventoryFieldPatch<DateOnly?> openedOn,
        InventoryFieldPatch<string> grainState,
        InventoryFieldPatch<DateOnly?> milledOn
    )
    {
        if (
            extractPercent.IsSpecified
            && extractPercent.Value is not null
            && extractBasis.IsSpecified
            && extractBasis.Value is null
        )
        {
            return new CommandError(
                CommandFailureKind.InvalidRequest,
                nameof(UpdateInventoryPackageCommand.ExtractBasis)
            );
        }

        if (
            concentrationPercent.IsSpecified
            && concentrationPercent.Value is not null
            && concentrationBasis.IsSpecified
            && concentrationBasis.Value is null
        )
        {
            return new CommandError(
                CommandFailureKind.InvalidRequest,
                nameof(UpdateInventoryPackageCommand.ConcentrationBasis)
            );
        }

        if (
            packageState.IsSpecified
            && packageState.Value is "Sealed" or "Unknown"
            && openedOn.IsSpecified
            && openedOn.Value is not null
        )
        {
            return new CommandError(
                CommandFailureKind.InvalidRequest,
                nameof(UpdateInventoryPackageCommand.OpenedOn)
            );
        }

        if (
            grainState.IsSpecified
            && grainState.Value is "Whole" or null
            && milledOn.IsSpecified
            && milledOn.Value is not null
        )
        {
            return new CommandError(
                CommandFailureKind.InvalidRequest,
                nameof(UpdateInventoryPackageCommand.MilledOn)
            );
        }

        return null;
    }

    private static bool HasAnySpecifiedPatch(UpdateInventoryPackageCommand command) =>
        command.OriginalName.IsSpecified
        || command.IngredientKind.IsSpecified
        || command.ManufacturerName.IsSpecified
        || command.CountryOfOrigin.IsSpecified
        || command.Form.IsSpecified
        || command.CropYear.IsSpecified
        || command.AlphaAcidPercent.IsSpecified
        || command.ColorEbc.IsSpecified
        || command.ExtractPercent.IsSpecified
        || command.ExtractBasis.IsSpecified
        || command.MoisturePercent.IsSpecified
        || command.ConcentrationPercent.IsSpecified
        || command.ConcentrationBasis.IsSpecified
        || command.DensityGPerMl.IsSpecified
        || command.GrainState.IsSpecified
        || command.PackageState.IsSpecified
        || command.PurchasedOn.IsSpecified
        || command.OpenedOn.IsSpecified
        || command.BestBefore.IsSpecified
        || command.MilledOn.IsSpecified
        || command.StorageLocation.IsSpecified
        || command.Notes.IsSpecified;

    private static bool TryNormalizeTextPatch(
        InventoryFieldPatch<string> patch,
        string fieldName,
        bool allowClear,
        out InventoryFieldPatch<string> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = InventoryFieldPatch<string>.Unchanged;
            error = null;
            return true;
        }

        if (patch.Value is null)
        {
            if (allowClear)
            {
                normalized = InventoryFieldPatch<string>.Clear;
                error = null;
                return true;
            }

            normalized = default;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        if (string.IsNullOrWhiteSpace(patch.Value) || patch.Value.Contains('\0'))
        {
            normalized = default;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = InventoryFieldPatch<string>.Set(patch.Value.Trim());
        error = null;
        return true;
    }

    private static bool TryNormalizeEnumPatch(
        InventoryFieldPatch<string> patch,
        string fieldName,
        Dictionary<string, string> allowed,
        bool allowClear,
        out InventoryFieldPatch<string> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = InventoryFieldPatch<string>.Unchanged;
            error = null;
            return true;
        }

        if (patch.Value is null)
        {
            if (allowClear)
            {
                normalized = InventoryFieldPatch<string>.Clear;
                error = null;
                return true;
            }

            normalized = default;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        if (
            string.IsNullOrWhiteSpace(patch.Value)
            || patch.Value.Contains('\0')
            || !allowed.TryGetValue(patch.Value.Trim(), out var canonical)
        )
        {
            normalized = default;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = InventoryFieldPatch<string>.Set(canonical);
        error = null;
        return true;
    }

    private static bool TryNormalizeCropYear(
        InventoryFieldPatch<int?> patch,
        out InventoryFieldPatch<int?> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = InventoryFieldPatch<int?>.Unchanged;
            error = null;
            return true;
        }

        if (patch.Value is null)
        {
            normalized = InventoryFieldPatch<int?>.Clear;
            error = null;
            return true;
        }

        if (patch.Value.Value < minCropYear)
        {
            normalized = default;
            error = new CommandError(
                CommandFailureKind.InvalidRequest,
                nameof(UpdateInventoryPackageCommand.CropYear)
            );
            return false;
        }

        normalized = InventoryFieldPatch<int?>.Set(patch.Value.Value);
        error = null;
        return true;
    }

    private static bool TryNormalizeNullableDecimal(
        InventoryFieldPatch<decimal?> patch,
        string fieldName,
        bool strictPositive,
        decimal maxInclusive,
        out InventoryFieldPatch<decimal?> normalized,
        out CommandError? error
    )
    {
        if (!patch.IsSpecified)
        {
            normalized = InventoryFieldPatch<decimal?>.Unchanged;
            error = null;
            return true;
        }

        if (patch.Value is null)
        {
            normalized = InventoryFieldPatch<decimal?>.Clear;
            error = null;
            return true;
        }

        var raw = patch.Value.Value;
        if ((strictPositive ? raw <= 0m : raw < 0m) || raw > maxInclusive)
        {
            normalized = default;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        var rounded = Math.Round(raw, 6, MidpointRounding.AwayFromZero);
        if ((strictPositive ? rounded <= 0m : rounded < 0m) || rounded > maxInclusive)
        {
            normalized = default;
            error = new CommandError(CommandFailureKind.InvalidRequest, fieldName);
            return false;
        }

        normalized = InventoryFieldPatch<decimal?>.Set(rounded);
        error = null;
        return true;
    }

    private static InventoryFieldPatch<DateOnly?> NormalizeDatePatch(
        InventoryFieldPatch<DateOnly?> patch
    )
    {
        if (!patch.IsSpecified)
        {
            return InventoryFieldPatch<DateOnly?>.Unchanged;
        }

        return patch.Value is null
            ? InventoryFieldPatch<DateOnly?>.Clear
            : InventoryFieldPatch<DateOnly?>.Set(patch.Value);
    }

    private static CommandResult<UpdateInventoryPackageResult> UpdateFailure(
        CommandFailureKind kind,
        string field
    ) => CommandResult<UpdateInventoryPackageResult>.Failure(new CommandError(kind, field));

    private static CommandResult<ArchiveInventoryPackageResult> ArchiveFailure(
        CommandFailureKind kind,
        string field
    ) => CommandResult<ArchiveInventoryPackageResult>.Failure(new CommandError(kind, field));
}
