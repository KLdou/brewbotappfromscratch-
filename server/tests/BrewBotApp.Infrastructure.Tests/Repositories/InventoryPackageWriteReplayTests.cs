using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Inventory.Models.Results;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class InventoryPackageWriteReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaab");
    private static readonly Guid packageId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid otherPackageId = Guid.Parse(
        "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbc"
    );
    private static readonly Guid canonicalId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
    private static readonly string validRequestHash = new('a', 64);

    [Fact]
    public async Task Update_applies_patches_preserves_unpatched_and_stock_fields_and_writes_audit()
    {
        var createdAt = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var clockNow = new DateTimeOffset(
            2026,
            12,
            6,
            10,
            15,
            30,
            123,
            TimeSpan.FromHours(3)
        ).AddTicks(4567);
        var expectedCommittedAt = new DateTimeOffset(
            clockNow.ToUniversalTime().UtcTicks - (clockNow.ToUniversalTime().UtcTicks % 10L),
            TimeSpan.Zero
        );

        var row = CreatePackageRow(
            packageId,
            ownerId,
            canonicalId: canonicalId,
            originalName: "Old Pilsner",
            ingredientKind: "Malt",
            manufacturerName: "Weyermann",
            countryOfOrigin: "DE",
            form: "Whole",
            cropYear: 2024,
            colorEbc: 3.5m,
            extractPercent: 80m,
            extractBasis: "DryBasis",
            moisturePercent: 4.1m,
            packageState: "Sealed",
            storageLocation: "Bin 1",
            notes: "Old note",
            createdAt: createdAt
        );
        var canonical = new CanonicalIngredientRow
        {
            Id = canonicalId,
            CanonicalKey = "malt.pilsner",
            Kind = "Malt",
            Name = "Pilsner Malt",
            Aliases = [],
            IsActive = true,
            DefaultStockMode = "Tracked",
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            ConcurrencyVersion = 1L,
        };

        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([row]);
        uow.RegisterTable([canonical]);
        var repository = CreateRepository(uow, clockNow);

        var prepared = CreatePreparedUpdate(
            packageId: packageId,
            expectedConcurrencyVersion: 1L,
            originalName: InventoryFieldPatch<string>.Set("Weyermann Pilsner"),
            manufacturerName: InventoryFieldPatch<string>.Clear,
            cropYear: InventoryFieldPatch<int?>.Set(2025),
            colorEbc: InventoryFieldPatch<decimal?>.Set(4.0m),
            storageLocation: InventoryFieldPatch<string>.Set("Shelf B"),
            notes: InventoryFieldPatch<string>.Clear
        );

        var result = await repository.UpdatePackageAsync(ownerId, prepared);

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var val = result.Value!;
        Assert.False(val.WasReplayed);
        Assert.Equal(expectedCommittedAt, val.CommittedAt);
        Assert.Equal(packageId, val.Package.Package.Id);
        Assert.Equal(canonicalId, val.Package.Package.Ingredient.CanonicalIngredientId);
        Assert.Equal("Malt", val.Package.Package.Ingredient.IngredientKind);
        Assert.Equal("Pilsner Malt", val.Package.Package.CanonicalName);
        Assert.Equal("Weyermann Pilsner", val.Package.Package.OriginalName);
        Assert.Equal(1000m, val.Package.InitialAmount);
        Assert.Equal(500m, val.Package.Package.CurrentAmount);
        Assert.Equal("g", val.Package.Package.Unit);
        Assert.Equal(2L, val.Package.Package.ConcurrencyVersion);
        Assert.Null(val.Package.ManufacturerName);
        Assert.Equal("DE", val.Package.CountryOfOrigin);
        Assert.Equal("Whole", val.Package.Form);
        Assert.Equal(2025, val.Package.CropYear);
        Assert.Equal(4.0m, val.Package.ColorEbc);
        Assert.Equal(80m, val.Package.ExtractPercent);
        Assert.Equal("DryBasis", val.Package.ExtractBasis);
        Assert.Equal(4.1m, val.Package.MoisturePercent);
        Assert.Equal("Shelf B", val.Package.StorageLocation);
        Assert.Null(val.Package.Notes);
        Assert.Equal(expectedCommittedAt, val.Package.UpdatedAt);

        Assert.Equal(1, uow.SaveChangesCallCount);
        var op = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        Assert.Equal("UpdateInventoryPackage", op.Kind);
        Assert.Equal("Committed", op.Status);
        var audit = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        Assert.Equal("InventoryItem", audit.EntityKind);
        Assert.Equal("InventoryPackageUpdated", audit.Action);
        Assert.NotNull(audit.Details);
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        Assert.True(
            InventoryPackageUpdateAuditSnapshot.TryParse(
                auditDoc,
                packageId,
                2L,
                out var parsedAudit
            )
        );
        Assert.Equal(val.Package, parsedAudit);
    }

    [Fact]
    public async Task Update_unrelated_fields_succeeds_on_legacy_row_with_milled_on_and_null_grain_state()
    {
        var now = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var row = CreatePackageRow(
            packageId,
            ownerId,
            grainState: null,
            milledOn: new DateOnly(2026, 11, 15),
            notes: "Old note",
            createdAt: now.AddDays(-2)
        );
        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([row]);
        var repository = CreateRepository(uow, now);

        var prepared = CreatePreparedUpdate(
            storageLocation: InventoryFieldPatch<string>.Set("Rack C"),
            notes: InventoryFieldPatch<string>.Set("Updated unrelated fields")
        );
        var result = await repository.UpdatePackageAsync(ownerId, prepared);

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Null(result.Value!.Package.GrainState);
        Assert.Equal(new DateOnly(2026, 11, 15), result.Value.Package.MilledOn);
        Assert.Equal("Rack C", result.Value.Package.StorageLocation);
        Assert.Equal("Updated unrelated fields", result.Value.Package.Notes);

        var op = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        var audit = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        var replayAuditRow = new DomainAuditRow
        {
            Id = audit.Id,
            UserId = audit.UserId,
            OperationId = audit.OperationId,
            EntityKind = audit.EntityKind,
            EntityId = audit.EntityId,
            Action = audit.Action,
            Details = auditDoc,
            CreatedAt = audit.CreatedAt,
        };
        var replayUow = new RepositoryTestUnitOfWork();
        replayUow.RegisterTable([op]);
        replayUow.RegisterTable([replayAuditRow]);
        var replayRepo = CreateRepository(replayUow, now.AddMinutes(1));

        var replayResult = await replayRepo.UpdatePackageAsync(ownerId, prepared);
        Assert.True(replayResult.IsSuccess, $"Unexpected replay error: {replayResult.Error}");
        Assert.True(replayResult.Value!.WasReplayed);
        Assert.Equal(0, replayUow.SaveChangesCallCount);
        Assert.Equal(0, replayUow.CommitCallCount);
        Assert.Equal(1, replayUow.RollbackCleanCallCount);
        Assert.Null(replayResult.Value.Package.GrainState);
        Assert.Equal(new DateOnly(2026, 11, 15), replayResult.Value.Package.MilledOn);
    }

    [Fact]
    public async Task Update_noop_patch_on_tracked_db_context_marks_updated_at_modified_advances_version_and_prevents_clock_drift()
    {
        var committedAt = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var driftedContextClock = committedAt.AddMinutes(5);
        var row = CreatePackageRow(
            packageId,
            ownerId,
            notes: "Same note",
            concurrencyVersion: 1L,
            createdAt: committedAt
        );

        var interceptor = new TrackedSaveAssertionInterceptor();
        var dbOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor(), interceptor)
            .Options;
        await using var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(dbOptions, new FixedTimeProvider(driftedContextClock))
        );
        dbContext.Attach(row);
        Assert.Equal(EntityState.Unchanged, dbContext.Entry(row).State);

        var uow = new TrackedContextUnitOfWork(dbContext, [row]);
        var repository = new InventoryPackageWriteRepository(
            uow,
            dbContext,
            new FixedTimeProvider(committedAt)
        );

        var result = await repository.UpdatePackageAsync(
            ownerId,
            CreatePreparedUpdate(
                expectedConcurrencyVersion: 1L,
                notes: InventoryFieldPatch<string>.Set("Same note")
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Equal(1, interceptor.SavingChangesCalls);
        Assert.Equal(EntityState.Modified, interceptor.ObservedState);
        Assert.True(interceptor.ObservedUpdatedAtModified);
        Assert.Equal(2L, row.ConcurrencyVersion);
        Assert.Equal(committedAt, row.UpdatedAt);
        Assert.Equal(2L, result.Value!.Package.Package.ConcurrencyVersion);
        Assert.Equal(committedAt, result.Value.Package.UpdatedAt);
        Assert.Equal(committedAt, result.Value.CommittedAt);
    }

    [Fact]
    public async Task Update_promotes_and_clears_open_and_milling_states_across_transitions()
    {
        var now = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var row = CreatePackageRow(
            packageId,
            ownerId,
            packageState: "Sealed",
            openedOn: null,
            grainState: "Whole",
            milledOn: null,
            createdAt: now
        );
        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([row]);
        var repository = CreateRepository(uow, now);

        // 1. Setting OpenedOn promotes Sealed -> Open; setting MilledOn promotes Whole -> Milled
        var openDate = new DateOnly(2026, 12, 5);
        var millDate = new DateOnly(2026, 12, 6);
        var step1 = await repository.UpdatePackageAsync(
            ownerId,
            CreatePreparedUpdate(
                openedOn: InventoryFieldPatch<DateOnly?>.Set(openDate),
                milledOn: InventoryFieldPatch<DateOnly?>.Set(millDate)
            )
        );
        Assert.True(step1.IsSuccess, $"Unexpected error: {step1.Error}");
        Assert.Equal("Open", step1.Value!.Package.Package.PackageState);
        Assert.Equal(openDate, step1.Value.Package.Package.OpenedOn);
        Assert.Equal("Milled", step1.Value.Package.GrainState);
        Assert.Equal(millDate, step1.Value.Package.MilledOn);
        Assert.Equal("Open", row.PackageState);
        Assert.Equal("Milled", row.GrainState);

        // Simulate EF ConcurrencyVersion advance
        row.ConcurrencyVersion = 2L;

        // 2. Setting PackageState = Sealed auto-clears OpenedOn; setting GrainState = Whole auto-clears MilledOn
        var uow2 = new RepositoryTestUnitOfWork();
        uow2.RegisterTable([row]);
        var repo2 = CreateRepository(uow2, now);
        var step2 = await repo2.UpdatePackageAsync(
            ownerId,
            CreatePreparedUpdate(
                expectedConcurrencyVersion: 2L,
                packageState: InventoryFieldPatch<string>.Set("Sealed"),
                grainState: InventoryFieldPatch<string>.Set("Whole")
            )
        );
        Assert.True(step2.IsSuccess, $"Unexpected error: {step2.Error}");
        Assert.Equal("Sealed", step2.Value!.Package.Package.PackageState);
        Assert.Null(step2.Value.Package.Package.OpenedOn);
        Assert.Equal("Whole", step2.Value.Package.GrainState);
        Assert.Null(step2.Value.Package.MilledOn);

        // 3. Clearing GrainState when MilledOn was set also auto-clears MilledOn; PackageState = Unknown auto-clears OpenedOn
        row.PackageState = "Open";
        row.OpenedOn = openDate;
        row.GrainState = "Milled";
        row.MilledOn = millDate;
        row.ConcurrencyVersion = 3L;
        var uow3 = new RepositoryTestUnitOfWork();
        uow3.RegisterTable([row]);
        var repo3 = CreateRepository(uow3, now);
        var step3 = await repo3.UpdatePackageAsync(
            ownerId,
            CreatePreparedUpdate(
                expectedConcurrencyVersion: 3L,
                packageState: InventoryFieldPatch<string>.Set("Unknown"),
                grainState: InventoryFieldPatch<string>.Clear
            )
        );
        Assert.True(step3.IsSuccess, $"Unexpected error: {step3.Error}");
        Assert.Equal("Unknown", step3.Value!.Package.Package.PackageState);
        Assert.Null(step3.Value.Package.Package.OpenedOn);
        Assert.Null(step3.Value.Package.GrainState);
        Assert.Null(step3.Value.Package.MilledOn);
    }

    [Theory]
    [InlineData("missing-package")]
    [InlineData("foreign-package")]
    [InlineData("archived-package")]
    [InlineData("stale-version")]
    [InlineData("max-version")]
    [InlineData("post-patch-extract-basis-cleared-with-existing-percent")]
    [InlineData("post-patch-extract-percent-set-without-basis")]
    [InlineData("post-patch-concentration-basis-cleared-with-existing-percent")]
    [InlineData("post-patch-concentration-percent-set-without-basis")]
    public async Task Update_rejects_invalid_live_state_and_post_patch_basis_violations(
        string scenario
    )
    {
        var now = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var rowOwner = scenario == "foreign-package" ? otherOwnerId : ownerId;
        var archivedAt = scenario == "archived-package" ? now : (DateTimeOffset?)null;
        var concurrencyVersion = scenario == "max-version" ? long.MaxValue : 2L;
        decimal? extractPercent =
            scenario == "post-patch-extract-basis-cleared-with-existing-percent" ? 80m : null;
        string? extractBasis =
            scenario == "post-patch-extract-basis-cleared-with-existing-percent"
                ? "DryBasis"
                : null;
        decimal? concentrationPercent =
            scenario == "post-patch-concentration-basis-cleared-with-existing-percent" ? 40m : null;
        string? concentrationBasis =
            scenario == "post-patch-concentration-basis-cleared-with-existing-percent"
                ? "MassFraction"
                : null;

        var uow = new RepositoryTestUnitOfWork();
        if (scenario != "missing-package")
        {
            uow.RegisterTable([
                CreatePackageRow(
                    packageId,
                    rowOwner,
                    extractPercent: extractPercent,
                    extractBasis: extractBasis,
                    concentrationPercent: concentrationPercent,
                    concentrationBasis: concentrationBasis,
                    archivedAt: archivedAt,
                    concurrencyVersion: concurrencyVersion,
                    createdAt: now
                ),
            ]);
        }

        var repository = CreateRepository(uow, now);
        (PreparedInventoryPackageUpdate prepared, CommandError expectedError) = scenario switch
        {
            "missing-package" => (
                CreatePreparedUpdate(notes: InventoryFieldPatch<string>.Set("x")),
                new CommandError(CommandFailureKind.NotFound, "PackageId")
            ),
            "foreign-package" => (
                CreatePreparedUpdate(notes: InventoryFieldPatch<string>.Set("x")),
                new CommandError(CommandFailureKind.NotFound, "PackageId")
            ),
            "archived-package" => (
                CreatePreparedUpdate(notes: InventoryFieldPatch<string>.Set("x")),
                new CommandError(CommandFailureKind.Conflict, "PackageId")
            ),
            "stale-version" => (
                CreatePreparedUpdate(
                    expectedConcurrencyVersion: 1L,
                    notes: InventoryFieldPatch<string>.Set("x")
                ),
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            ),
            "max-version" => (
                CreatePreparedUpdate(
                    expectedConcurrencyVersion: long.MaxValue,
                    notes: InventoryFieldPatch<string>.Set("x")
                ),
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            ),
            "post-patch-extract-basis-cleared-with-existing-percent" => (
                CreatePreparedUpdate(
                    expectedConcurrencyVersion: 2L,
                    extractBasis: InventoryFieldPatch<string>.Clear
                ),
                new CommandError(CommandFailureKind.InvalidRequest, "ExtractBasis")
            ),
            "post-patch-extract-percent-set-without-basis" => (
                CreatePreparedUpdate(
                    expectedConcurrencyVersion: 2L,
                    extractPercent: InventoryFieldPatch<decimal?>.Set(80m)
                ),
                new CommandError(CommandFailureKind.InvalidRequest, "ExtractBasis")
            ),
            "post-patch-concentration-basis-cleared-with-existing-percent" => (
                CreatePreparedUpdate(
                    expectedConcurrencyVersion: 2L,
                    concentrationBasis: InventoryFieldPatch<string>.Clear
                ),
                new CommandError(CommandFailureKind.InvalidRequest, "ConcentrationBasis")
            ),
            "post-patch-concentration-percent-set-without-basis" => (
                CreatePreparedUpdate(
                    expectedConcurrencyVersion: 2L,
                    concentrationPercent: InventoryFieldPatch<decimal?>.Set(25m)
                ),
                new CommandError(CommandFailureKind.InvalidRequest, "ConcentrationBasis")
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await repository.UpdatePackageAsync(ownerId, prepared);

        Assert.Equal(expectedError, result.Error);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Empty(uow.AddedEntities);
    }

    [Fact]
    public async Task Update_replay_returns_immutable_snapshot_even_after_later_modifications_or_archive()
    {
        var createdAt = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        var committedAt = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var auditJson = $$"""
            {
              "schemaVersion": 1,
              "package": {
                "id": "{{packageId}}",
                "ingredient": {
                  "ingredientKind": "Hop",
                  "canonicalIngredientId": "{{canonicalId}}"
                },
                "canonicalName": "Cascade",
                "originalName": "Cascade 2025",
                "currentAmount": 80,
                "unit": "g",
                "packageState": "Open",
                "alphaAcidPercent": 6.4,
                "openedOn": "2026-12-05",
                "bestBefore": "2027-12-01",
                "createdAt": "2026-12-01T09:00:00+00:00",
                "archivedAt": null,
                "concurrencyVersion": 2
              },
              "initialAmount": 100,
              "manufacturerName": "Yakima",
              "countryOfOrigin": "US",
              "form": "Pellet",
              "cropYear": 2025,
              "colorEbc": null,
              "extractPercent": null,
              "extractBasis": null,
              "moisturePercent": null,
              "concentrationPercent": null,
              "concentrationBasis": null,
              "densityGPerMl": null,
              "grainState": null,
              "purchasedOn": "2026-12-01",
              "milledOn": null,
              "storageLocation": "Freezer",
              "notes": "Vacuum sealed",
              "updatedAt": "2026-12-06T10:00:00+00:00"
            }
            """;

        var opId = Guid.NewGuid();
        var key = "update-replay-1";
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "UpdateInventoryPackage",
                IdempotencyKey = key,
                RequestHash = validRequestHash,
                Status = "Committed",
                CommittedAt = committedAt,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            },
        ]);
        // Live row has been changed AND archived later
        uow.RegisterTable([
            CreatePackageRow(
                packageId,
                ownerId,
                originalName: "Changed Later",
                currentAmount: 0m,
                packageState: "Sealed",
                archivedAt: committedAt.AddHours(2),
                concurrencyVersion: 9L,
                createdAt: createdAt
            ),
        ]);
        uow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "InventoryItem",
                EntityId = packageId,
                Action = "InventoryPackageUpdated",
                Details = JsonDocument.Parse(auditJson),
                CreatedAt = committedAt,
            },
        ]);

        var repository = CreateRepository(uow, committedAt.AddHours(3));
        var result = await repository.UpdatePackageAsync(
            ownerId,
            CreatePreparedUpdate(idempotencyKey: key, expectedConcurrencyVersion: 1L)
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var val = result.Value!;
        Assert.True(val.WasReplayed);
        Assert.Equal(opId, val.OperationId);
        Assert.Equal(committedAt, val.CommittedAt);
        Assert.Equal("Cascade 2025", val.Package.Package.OriginalName);
        Assert.Equal(80m, val.Package.Package.CurrentAmount);
        Assert.Equal("Open", val.Package.Package.PackageState);
        Assert.Equal(2L, val.Package.Package.ConcurrencyVersion);
        Assert.Null(val.Package.Package.ArchivedAt);
        Assert.Equal("Freezer", val.Package.StorageLocation);
        Assert.Equal("Vacuum sealed", val.Package.Notes);
    }

    [Theory]
    [InlineData("different-kind")]
    [InlineData("non-committed-status")]
    [InlineData("different-request-hash")]
    public async Task Update_and_archive_replay_conflicts_on_idempotency_mismatch(string scenario)
    {
        var committedAt = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        (string opKind, string status, string storedHash) = scenario switch
        {
            "different-kind" => ("RecordInventoryWaste", "Committed", validRequestHash),
            "non-committed-status" => ("UpdateInventoryPackage", "Prepared", validRequestHash),
            "different-request-hash" => (
                "UpdateInventoryPackage",
                "Committed",
                new string('b', 64)
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                Kind = opKind,
                IdempotencyKey = "conflict-key",
                RequestHash = storedHash,
                Status = status,
                CommittedAt = status == "Committed" ? committedAt : null,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            },
        ]);
        var repository = CreateRepository(uow, committedAt);

        var updateRes = await repository.UpdatePackageAsync(
            ownerId,
            CreatePreparedUpdate(idempotencyKey: "conflict-key")
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
            updateRes.Error
        );

        if (scenario == "non-committed-status")
        {
            opKind = "ArchiveInventoryPackage";
        }
        else if (scenario == "different-request-hash")
        {
            opKind = "ArchiveInventoryPackage";
        }

        var uowArchive = new RepositoryTestUnitOfWork();
        uowArchive.RegisterTable([
            new DomainOperationRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                Kind = opKind,
                IdempotencyKey = "conflict-key",
                RequestHash = storedHash,
                Status = status,
                CommittedAt = status == "Committed" ? committedAt : null,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            },
        ]);
        var archiveRepo = CreateRepository(uowArchive, committedAt);
        var archiveRes = await archiveRepo.ArchivePackageAsync(
            ownerId,
            new PreparedInventoryPackageArchive(
                "conflict-key",
                validRequestHash,
                packageId,
                1L,
                null
            )
        );
        Assert.Equal(
            new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"),
            archiveRes.Error
        );
    }

    [Theory]
    [InlineData("missing-committed-at")]
    [InlineData("max-expected-version")]
    [InlineData("missing-audit")]
    [InlineData("wrong-audit-action")]
    [InlineData("bad-schema-version")]
    [InlineData("wrong-package-id")]
    [InlineData("wrong-concurrency-version")]
    [InlineData("invalid-unit")]
    [InlineData("fractional-each")]
    [InlineData("invalid-package-state")]
    [InlineData("opened-on-while-sealed")]
    [InlineData("extract-percent-without-basis")]
    [InlineData("concentration-percent-without-basis")]
    [InlineData("crop-year-below-1900")]
    public async Task Update_corrupted_replay_returns_invalid_data(string scenario)
    {
        var committedAt = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        DateTimeOffset? opCommittedAt = committedAt;
        var expectedVersion = 1L;
        var includeAudit = true;
        var auditAction = "InventoryPackageUpdated";
        var schemaVersion = 1;
        var auditPackageId = packageId;
        var auditVersion = 2L;
        var unit = "g";
        var currentAmount = 50m;
        var packageState = "Open";
        var openedOnJson = "\"2026-12-05\"";
        var extractPercentJson = "null";
        var extractBasisJson = "null";
        var concentrationPercentJson = "null";
        var concentrationBasisJson = "null";
        var cropYearJson = "2025";

        switch (scenario)
        {
            case "missing-committed-at":
                opCommittedAt = null;
                break;
            case "max-expected-version":
                expectedVersion = long.MaxValue;
                break;
            case "missing-audit":
                includeAudit = false;
                break;
            case "wrong-audit-action":
                auditAction = "InventoryWasteRecorded";
                break;
            case "bad-schema-version":
                schemaVersion = 2;
                break;
            case "wrong-package-id":
                auditPackageId = otherPackageId;
                break;
            case "wrong-concurrency-version":
                auditVersion = 99L;
                break;
            case "invalid-unit":
                unit = "stone";
                break;
            case "fractional-each":
                unit = "each";
                currentAmount = 1.5m;
                break;
            case "invalid-package-state":
                packageState = "open";
                break;
            case "opened-on-while-sealed":
                packageState = "Sealed";
                openedOnJson = "\"2026-12-05\"";
                break;
            case "extract-percent-without-basis":
                extractPercentJson = "80";
                extractBasisJson = "null";
                break;
            case "concentration-percent-without-basis":
                concentrationPercentJson = "30";
                concentrationBasisJson = "null";
                break;
            case "crop-year-below-1900":
                cropYearJson = "1899";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario));
        }

        var auditJson = $$"""
            {
              "schemaVersion": {{schemaVersion}},
              "package": {
                "id": "{{auditPackageId}}",
                "ingredient": { "ingredientKind": "Hop", "canonicalIngredientId": null },
                "canonicalName": null,
                "originalName": "Cascade",
                "currentAmount": {{currentAmount.ToString(
                System.Globalization.CultureInfo.InvariantCulture
            )}},
                "unit": "{{unit}}",
                "packageState": "{{packageState}}",
                "alphaAcidPercent": null,
                "openedOn": {{openedOnJson}},
                "bestBefore": null,
                "createdAt": "2026-12-01T09:00:00+00:00",
                "archivedAt": null,
                "concurrencyVersion": {{auditVersion}}
              },
              "initialAmount": 100,
              "manufacturerName": null,
              "countryOfOrigin": null,
              "form": null,
              "cropYear": {{cropYearJson}},
              "colorEbc": null,
              "extractPercent": {{extractPercentJson}},
              "extractBasis": {{extractBasisJson}},
              "moisturePercent": null,
              "concentrationPercent": {{concentrationPercentJson}},
              "concentrationBasis": {{concentrationBasisJson}},
              "densityGPerMl": null,
              "grainState": null,
              "purchasedOn": null,
              "milledOn": null,
              "storageLocation": null,
              "notes": null,
              "updatedAt": "2026-12-06T10:00:00+00:00"
            }
            """;

        var opId = Guid.NewGuid();
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "UpdateInventoryPackage",
                IdempotencyKey = "bad-replay",
                RequestHash = validRequestHash,
                Status = "Committed",
                CommittedAt = opCommittedAt,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            },
        ]);
        if (includeAudit)
        {
            uow.RegisterTable([
                new DomainAuditRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    OperationId = opId,
                    EntityKind = "InventoryItem",
                    EntityId = packageId,
                    Action = auditAction,
                    Details = JsonDocument.Parse(auditJson),
                    CreatedAt = committedAt,
                },
            ]);
        }

        var repository = CreateRepository(uow, committedAt);
        var result = await repository.UpdatePackageAsync(
            ownerId,
            CreatePreparedUpdate(
                idempotencyKey: "bad-replay",
                expectedConcurrencyVersion: expectedVersion
            )
        );

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            result.Error
        );
    }

    [Theory]
    [InlineData("missing-package")]
    [InlineData("foreign-package")]
    [InlineData("already-archived")]
    [InlineData("stale-version")]
    [InlineData("max-version")]
    [InlineData("non-zero-balance")]
    [InlineData("active-reservation")]
    [InlineData("active-zero-amount-reservation")]
    public async Task Archive_rejects_missing_archived_stale_nonzero_and_active_reservations(
        string scenario
    )
    {
        var now = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var rowOwner = scenario == "foreign-package" ? otherOwnerId : ownerId;
        var archivedAt = scenario == "already-archived" ? now : (DateTimeOffset?)null;
        var concurrencyVersion = scenario == "max-version" ? long.MaxValue : 2L;
        var currentAmount = scenario == "non-zero-balance" ? 10m : 0m;

        var uow = new RepositoryTestUnitOfWork();
        if (scenario != "missing-package")
        {
            uow.RegisterTable([
                CreatePackageRow(
                    packageId,
                    rowOwner,
                    currentAmount: currentAmount,
                    archivedAt: archivedAt,
                    concurrencyVersion: concurrencyVersion,
                    createdAt: now
                ),
            ]);
        }

        if (scenario is "active-reservation" or "active-zero-amount-reservation")
        {
            uow.RegisterTable([
                new InventoryReservationRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    BrewPlanId = Guid.NewGuid(),
                    PlanIngredientId = Guid.NewGuid(),
                    PlanRevisionId = Guid.NewGuid(),
                    InventoryItemId = packageId,
                    RequiredAmount = 10m,
                    RequiredUnit = "g",
                    FulfilledAmount = scenario == "active-zero-amount-reservation" ? 10m : 0m,
                    ReservedAmount = scenario == "active-zero-amount-reservation" ? 0m : 10m,
                    Status = "Active",
                    CreatedAt = now,
                    UpdatedAt = now,
                    ConcurrencyVersion = 1L,
                },
            ]);
        }

        var repository = CreateRepository(uow, now);
        var expectedVersion = scenario switch
        {
            "stale-version" => 1L,
            "max-version" => long.MaxValue,
            _ => 2L,
        };
        var expectedError = scenario switch
        {
            "missing-package" or "foreign-package" => new CommandError(
                CommandFailureKind.NotFound,
                "PackageId"
            ),
            "stale-version" or "max-version" => new CommandError(
                CommandFailureKind.Conflict,
                "ExpectedConcurrencyVersion"
            ),
            _ => new CommandError(CommandFailureKind.Conflict, "PackageId"),
        };

        var result = await repository.ArchivePackageAsync(
            ownerId,
            new PreparedInventoryPackageArchive(
                "arch-err",
                validRequestHash,
                packageId,
                expectedVersion,
                "Done"
            )
        );

        Assert.Equal(expectedError, result.Error);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Empty(uow.AddedEntities);
    }

    [Fact]
    public async Task Archive_succeeds_when_balance_is_zero_and_only_non_active_or_other_reservations_exist()
    {
        var clockNow = new DateTimeOffset(
            2026,
            12,
            6,
            11,
            0,
            0,
            123,
            TimeSpan.FromHours(2)
        ).AddTicks(4567);
        var expectedCommittedAt = new DateTimeOffset(
            clockNow.ToUniversalTime().UtcTicks - (clockNow.ToUniversalTime().UtcTicks % 10L),
            TimeSpan.Zero
        );

        var row = CreatePackageRow(
            packageId,
            ownerId,
            currentAmount: 0m,
            concurrencyVersion: 3L,
            createdAt: expectedCommittedAt.AddDays(-2)
        );
        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([row]);
        uow.RegisterTable([
            // Released / Cancelled / Fulfilled on this package
            CreateReservationRow(ownerId, packageId, "Released", 0m),
            CreateReservationRow(ownerId, packageId, "Cancelled", 0m),
            CreateReservationRow(ownerId, packageId, "Fulfilled", 0m),
            // Active on OTHER package, foreign owner, or pool (InventoryItemId == null)
            CreateReservationRow(ownerId, otherPackageId, "Active", 50m),
            CreateReservationRow(otherOwnerId, packageId, "Active", 50m),
            CreateReservationRow(ownerId, null, "Active", 50m),
        ]);

        var repository = CreateRepository(uow, clockNow);
        var result = await repository.ArchivePackageAsync(
            ownerId,
            new PreparedInventoryPackageArchive(
                "arch-ok",
                validRequestHash,
                packageId,
                3L,
                "Used up"
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var val = result.Value!;
        Assert.False(val.WasReplayed);
        Assert.Equal(packageId, val.PackageId);
        Assert.Equal(expectedCommittedAt, val.ArchivedAt);
        Assert.Equal(expectedCommittedAt, val.CommittedAt);
        Assert.Equal(4L, val.PackageConcurrencyVersion);
        Assert.Equal(expectedCommittedAt, row.ArchivedAt);

        var op = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        Assert.Equal("ArchiveInventoryPackage", op.Kind);
        var audit = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        Assert.Equal("InventoryPackageArchived", audit.Action);
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        Assert.True(
            InventoryPackageArchiveAuditSnapshot.TryParse(
                auditDoc,
                "Used up",
                out var parsedArchivedAt
            )
        );
        Assert.Equal(val.ArchivedAt, parsedArchivedAt);
    }

    [Fact]
    public async Task Archive_replay_succeeds_immutably()
    {
        var committedAt = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var opId = Guid.NewGuid();
        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "ArchiveInventoryPackage",
                IdempotencyKey = "arch-replay",
                RequestHash = validRequestHash,
                Status = "Committed",
                CommittedAt = committedAt,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = opId,
                EntityKind = "InventoryItem",
                EntityId = packageId,
                Action = "InventoryPackageArchived",
                Details = JsonDocument.Parse(
                    """{"schemaVersion":1,"archivedAt":"2026-12-06T10:00:00+00:00","reason":"Empty"}"""
                ),
                CreatedAt = committedAt,
            },
        ]);

        var repo = CreateRepository(uow, committedAt.AddDays(1));
        var replayed = await repo.ArchivePackageAsync(
            ownerId,
            new PreparedInventoryPackageArchive(
                "arch-replay",
                validRequestHash,
                packageId,
                2L,
                "Empty"
            )
        );

        Assert.True(replayed.IsSuccess, $"Unexpected error: {replayed.Error}");
        Assert.True(replayed.Value!.WasReplayed);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Equal(0, uow.CommitCallCount);
        Assert.Equal(1, uow.RollbackCleanCallCount);
        Assert.Equal(opId, replayed.Value.OperationId);
        Assert.Equal(committedAt, replayed.Value.ArchivedAt);
        Assert.Equal(3L, replayed.Value.PackageConcurrencyVersion);
    }

    [Theory]
    [InlineData("missing-committed-at")]
    [InlineData("max-expected-version")]
    [InlineData("missing-audit")]
    [InlineData("wrong-audit-action")]
    [InlineData("bad-schema-version")]
    [InlineData("invalid-archived-at")]
    [InlineData("reason-mismatch")]
    [InlineData("whitespace-reason")]
    public async Task Archive_corrupted_replay_returns_invalid_data(string scenario)
    {
        var committedAt = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var opId = Guid.NewGuid();
        DateTimeOffset? opCommittedAt = committedAt;
        var expectedVersion = 2L;
        var includeAudit = true;
        var auditAction = "InventoryPackageArchived";
        var auditJson =
            """{"schemaVersion":1,"archivedAt":"2026-12-06T10:00:00+00:00","reason":"Empty"}""";
        var preparedReason = "Empty";

        switch (scenario)
        {
            case "missing-committed-at":
                opCommittedAt = null;
                break;
            case "max-expected-version":
                expectedVersion = long.MaxValue;
                break;
            case "missing-audit":
                includeAudit = false;
                break;
            case "wrong-audit-action":
                auditAction = "InventoryPackageUpdated";
                break;
            case "bad-schema-version":
                auditJson =
                    """{"schemaVersion":2,"archivedAt":"2026-12-06T10:00:00+00:00","reason":"Empty"}""";
                break;
            case "invalid-archived-at":
                auditJson = """{"schemaVersion":1,"archivedAt":"not-a-date","reason":null}""";
                preparedReason = null!;
                break;
            case "reason-mismatch":
                auditJson =
                    """{"schemaVersion":1,"archivedAt":"2026-12-06T10:00:00+00:00","reason":"Different"}""";
                break;
            case "whitespace-reason":
                auditJson =
                    """{"schemaVersion":1,"archivedAt":"2026-12-06T10:00:00+00:00","reason":"   "}""";
                preparedReason = null!;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario));
        }

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "ArchiveInventoryPackage",
                IdempotencyKey = "arch-bad",
                RequestHash = validRequestHash,
                Status = "Committed",
                CommittedAt = opCommittedAt,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            },
        ]);
        if (includeAudit)
        {
            uow.RegisterTable([
                new DomainAuditRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    OperationId = opId,
                    EntityKind = "InventoryItem",
                    EntityId = packageId,
                    Action = auditAction,
                    Details = JsonDocument.Parse(auditJson),
                    CreatedAt = committedAt,
                },
            ]);
        }

        var result = await CreateRepository(uow, committedAt)
            .ArchivePackageAsync(
                ownerId,
                new PreparedInventoryPackageArchive(
                    "arch-bad",
                    validRequestHash,
                    packageId,
                    expectedVersion,
                    preparedReason
                )
            );
        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            result.Error
        );
    }

    private static InventoryPackageWriteRepository CreateRepository(
        IUnitOfWork uow,
        DateTimeOffset utcNow
    )
    {
        var dbOptions = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(new SuppressOpenDbConnection())
            .AddInterceptors(new SuppressLockCommandInterceptor())
            .Options;
        var dbContext = OfflineAdvisoryLockTestFixture.AttachOfflineTransaction(
            new BrewBotDbContext(dbOptions)
        );
        return new InventoryPackageWriteRepository(uow, dbContext, new FixedTimeProvider(utcNow));
    }

    private static PreparedInventoryPackageUpdate CreatePreparedUpdate(
        string idempotencyKey = "k-1",
        Guid? packageId = null,
        long expectedConcurrencyVersion = 1L,
        InventoryFieldPatch<string> originalName = default,
        InventoryFieldPatch<string> ingredientKind = default,
        InventoryFieldPatch<string> manufacturerName = default,
        InventoryFieldPatch<string> countryOfOrigin = default,
        InventoryFieldPatch<string> form = default,
        InventoryFieldPatch<int?> cropYear = default,
        InventoryFieldPatch<decimal?> alphaAcidPercent = default,
        InventoryFieldPatch<decimal?> colorEbc = default,
        InventoryFieldPatch<decimal?> extractPercent = default,
        InventoryFieldPatch<string> extractBasis = default,
        InventoryFieldPatch<decimal?> moisturePercent = default,
        InventoryFieldPatch<decimal?> concentrationPercent = default,
        InventoryFieldPatch<string> concentrationBasis = default,
        InventoryFieldPatch<decimal?> densityGPerMl = default,
        InventoryFieldPatch<string> grainState = default,
        InventoryFieldPatch<string> packageState = default,
        InventoryFieldPatch<DateOnly?> purchasedOn = default,
        InventoryFieldPatch<DateOnly?> openedOn = default,
        InventoryFieldPatch<DateOnly?> bestBefore = default,
        InventoryFieldPatch<DateOnly?> milledOn = default,
        InventoryFieldPatch<string> storageLocation = default,
        InventoryFieldPatch<string> notes = default
    ) =>
        new(
            idempotencyKey,
            validRequestHash,
            packageId ?? InventoryPackageWriteReplayTests.packageId,
            expectedConcurrencyVersion,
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

    private static InventoryItemRow CreatePackageRow(
        Guid id,
        Guid owner,
        Guid? canonicalId = null,
        string originalName = "Pilsner Malt",
        string? ingredientKind = "Malt",
        string? manufacturerName = null,
        string? countryOfOrigin = null,
        string? form = null,
        int? cropYear = null,
        decimal? colorEbc = null,
        decimal? extractPercent = null,
        string? extractBasis = null,
        decimal? moisturePercent = null,
        decimal? concentrationPercent = null,
        string? concentrationBasis = null,
        string packageState = "Open",
        DateOnly? openedOn = null,
        string? grainState = null,
        DateOnly? milledOn = null,
        string? storageLocation = null,
        string? notes = null,
        decimal currentAmount = 500m,
        DateTimeOffset? archivedAt = null,
        long concurrencyVersion = 1L,
        DateTimeOffset? createdAt = null
    )
    {
        var ts = createdAt ?? new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        return new InventoryItemRow
        {
            Id = id,
            UserId = owner,
            CanonicalIngredientId = canonicalId,
            OriginalName = originalName,
            InitialAmount = 1000m,
            InitialUnit = "g",
            CurrentAmount = currentAmount,
            IngredientKind = ingredientKind,
            ManufacturerName = manufacturerName,
            CountryOfOrigin = countryOfOrigin,
            Form = form,
            CropYear = cropYear,
            ColorEbc = colorEbc,
            ExtractPercent = extractPercent,
            ExtractBasis = extractBasis,
            MoisturePercent = moisturePercent,
            ConcentrationPercent = concentrationPercent,
            ConcentrationBasis = concentrationBasis,
            PackageState = packageState,
            OpenedOn = openedOn,
            GrainState = grainState,
            MilledOn = milledOn,
            StorageLocation = storageLocation,
            Notes = notes,
            ArchivedAt = archivedAt,
            CreatedAt = ts,
            UpdatedAt = ts,
            ConcurrencyVersion = concurrencyVersion,
        };
    }

    private static InventoryReservationRow CreateReservationRow(
        Guid owner,
        Guid? itemId,
        string status,
        decimal reservedAmount
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        return new InventoryReservationRow
        {
            Id = Guid.NewGuid(),
            UserId = owner,
            BrewPlanId = Guid.NewGuid(),
            PlanIngredientId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            InventoryItemId = itemId,
            CanonicalIngredientId = itemId is null ? canonicalId : null,
            RequiredAmount = 50m,
            RequiredUnit = "g",
            FulfilledAmount = status == "Fulfilled" ? 50m : 0m,
            ReservedAmount = reservedAmount,
            Status = status,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class SuppressOpenDbConnection : DbConnection
    {
        [AllowNull]
        public override string ConnectionString { get; set; } = string.Empty;
        public override string Database => "unused";
        public override string DataSource => "unused";
        public override string ServerVersion => "18.0";
        public override System.Data.ConnectionState State => System.Data.ConnectionState.Open;

        public override void ChangeDatabase(string databaseName) { }

        public override void Close() { }

        public override void Open() { }

        public override Task OpenAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        protected override DbTransaction BeginDbTransaction(
            System.Data.IsolationLevel isolationLevel
        ) => throw new NotSupportedException();

        protected override DbCommand CreateDbCommand() => new SuppressDbCommand(this);
    }

    private sealed class SuppressDbCommand(DbConnection connection) : DbCommand
    {
        private readonly DbParameterCollection parameters = new SuppressParameterCollection();

        [AllowNull]
        public override string CommandText { get; set; } = string.Empty;
        public override int CommandTimeout { get; set; }
        public override System.Data.CommandType CommandType { get; set; }
        public override bool DesignTimeVisible { get; set; }
        public override System.Data.UpdateRowSource UpdatedRowSource { get; set; }

        [AllowNull]
        protected override DbConnection DbConnection { get; set; } = connection;
        protected override DbParameterCollection DbParameterCollection => this.parameters;
        protected override DbTransaction? DbTransaction { get; set; }

        public override void Cancel() { }

        public override int ExecuteNonQuery() => 0;

        public override object? ExecuteScalar() => null;

        public override void Prepare() { }

        protected override DbParameter CreateDbParameter() => new SuppressDbParameter();

        protected override DbDataReader ExecuteDbDataReader(System.Data.CommandBehavior behavior) =>
            throw new NotSupportedException();
    }

    private sealed class SuppressDbParameter : DbParameter
    {
        public override System.Data.DbType DbType { get; set; }
        public override System.Data.ParameterDirection Direction { get; set; }
        public override bool IsNullable { get; set; }

        [AllowNull]
        public override string ParameterName { get; set; } = string.Empty;

        [AllowNull]
        public override string SourceColumn { get; set; } = string.Empty;
        public override object? Value { get; set; }
        public override bool SourceColumnNullMapping { get; set; }
        public override int Size { get; set; }

        public override void ResetDbType() { }
    }

    private sealed class SuppressParameterCollection : DbParameterCollection
    {
        private readonly List<object> items = [];
        public override int Count => this.items.Count;
        public override object SyncRoot => this.items;

        public override int Add(object value)
        {
            this.items.Add(value);
            return this.items.Count - 1;
        }

        public override void AddRange(Array values)
        {
            foreach (var v in values)
            {
                this.items.Add(v!);
            }
        }

        public override void Clear() => this.items.Clear();

        public override bool Contains(object value) => this.items.Contains(value);

        public override bool Contains(string value) => false;

        public override void CopyTo(Array array, int index) =>
            this.items.ToArray().CopyTo(array, index);

        public override System.Collections.IEnumerator GetEnumerator() =>
            this.items.GetEnumerator();

        public override int IndexOf(object value) => this.items.IndexOf(value);

        public override int IndexOf(string parameterName) => -1;

        public override void Insert(int index, object value) => this.items.Insert(index, value);

        public override void Remove(object value) => this.items.Remove(value);

        public override void RemoveAt(int index) => this.items.RemoveAt(index);

        public override void RemoveAt(string parameterName) { }

        protected override DbParameter GetParameter(int index) => (DbParameter)this.items[index];

        protected override DbParameter GetParameter(string parameterName) =>
            throw new NotSupportedException();

        protected override void SetParameter(int index, DbParameter value) =>
            this.items[index] = value;

        protected override void SetParameter(string parameterName, DbParameter value) { }
    }

    private sealed class TrackedSaveAssertionInterceptor : SaveChangesInterceptor
    {
        public int SavingChangesCalls { get; private set; }
        public EntityState ObservedState { get; private set; }
        public bool ObservedUpdatedAtModified { get; private set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        )
        {
            this.SavingChangesCalls++;
            if (eventData.Context is not null)
            {
                var itemEntry = eventData
                    .Context.ChangeTracker.Entries<InventoryItemRow>()
                    .Single();
                this.ObservedState = itemEntry.State;
                this.ObservedUpdatedAtModified = itemEntry.Property(x => x.UpdatedAt).IsModified;
            }

            return ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(1));
        }
    }

    private sealed class TrackedContextUnitOfWork(
        BrewBotDbContext dbContext,
        IReadOnlyList<InventoryItemRow> packages
    ) : IUnitOfWork
    {
        public IRepository<T> GetRepository<T>()
            where T : class => throw new NotSupportedException();

        public IQueryable<T> GetTable<T>()
            where T : class
        {
            if (typeof(T) == typeof(InventoryItemRow))
            {
                return packages.Cast<T>().AsTestAsyncQueryable();
            }

            return Enumerable.Empty<T>().AsTestAsyncQueryable();
        }

        public void Add<T>(T entity)
            where T : class => dbContext.Add(entity);

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => dbContext.AddRange(entities);

        public void Remove<T>(T entity)
            where T : class => dbContext.Remove(entity);

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => dbContext.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            dbContext.SaveChangesAsync(cancellationToken);

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new DummyTransaction(this));

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;

        private sealed class DummyTransaction(TrackedContextUnitOfWork owner)
            : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default) =>
                owner.SaveChangesAsync(cancellationToken);

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private sealed class AuditCapturingUnitOfWork : IUnitOfWork
    {
        private readonly RepositoryTestUnitOfWork inner = new();
        private readonly List<string> capturedAuditJson = [];

        public IReadOnlyList<object> AddedEntities => this.inner.AddedEntities;
        public int SaveChangesCallCount => this.inner.SaveChangesCallCount;
        public IReadOnlyList<string> CapturedAuditJson => this.capturedAuditJson;

        public void RegisterTable<T>(IEnumerable<T> rows)
            where T : class => this.inner.RegisterTable(rows);

        public IRepository<T> GetRepository<T>()
            where T : class => this.inner.GetRepository<T>();

        public IQueryable<T> GetTable<T>()
            where T : class => this.inner.GetTable<T>();

        public void Add<T>(T entity)
            where T : class => this.inner.Add(entity);

        public void AddRange<T>(IEnumerable<T> entities)
            where T : class => this.inner.AddRange(entities);

        public void Remove<T>(T entity)
            where T : class => this.inner.Remove(entity);

        public void RemoveRange<T>(IEnumerable<T> entities)
            where T : class => this.inner.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default)
        {
            foreach (var audit in this.inner.AddedEntities.OfType<DomainAuditRow>())
            {
                if (audit.Details is not null)
                {
                    this.capturedAuditJson.Add(JsonSerializer.Serialize(audit.Details.RootElement));
                }
            }

            return this.inner.SaveChangesAsync(cancellationToken);
        }

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => Task.FromResult<IUnitOfWorkTransaction>(new CapturingTransaction(this));

        private sealed class CapturingTransaction(AuditCapturingUnitOfWork owner)
            : IUnitOfWorkTransaction
        {
            public Task CommitAsync(CancellationToken cancellationToken = default) =>
                owner.SaveChangesAsync(cancellationToken);

            public Task RollbackAsync(CancellationToken cancellationToken = default) =>
                Task.CompletedTask;

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => this.inner.ExecuteAsync(action, cancellationToken);

        public ValueTask DisposeAsync() => this.inner.DisposeAsync();
    }

    private sealed class SuppressLockCommandInterceptor : DbCommandInterceptor
    {
        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default
        ) => ValueTask.FromResult(InterceptionResult<int>.SuppressWithResult(0));
    }
}
