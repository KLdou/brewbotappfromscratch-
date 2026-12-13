using System.Text;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Inventory;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Inventory.Packages;
using BrewBotApp.Application.Persistence;

namespace BrewBotApp.Application.Tests.Inventory;

public sealed class InventoryPackageCommandsTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid packageId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid otherPackageId = Guid.Parse(
        "cccccccc-cccc-cccc-cccc-cccccccccccc"
    );

    [Fact]
    public void Constructor_null_arguments_throw()
    {
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryPackageCommands(null!, new CommandAccessService(new Actor(ownerId)))
        );
        Assert.Throws<ArgumentNullException>(() =>
            new InventoryPackageCommands(new Repository(), null!)
        );
    }

    [Fact]
    public async Task Cancellation_precedes_authentication_and_validation_for_update_and_archive()
    {
        var repository = new Repository();
        var commands = Create(repository, Guid.Empty);
        using var source = new CancellationTokenSource();
        source.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            commands.UpdatePackageAsync(null!, source.Token)
        );
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            commands.ArchivePackageAsync(null!, source.Token)
        );
        Assert.Empty(repository.UpdateCalls);
        Assert.Empty(repository.ArchiveCalls);
    }

    [Fact]
    public async Task ReadOnly_viewer_returns_permission_denied_before_validation_and_repository()
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId, canMutateDomain: false);

        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await commands.UpdatePackageAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.PermissionDenied),
            (await commands.ArchivePackageAsync(null!)).Error
        );
        Assert.Empty(repository.UpdateCalls);
        Assert.Empty(repository.ArchiveCalls);
    }

    [Fact]
    public async Task Unauthenticated_actor_precedes_validation_and_repository_for_update_and_archive()
    {
        var repository = new Repository();
        var commands = Create(repository, Guid.Empty);

        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await commands.UpdatePackageAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (
                await commands.UpdatePackageAsync(
                    new UpdateInventoryPackageCommand(
                        "",
                        Guid.Empty,
                        0L,
                        OriginalName: InventoryFieldPatch<string>.Clear
                    )
                )
            ).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (await commands.ArchivePackageAsync(null!)).Error
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.AuthenticationRequired),
            (
                await commands.ArchivePackageAsync(
                    new ArchiveInventoryPackageCommand("", Guid.Empty, 0L, "bad\0")
                )
            ).Error
        );
        Assert.Empty(repository.UpdateCalls);
        Assert.Empty(repository.ArchiveCalls);
    }

    [Theory]
    [InlineData("command-null")]
    [InlineData("IdempotencyKey-empty")]
    [InlineData("IdempotencyKey-nul")]
    [InlineData("IdempotencyKey-too-long-ascii")]
    [InlineData("IdempotencyKey-too-long-utf8")]
    [InlineData("PackageId-empty")]
    [InlineData("empty-patch")]
    [InlineData("unassigned-patch-value")]
    [InlineData("OriginalName-clear")]
    [InlineData("OriginalName-whitespace")]
    [InlineData("OriginalName-nul")]
    [InlineData("IngredientKind-whitespace")]
    [InlineData("IngredientKind-nul")]
    [InlineData("IngredientKind-unknown")]
    [InlineData("ManufacturerName-whitespace")]
    [InlineData("ManufacturerName-nul")]
    [InlineData("CountryOfOrigin-whitespace")]
    [InlineData("CountryOfOrigin-nul")]
    [InlineData("Form-whitespace")]
    [InlineData("Form-nul")]
    [InlineData("CropYear-below-1900")]
    [InlineData("AlphaAcidPercent-negative")]
    [InlineData("AlphaAcidPercent-above-100")]
    [InlineData("ColorEbc-negative")]
    [InlineData("ColorEbc-overflow")]
    [InlineData("ExtractPercent-negative")]
    [InlineData("ExtractPercent-above-100")]
    [InlineData("ExtractBasis-whitespace")]
    [InlineData("ExtractBasis-nul")]
    [InlineData("ExtractBasis-unknown")]
    [InlineData("MoisturePercent-negative")]
    [InlineData("MoisturePercent-above-100")]
    [InlineData("ConcentrationPercent-negative")]
    [InlineData("ConcentrationPercent-above-100")]
    [InlineData("ConcentrationBasis-whitespace")]
    [InlineData("ConcentrationBasis-nul")]
    [InlineData("ConcentrationBasis-unknown")]
    [InlineData("DensityGPerMl-zero")]
    [InlineData("DensityGPerMl-negative")]
    [InlineData("DensityGPerMl-underflow")]
    [InlineData("DensityGPerMl-overflow")]
    [InlineData("GrainState-whitespace")]
    [InlineData("GrainState-nul")]
    [InlineData("GrainState-unknown")]
    [InlineData("PackageState-clear")]
    [InlineData("PackageState-whitespace")]
    [InlineData("PackageState-nul")]
    [InlineData("PackageState-unknown")]
    [InlineData("StorageLocation-whitespace")]
    [InlineData("StorageLocation-nul")]
    [InlineData("Notes-whitespace")]
    [InlineData("Notes-nul")]
    [InlineData("Cross-ExtractPercent-with-ExtractBasis-clear")]
    [InlineData("Cross-ConcentrationPercent-with-ConcentrationBasis-clear")]
    [InlineData("Cross-PackageState-Sealed-with-OpenedOn")]
    [InlineData("Cross-PackageState-Unknown-with-OpenedOn")]
    [InlineData("Cross-GrainState-Whole-with-MilledOn")]
    [InlineData("Cross-GrainState-Clear-with-MilledOn")]
    [InlineData("ExpectedConcurrencyVersion-zero")]
    [InlineData("ExpectedConcurrencyVersion-negative")]
    public async Task Update_validation_enforces_exact_precedence_and_field_names(string scenario)
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);

        (UpdateInventoryPackageCommand? command, string expectedField) = scenario switch
        {
            "command-null" => (null, "command"),
            "IdempotencyKey-empty" => (
                new UpdateInventoryPackageCommand("   ", Guid.Empty, 0L),
                "IdempotencyKey"
            ),
            "IdempotencyKey-nul" => (
                new UpdateInventoryPackageCommand("k\01", Guid.Empty, 0L),
                "IdempotencyKey"
            ),
            "IdempotencyKey-too-long-ascii" => (
                new UpdateInventoryPackageCommand(new string('k', 257), Guid.Empty, 0L),
                "IdempotencyKey"
            ),
            "IdempotencyKey-too-long-utf8" => (
                new UpdateInventoryPackageCommand(new string('ж', 129), Guid.Empty, 0L),
                "IdempotencyKey"
            ),
            "PackageId-empty" => (
                new UpdateInventoryPackageCommand("k-1", Guid.Empty, 0L),
                "PackageId"
            ),
            "empty-patch" => (new UpdateInventoryPackageCommand("k-1", packageId, 0L), "command"),
            "unassigned-patch-value" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    Notes: new InventoryFieldPatch<string>(false, "ignored")
                ),
                "command"
            ),
            "OriginalName-clear" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    OriginalName: InventoryFieldPatch<string>.Clear,
                    IngredientKind: InventoryFieldPatch<string>.Set("Bad")
                ),
                "OriginalName"
            ),
            "OriginalName-whitespace" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    OriginalName: InventoryFieldPatch<string>.Set("   ")
                ),
                "OriginalName"
            ),
            "OriginalName-nul" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    OriginalName: InventoryFieldPatch<string>.Set("Malt\0")
                ),
                "OriginalName"
            ),
            "IngredientKind-whitespace" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    IngredientKind: InventoryFieldPatch<string>.Set("   ")
                ),
                "IngredientKind"
            ),
            "IngredientKind-nul" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    IngredientKind: InventoryFieldPatch<string>.Set("Hop\0")
                ),
                "IngredientKind"
            ),
            "IngredientKind-unknown" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    IngredientKind: InventoryFieldPatch<string>.Set("Fruit"),
                    CropYear: InventoryFieldPatch<int?>.Set(1000)
                ),
                "IngredientKind"
            ),
            "ManufacturerName-whitespace" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ManufacturerName: InventoryFieldPatch<string>.Set("   ")
                ),
                "ManufacturerName"
            ),
            "ManufacturerName-nul" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ManufacturerName: InventoryFieldPatch<string>.Set("Weyermann\0")
                ),
                "ManufacturerName"
            ),
            "CountryOfOrigin-whitespace" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    CountryOfOrigin: InventoryFieldPatch<string>.Set("  ")
                ),
                "CountryOfOrigin"
            ),
            "CountryOfOrigin-nul" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    CountryOfOrigin: InventoryFieldPatch<string>.Set("DE\0")
                ),
                "CountryOfOrigin"
            ),
            "Form-whitespace" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    Form: InventoryFieldPatch<string>.Set("\t")
                ),
                "Form"
            ),
            "Form-nul" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    Form: InventoryFieldPatch<string>.Set("Pellet\0")
                ),
                "Form"
            ),
            "CropYear-below-1900" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    CropYear: InventoryFieldPatch<int?>.Set(1899),
                    AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(-5m)
                ),
                "CropYear"
            ),
            "AlphaAcidPercent-negative" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(-0.0000001m)
                ),
                "AlphaAcidPercent"
            ),
            "AlphaAcidPercent-above-100" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(100.0000001m)
                ),
                "AlphaAcidPercent"
            ),
            "ColorEbc-negative" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ColorEbc: InventoryFieldPatch<decimal?>.Set(-0.0000001m)
                ),
                "ColorEbc"
            ),
            "ColorEbc-overflow" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ColorEbc: InventoryFieldPatch<decimal?>.Set(1_000_000_000_000m)
                ),
                "ColorEbc"
            ),
            "ExtractPercent-negative" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ExtractPercent: InventoryFieldPatch<decimal?>.Set(-1m)
                ),
                "ExtractPercent"
            ),
            "ExtractPercent-above-100" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ExtractPercent: InventoryFieldPatch<decimal?>.Set(100.0000005m)
                ),
                "ExtractPercent"
            ),
            "ExtractBasis-whitespace" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ExtractBasis: InventoryFieldPatch<string>.Set(" ")
                ),
                "ExtractBasis"
            ),
            "ExtractBasis-nul" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ExtractBasis: InventoryFieldPatch<string>.Set("AsIs\0")
                ),
                "ExtractBasis"
            ),
            "ExtractBasis-unknown" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ExtractBasis: InventoryFieldPatch<string>.Set("WetBasis")
                ),
                "ExtractBasis"
            ),
            "MoisturePercent-negative" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    MoisturePercent: InventoryFieldPatch<decimal?>.Set(-0.1m)
                ),
                "MoisturePercent"
            ),
            "MoisturePercent-above-100" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    MoisturePercent: InventoryFieldPatch<decimal?>.Set(101m)
                ),
                "MoisturePercent"
            ),
            "ConcentrationPercent-negative" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ConcentrationPercent: InventoryFieldPatch<decimal?>.Set(-0.1m)
                ),
                "ConcentrationPercent"
            ),
            "ConcentrationPercent-above-100" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ConcentrationPercent: InventoryFieldPatch<decimal?>.Set(100.1m)
                ),
                "ConcentrationPercent"
            ),
            "ConcentrationBasis-whitespace" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ConcentrationBasis: InventoryFieldPatch<string>.Set(" ")
                ),
                "ConcentrationBasis"
            ),
            "ConcentrationBasis-nul" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ConcentrationBasis: InventoryFieldPatch<string>.Set("MassFraction\0")
                ),
                "ConcentrationBasis"
            ),
            "ConcentrationBasis-unknown" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ConcentrationBasis: InventoryFieldPatch<string>.Set("Molar")
                ),
                "ConcentrationBasis"
            ),
            "DensityGPerMl-zero" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    DensityGPerMl: InventoryFieldPatch<decimal?>.Set(0m)
                ),
                "DensityGPerMl"
            ),
            "DensityGPerMl-negative" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    DensityGPerMl: InventoryFieldPatch<decimal?>.Set(-1m)
                ),
                "DensityGPerMl"
            ),
            "DensityGPerMl-underflow" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    DensityGPerMl: InventoryFieldPatch<decimal?>.Set(0.0000004m)
                ),
                "DensityGPerMl"
            ),
            "DensityGPerMl-overflow" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    DensityGPerMl: InventoryFieldPatch<decimal?>.Set(decimal.MaxValue)
                ),
                "DensityGPerMl"
            ),
            "GrainState-whitespace" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    GrainState: InventoryFieldPatch<string>.Set(" ")
                ),
                "GrainState"
            ),
            "GrainState-nul" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    GrainState: InventoryFieldPatch<string>.Set("Whole\0")
                ),
                "GrainState"
            ),
            "GrainState-unknown" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    GrainState: InventoryFieldPatch<string>.Set("Crushed")
                ),
                "GrainState"
            ),
            "PackageState-clear" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    PackageState: InventoryFieldPatch<string>.Clear
                ),
                "PackageState"
            ),
            "PackageState-whitespace" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    PackageState: InventoryFieldPatch<string>.Set("  ")
                ),
                "PackageState"
            ),
            "PackageState-nul" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    PackageState: InventoryFieldPatch<string>.Set("Open\0")
                ),
                "PackageState"
            ),
            "PackageState-unknown" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    PackageState: InventoryFieldPatch<string>.Set("Closed")
                ),
                "PackageState"
            ),
            "StorageLocation-whitespace" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    StorageLocation: InventoryFieldPatch<string>.Set("  ")
                ),
                "StorageLocation"
            ),
            "StorageLocation-nul" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    StorageLocation: InventoryFieldPatch<string>.Set("Fridge\0")
                ),
                "StorageLocation"
            ),
            "Notes-whitespace" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    Notes: InventoryFieldPatch<string>.Set(" \t ")
                ),
                "Notes"
            ),
            "Notes-nul" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    Notes: InventoryFieldPatch<string>.Set("Fresh\0")
                ),
                "Notes"
            ),
            "Cross-ExtractPercent-with-ExtractBasis-clear" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                    ExtractBasis: InventoryFieldPatch<string>.Clear
                ),
                "ExtractBasis"
            ),
            "Cross-ConcentrationPercent-with-ConcentrationBasis-clear" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    ConcentrationPercent: InventoryFieldPatch<decimal?>.Set(50m),
                    ConcentrationBasis: InventoryFieldPatch<string>.Clear
                ),
                "ConcentrationBasis"
            ),
            "Cross-PackageState-Sealed-with-OpenedOn" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    PackageState: InventoryFieldPatch<string>.Set("Sealed"),
                    OpenedOn: InventoryFieldPatch<DateOnly?>.Set(new DateOnly(2026, 12, 1))
                ),
                "OpenedOn"
            ),
            "Cross-PackageState-Unknown-with-OpenedOn" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    PackageState: InventoryFieldPatch<string>.Set("unknown"),
                    OpenedOn: InventoryFieldPatch<DateOnly?>.Set(new DateOnly(2026, 12, 1))
                ),
                "OpenedOn"
            ),
            "Cross-GrainState-Whole-with-MilledOn" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    GrainState: InventoryFieldPatch<string>.Set("Whole"),
                    MilledOn: InventoryFieldPatch<DateOnly?>.Set(new DateOnly(2026, 12, 1))
                ),
                "MilledOn"
            ),
            "Cross-GrainState-Clear-with-MilledOn" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    GrainState: InventoryFieldPatch<string>.Clear,
                    MilledOn: InventoryFieldPatch<DateOnly?>.Set(new DateOnly(2026, 12, 1))
                ),
                "MilledOn"
            ),
            "ExpectedConcurrencyVersion-zero" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    0L,
                    Notes: InventoryFieldPatch<string>.Set("Valid note")
                ),
                "ExpectedConcurrencyVersion"
            ),
            "ExpectedConcurrencyVersion-negative" => (
                new UpdateInventoryPackageCommand(
                    "k-1",
                    packageId,
                    -5L,
                    Notes: InventoryFieldPatch<string>.Set("Valid note")
                ),
                "ExpectedConcurrencyVersion"
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await commands.UpdatePackageAsync(command!);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, expectedField),
            result.Error
        );
        Assert.Empty(repository.UpdateCalls);
    }

    [Fact]
    public async Task Update_normalizes_all_valid_fields_rounds_decimals_and_allows_nullable_clears()
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);
        var exact256BytesKey = new string('а', 128);
        Assert.Equal(256, Encoding.UTF8.GetByteCount(exact256BytesKey));

        var setResult = await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                $"  {exact256BytesKey}  ",
                packageId,
                3L,
                OriginalName: InventoryFieldPatch<string>.Set("  Weyermann  Pilsner  "),
                IngredientKind: InventoryFieldPatch<string>.Set(" finingorprocessingaid "),
                ManufacturerName: InventoryFieldPatch<string>.Set("  Weyermann  "),
                CountryOfOrigin: InventoryFieldPatch<string>.Set("  DE  "),
                Form: InventoryFieldPatch<string>.Set("  Whole Grain  "),
                CropYear: InventoryFieldPatch<int?>.Set(1900),
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(6.1234565m),
                ColorEbc: InventoryFieldPatch<decimal?>.Set(999_999_999_999.999999m),
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(99.9999999m),
                ExtractBasis: InventoryFieldPatch<string>.Set(" drybasis "),
                MoisturePercent: InventoryFieldPatch<decimal?>.Set(0.0000004m),
                ConcentrationPercent: InventoryFieldPatch<decimal?>.Set(50.5m),
                ConcentrationBasis: InventoryFieldPatch<string>.Set(" volumefraction "),
                DensityGPerMl: InventoryFieldPatch<decimal?>.Set(0.0000005m),
                GrainState: InventoryFieldPatch<string>.Set(" milled "),
                PackageState: InventoryFieldPatch<string>.Set(" open "),
                PurchasedOn: InventoryFieldPatch<DateOnly?>.Set(new DateOnly(2026, 11, 1)),
                OpenedOn: InventoryFieldPatch<DateOnly?>.Set(new DateOnly(2026, 12, 1)),
                BestBefore: InventoryFieldPatch<DateOnly?>.Set(new DateOnly(2027, 11, 1)),
                MilledOn: InventoryFieldPatch<DateOnly?>.Set(new DateOnly(2026, 12, 2)),
                StorageLocation: InventoryFieldPatch<string>.Set("  Cold   Room #1 "),
                Notes: InventoryFieldPatch<string>.Set("  Keep sealed!  ")
            )
        );

        Assert.True(setResult.IsSuccess, $"Unexpected error: {setResult.Error}");
        var clearResult = await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-clear",
                packageId,
                1L,
                IngredientKind: InventoryFieldPatch<string>.Clear,
                ManufacturerName: InventoryFieldPatch<string>.Clear,
                CountryOfOrigin: InventoryFieldPatch<string>.Clear,
                Form: InventoryFieldPatch<string>.Clear,
                CropYear: InventoryFieldPatch<int?>.Clear,
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Clear,
                ColorEbc: InventoryFieldPatch<decimal?>.Clear,
                ExtractPercent: InventoryFieldPatch<decimal?>.Clear,
                ExtractBasis: InventoryFieldPatch<string>.Clear,
                MoisturePercent: InventoryFieldPatch<decimal?>.Clear,
                ConcentrationPercent: InventoryFieldPatch<decimal?>.Clear,
                ConcentrationBasis: InventoryFieldPatch<string>.Clear,
                DensityGPerMl: InventoryFieldPatch<decimal?>.Clear,
                GrainState: InventoryFieldPatch<string>.Clear,
                PurchasedOn: InventoryFieldPatch<DateOnly?>.Clear,
                OpenedOn: InventoryFieldPatch<DateOnly?>.Clear,
                BestBefore: InventoryFieldPatch<DateOnly?>.Clear,
                MilledOn: InventoryFieldPatch<DateOnly?>.Clear,
                StorageLocation: InventoryFieldPatch<string>.Clear,
                Notes: InventoryFieldPatch<string>.Clear
            )
        );

        Assert.True(clearResult.IsSuccess, $"Unexpected error: {clearResult.Error}");
        Assert.Equal(2, repository.UpdateCalls.Count);

        var p0 = repository.UpdateCalls[0].Update;
        Assert.Equal(exact256BytesKey, p0.IdempotencyKey);
        Assert.Equal("Weyermann  Pilsner", p0.OriginalName.Value);
        Assert.Equal("FiningOrProcessingAid", p0.IngredientKind.Value);
        Assert.Equal("Weyermann", p0.ManufacturerName.Value);
        Assert.Equal("DE", p0.CountryOfOrigin.Value);
        Assert.Equal("Whole Grain", p0.Form.Value);
        Assert.Equal(1900, p0.CropYear.Value);
        Assert.Equal(6.123457m, p0.AlphaAcidPercent.Value);
        Assert.Equal(999_999_999_999.999999m, p0.ColorEbc.Value);
        Assert.Equal(100m, p0.ExtractPercent.Value);
        Assert.Equal("DryBasis", p0.ExtractBasis.Value);
        Assert.Equal(0m, p0.MoisturePercent.Value);
        Assert.Equal(50.5m, p0.ConcentrationPercent.Value);
        Assert.Equal("VolumeFraction", p0.ConcentrationBasis.Value);
        Assert.Equal(0.000001m, p0.DensityGPerMl.Value);
        Assert.Equal("Milled", p0.GrainState.Value);
        Assert.Equal("Open", p0.PackageState.Value);
        Assert.Equal(new DateOnly(2026, 11, 1), p0.PurchasedOn.Value);
        Assert.Equal(new DateOnly(2026, 12, 1), p0.OpenedOn.Value);
        Assert.Equal(new DateOnly(2027, 11, 1), p0.BestBefore.Value);
        Assert.Equal(new DateOnly(2026, 12, 2), p0.MilledOn.Value);
        Assert.Equal("Cold   Room #1", p0.StorageLocation.Value);
        Assert.Equal("Keep sealed!", p0.Notes.Value);

        var p1 = repository.UpdateCalls[1].Update;
        Assert.False(p1.OriginalName.IsSpecified);
        Assert.False(p1.PackageState.IsSpecified);
        Assert.True(p1.IngredientKind.IsSpecified);
        Assert.Null(p1.IngredientKind.Value);
        Assert.True(p1.CropYear.IsSpecified);
        Assert.Null(p1.CropYear.Value);
        Assert.True(p1.AlphaAcidPercent.IsSpecified);
        Assert.Null(p1.AlphaAcidPercent.Value);
        Assert.True(p1.PurchasedOn.IsSpecified);
        Assert.Null(p1.PurchasedOn.Value);
        Assert.True(p1.Notes.IsSpecified);
        Assert.Null(p1.Notes.Value);
    }

    [Fact]
    public async Task Update_request_hash_is_deterministic_across_equivalents_and_sensitive_to_every_patch_state()
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);

        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-base",
                packageId,
                1L,
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(6.2m),
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                ExtractBasis: InventoryFieldPatch<string>.Set("DryBasis"),
                Notes: InventoryFieldPatch<string>.Unchanged
            )
        );
        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "  key-base-equiv  ",
                packageId,
                1L,
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(6.2000000m),
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80.00m),
                ExtractBasis: InventoryFieldPatch<string>.Set("  drybasis  "),
                Notes: new InventoryFieldPatch<string>(false, "ignored")
            )
        );

        // Distinct hashes for core fields and Clear vs Unchanged vs Set
        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-pkg",
                otherPackageId,
                1L,
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(6.2m),
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                ExtractBasis: InventoryFieldPatch<string>.Set("DryBasis")
            )
        );
        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-ver",
                packageId,
                2L,
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(6.2m),
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                ExtractBasis: InventoryFieldPatch<string>.Set("DryBasis")
            )
        );
        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-notes-clear",
                packageId,
                1L,
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(6.2m),
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                ExtractBasis: InventoryFieldPatch<string>.Set("DryBasis"),
                Notes: InventoryFieldPatch<string>.Clear
            )
        );
        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-notes-set",
                packageId,
                1L,
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(6.2m),
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                ExtractBasis: InventoryFieldPatch<string>.Set("DryBasis"),
                Notes: InventoryFieldPatch<string>.Set("Note")
            )
        );
        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-aa-clear",
                packageId,
                1L,
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Clear,
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                ExtractBasis: InventoryFieldPatch<string>.Set("DryBasis")
            )
        );
        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-aa-unchanged",
                packageId,
                1L,
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Unchanged,
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                ExtractBasis: InventoryFieldPatch<string>.Set("DryBasis")
            )
        );
        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-basis-asis",
                packageId,
                1L,
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(6.2m),
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                ExtractBasis: InventoryFieldPatch<string>.Set("AsIs")
            )
        );
        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-milled-on",
                packageId,
                1L,
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(6.2m),
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                ExtractBasis: InventoryFieldPatch<string>.Set("DryBasis"),
                MilledOn: InventoryFieldPatch<DateOnly?>.Set(new DateOnly(2026, 12, 3))
            )
        );
        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-name-a",
                packageId,
                1L,
                OriginalName: InventoryFieldPatch<string>.Set("Name A"),
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(6.2m),
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                ExtractBasis: InventoryFieldPatch<string>.Set("DryBasis")
            )
        );
        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-name-b",
                packageId,
                1L,
                OriginalName: InventoryFieldPatch<string>.Set("Name B"),
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(6.2m),
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                ExtractBasis: InventoryFieldPatch<string>.Set("DryBasis")
            )
        );
        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-purchased-clear",
                packageId,
                1L,
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(6.2m),
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                ExtractBasis: InventoryFieldPatch<string>.Set("DryBasis"),
                PurchasedOn: InventoryFieldPatch<DateOnly?>.Clear
            )
        );
        await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "key-purchased-set",
                packageId,
                1L,
                AlphaAcidPercent: InventoryFieldPatch<decimal?>.Set(6.2m),
                ExtractPercent: InventoryFieldPatch<decimal?>.Set(80m),
                ExtractBasis: InventoryFieldPatch<string>.Set("DryBasis"),
                PurchasedOn: InventoryFieldPatch<DateOnly?>.Set(new DateOnly(2026, 12, 1))
            )
        );

        Assert.Equal(14, repository.UpdateCalls.Count);
        var h0 = repository.UpdateCalls[0].Update.RequestHash;
        var h1 = repository.UpdateCalls[1].Update.RequestHash;

        Assert.Matches("^[0-9a-f]{64}$", h0);
        Assert.Equal(h0, h1);
        for (var i = 2; i < repository.UpdateCalls.Count; i++)
        {
            Assert.NotEqual(h0, repository.UpdateCalls[i].Update.RequestHash);
        }

        Assert.NotEqual(
            repository.UpdateCalls[10].Update.RequestHash,
            repository.UpdateCalls[11].Update.RequestHash
        );
        Assert.NotEqual(
            repository.UpdateCalls[12].Update.RequestHash,
            repository.UpdateCalls[13].Update.RequestHash
        );
    }

    [Theory]
    [InlineData("command-null")]
    [InlineData("IdempotencyKey-empty")]
    [InlineData("IdempotencyKey-nul")]
    [InlineData("IdempotencyKey-too-long-ascii")]
    [InlineData("IdempotencyKey-too-long-utf8")]
    [InlineData("PackageId-empty")]
    [InlineData("Reason-nul")]
    [InlineData("Reason-whitespace-nul")]
    [InlineData("ExpectedConcurrencyVersion-zero")]
    [InlineData("ExpectedConcurrencyVersion-negative")]
    public async Task Archive_validation_enforces_exact_precedence_and_field_names(string scenario)
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);

        (ArchiveInventoryPackageCommand? command, string expectedField) = scenario switch
        {
            "command-null" => (null, "command"),
            "IdempotencyKey-empty" => (
                new ArchiveInventoryPackageCommand("   ", Guid.Empty, 0L, "bad\0"),
                "IdempotencyKey"
            ),
            "IdempotencyKey-nul" => (
                new ArchiveInventoryPackageCommand("key\0", Guid.Empty, 0L, "bad\0"),
                "IdempotencyKey"
            ),
            "IdempotencyKey-too-long-ascii" => (
                new ArchiveInventoryPackageCommand(new string('k', 257), Guid.Empty, 0L, "bad\0"),
                "IdempotencyKey"
            ),
            "IdempotencyKey-too-long-utf8" => (
                new ArchiveInventoryPackageCommand(new string('ж', 129), Guid.Empty, 0L, "bad\0"),
                "IdempotencyKey"
            ),
            "PackageId-empty" => (
                new ArchiveInventoryPackageCommand("k-1", Guid.Empty, 0L, "bad\0"),
                "PackageId"
            ),
            "Reason-nul" => (
                new ArchiveInventoryPackageCommand("k-1", packageId, 0L, "Empty\0bag"),
                "Reason"
            ),
            "Reason-whitespace-nul" => (
                new ArchiveInventoryPackageCommand("k-1", packageId, 0L, " \0 "),
                "Reason"
            ),
            "ExpectedConcurrencyVersion-zero" => (
                new ArchiveInventoryPackageCommand("k-1", packageId, 0L, "Empty bag"),
                "ExpectedConcurrencyVersion"
            ),
            "ExpectedConcurrencyVersion-negative" => (
                new ArchiveInventoryPackageCommand("k-1", packageId, -1L, null),
                "ExpectedConcurrencyVersion"
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await commands.ArchivePackageAsync(command!);

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidRequest, expectedField),
            result.Error
        );
        Assert.Empty(repository.ArchiveCalls);
    }

    [Fact]
    public async Task Archive_normalizes_reason_and_computes_deterministic_hash()
    {
        var repository = new Repository();
        var commands = Create(repository, ownerId);
        var exact256BytesKey = new string('а', 128);

        Assert.True(
            (
                await commands.ArchivePackageAsync(
                    new ArchiveInventoryPackageCommand($" {exact256BytesKey} ", packageId, 1L, null)
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await commands.ArchivePackageAsync(
                    new ArchiveInventoryPackageCommand("k-ws", packageId, 1L, "   ")
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await commands.ArchivePackageAsync(
                    new ArchiveInventoryPackageCommand(
                        "k-text",
                        packageId,
                        1L,
                        "  Finished   last brew  "
                    )
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await commands.ArchivePackageAsync(
                    new ArchiveInventoryPackageCommand(
                        "k-text-2",
                        packageId,
                        1L,
                        "Finished   last brew"
                    )
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await commands.ArchivePackageAsync(
                    new ArchiveInventoryPackageCommand("k-pkg", otherPackageId, 1L, null)
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await commands.ArchivePackageAsync(
                    new ArchiveInventoryPackageCommand("k-ver", packageId, 2L, null)
                )
            ).IsSuccess
        );

        Assert.Equal(6, repository.ArchiveCalls.Count);
        Assert.Equal(exact256BytesKey, repository.ArchiveCalls[0].Archive.IdempotencyKey);
        Assert.Null(repository.ArchiveCalls[0].Archive.Reason);
        Assert.Null(repository.ArchiveCalls[1].Archive.Reason);
        Assert.Equal("Finished   last brew", repository.ArchiveCalls[2].Archive.Reason);

        var hNull = repository.ArchiveCalls[0].Archive.RequestHash;
        var hWs = repository.ArchiveCalls[1].Archive.RequestHash;
        var hText1 = repository.ArchiveCalls[2].Archive.RequestHash;
        var hText2 = repository.ArchiveCalls[3].Archive.RequestHash;
        var hPkg = repository.ArchiveCalls[4].Archive.RequestHash;
        var hVer = repository.ArchiveCalls[5].Archive.RequestHash;

        Assert.Matches("^[0-9a-f]{64}$", hNull);
        Assert.Equal(hNull, hWs);
        Assert.Equal(hText1, hText2);
        Assert.NotEqual(hNull, hText1);
        Assert.NotEqual(hNull, hPkg);
        Assert.NotEqual(hNull, hVer);
    }

    [Fact]
    public async Task Valid_commands_forward_owner_token_results_errors_and_exceptions()
    {
        var now = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var updateSuccess = CommandResult<UpdateInventoryPackageResult>.Success(
            new UpdateInventoryPackageResult(
                Guid.NewGuid(),
                new InventoryPackageDetails(
                    new InventoryPackageSummary(
                        packageId,
                        new IngredientIdentity("Hop", null),
                        null,
                        "Cascade",
                        100m,
                        "g",
                        "Open",
                        6.2m,
                        new DateOnly(2026, 12, 5),
                        null,
                        now.AddDays(-1),
                        null,
                        2L
                    ),
                    100m,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    "Fresh",
                    now
                ),
                now,
                false
            )
        );
        var archiveSuccess = CommandResult<ArchiveInventoryPackageResult>.Success(
            new ArchiveInventoryPackageResult(Guid.NewGuid(), packageId, now, 2L, now, false)
        );

        var repository = new Repository
        {
            UpdateResult = updateSuccess,
            ArchiveResult = archiveSuccess,
        };
        var commands = Create(repository, ownerId);
        using var source = new CancellationTokenSource();

        var actualUpdate = await commands.UpdatePackageAsync(
            new UpdateInventoryPackageCommand(
                "u-1",
                packageId,
                1L,
                Notes: InventoryFieldPatch<string>.Set("Fresh")
            ),
            source.Token
        );
        var actualArchive = await commands.ArchivePackageAsync(
            new ArchiveInventoryPackageCommand("a-1", packageId, 1L, "Done"),
            source.Token
        );

        Assert.Same(updateSuccess, actualUpdate);
        Assert.Same(archiveSuccess, actualArchive);
        Assert.Equal(ownerId, Assert.Single(repository.UpdateCalls).OwnerId);
        Assert.Equal(source.Token, Assert.Single(repository.UpdateCalls).Token);
        Assert.Equal(ownerId, Assert.Single(repository.ArchiveCalls).OwnerId);
        Assert.Equal(source.Token, Assert.Single(repository.ArchiveCalls).Token);

        foreach (
            var error in new[]
            {
                new CommandError(CommandFailureKind.NotFound, "PackageId"),
                new CommandError(CommandFailureKind.Conflict, "PackageId"),
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion"),
                new CommandError(CommandFailureKind.InvalidRequest, "ExtractBasis"),
                new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
                new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            }
        )
        {
            var expectedUpd = CommandResult<UpdateInventoryPackageResult>.Failure(error);
            var actualUpdErr = await Create(new Repository { UpdateResult = expectedUpd }, ownerId)
                .UpdatePackageAsync(
                    new UpdateInventoryPackageCommand(
                        "u-err",
                        packageId,
                        1L,
                        Notes: InventoryFieldPatch<string>.Set("x")
                    )
                );
            Assert.Same(expectedUpd, actualUpdErr);

            var expectedArch = CommandResult<ArchiveInventoryPackageResult>.Failure(error);
            var actualArchErr = await Create(
                    new Repository { ArchiveResult = expectedArch },
                    ownerId
                )
                .ArchivePackageAsync(new ArchiveInventoryPackageCommand("a-err", packageId, 1L));
            Assert.Same(expectedArch, actualArchErr);
        }

        var throwingRepo = new Repository
        {
            ExceptionToThrow = new CommitOutcomeUnknownException(new IOException("drop")),
        };
        await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            Create(throwingRepo, ownerId)
                .UpdatePackageAsync(
                    new UpdateInventoryPackageCommand(
                        "u-unk",
                        packageId,
                        1L,
                        Notes: InventoryFieldPatch<string>.Set("x")
                    )
                )
        );
        await Assert.ThrowsAsync<CommitOutcomeUnknownException>(() =>
            Create(throwingRepo, ownerId)
                .ArchivePackageAsync(new ArchiveInventoryPackageCommand("a-unk", packageId, 1L))
        );
    }

    private static InventoryPackageCommands Create(
        Repository repository,
        Guid userId,
        bool canMutateDomain = true
    ) => new(repository, new CommandAccessService(new Actor(userId, canMutateDomain)));

    private sealed class Actor(Guid userId, bool canMutateDomain = true) : IApplicationActorContext
    {
        public Guid UserId => userId;

        public bool CanMutateDomain => canMutateDomain;
    }

    private sealed class Repository : IInventoryPackageWriteRepository
    {
        public List<(
            Guid OwnerId,
            PreparedInventoryPackageUpdate Update,
            CancellationToken Token
        )> UpdateCalls { get; } = [];

        public List<(
            Guid OwnerId,
            PreparedInventoryPackageArchive Archive,
            CancellationToken Token
        )> ArchiveCalls { get; } = [];

        public CommandResult<UpdateInventoryPackageResult> UpdateResult { get; init; } =
            CommandResult<UpdateInventoryPackageResult>.Success(
                new UpdateInventoryPackageResult(
                    Guid.NewGuid(),
                    new InventoryPackageDetails(
                        new InventoryPackageSummary(
                            packageId,
                            new IngredientIdentity("Hop", null),
                            null,
                            "Cascade",
                            100m,
                            "g",
                            "Open",
                            null,
                            null,
                            null,
                            new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero),
                            null,
                            2L
                        ),
                        100m,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        null,
                        new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero)
                    ),
                    new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero),
                    false
                )
            );

        public CommandResult<ArchiveInventoryPackageResult> ArchiveResult { get; init; } =
            CommandResult<ArchiveInventoryPackageResult>.Success(
                new ArchiveInventoryPackageResult(
                    Guid.NewGuid(),
                    packageId,
                    new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero),
                    2L,
                    new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero),
                    false
                )
            );

        public Exception? ExceptionToThrow { get; init; }

        public Task<CommandResult<UpdateInventoryPackageResult>> UpdatePackageAsync(
            Guid ownerId,
            PreparedInventoryPackageUpdate update,
            CancellationToken cancellationToken = default
        )
        {
            this.UpdateCalls.Add((ownerId, update, cancellationToken));
            if (this.ExceptionToThrow is not null)
            {
                throw this.ExceptionToThrow;
            }

            return Task.FromResult(this.UpdateResult);
        }

        public Task<CommandResult<ArchiveInventoryPackageResult>> ArchivePackageAsync(
            Guid ownerId,
            PreparedInventoryPackageArchive archive,
            CancellationToken cancellationToken = default
        )
        {
            this.ArchiveCalls.Add((ownerId, archive, cancellationToken));
            if (this.ExceptionToThrow is not null)
            {
                throw this.ExceptionToThrow;
            }

            return Task.FromResult(this.ArchiveResult);
        }
    }
}
