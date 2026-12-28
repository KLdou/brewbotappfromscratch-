using System.Data.Common;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Inventory.Models.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class InventoryMappingReplayTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaab");
    private static readonly Guid packageId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
    private static readonly Guid otherPackageId = Guid.Parse(
        "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbc"
    );
    private static readonly Guid canonicalOldId = Guid.Parse(
        "cccccccc-cccc-cccc-cccc-ccccccccccc1"
    );
    private static readonly Guid canonicalNewId = Guid.Parse(
        "cccccccc-cccc-cccc-cccc-ccccccccccc2"
    );
    private static readonly string validRequestHash = new('a', 64);

    [Theory]
    [InlineData("canonical-missing")]
    [InlineData("canonical-inactive")]
    [InlineData("package-missing")]
    [InlineData("package-foreign")]
    [InlineData("package-archived")]
    [InlineData("stale-version")]
    [InlineData("max-version")]
    [InlineData("same-canonical")]
    public async Task Live_preconditions_return_expected_errors_in_exact_precedence(string scenario)
    {
        var now = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var uow = new RepositoryTestUnitOfWork();

        if (scenario != "canonical-missing")
        {
            uow.RegisterTable([
                CreateCanonical(
                    canonicalNewId,
                    "Hop",
                    "Cascade",
                    isActive: scenario != "canonical-inactive"
                ),
            ]);
        }

        if (scenario is not ("canonical-missing" or "canonical-inactive" or "package-missing"))
        {
            uow.RegisterTable([
                CreatePackage(
                    packageId,
                    scenario == "package-foreign" ? otherOwnerId : ownerId,
                    canonicalId: scenario == "same-canonical" ? canonicalNewId : canonicalOldId,
                    archivedAt: scenario == "package-archived" ? now : null,
                    concurrencyVersion: scenario == "max-version" ? long.MaxValue : 2L
                ),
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
            "canonical-missing" or "canonical-inactive" => new CommandError(
                CommandFailureKind.NotFound,
                "CanonicalIngredientId"
            ),
            "package-missing" or "package-foreign" => new CommandError(
                CommandFailureKind.NotFound,
                "PackageId"
            ),
            "package-archived" => new CommandError(CommandFailureKind.Conflict, "PackageId"),
            "stale-version" or "max-version" => new CommandError(
                CommandFailureKind.Conflict,
                "ExpectedConcurrencyVersion"
            ),
            "same-canonical" => new CommandError(
                CommandFailureKind.Conflict,
                "CanonicalIngredientId"
            ),
            _ => throw new ArgumentOutOfRangeException(nameof(scenario)),
        };

        var result = await repository.MapPackageToCanonicalAsync(
            ownerId,
            new PreparedInventoryPackageMapping(
                "map-err",
                validRequestHash,
                packageId,
                canonicalNewId,
                expectedVersion
            )
        );

        Assert.Equal(expectedError, result.Error);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Empty(uow.AddedEntities);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Live_mapping_updates_package_and_usages_keeps_revisions_and_reservations_intact(
        bool isRemappingFromInactiveOldCanonical
    )
    {
        var clockNow = new DateTimeOffset(
            2026,
            12,
            6,
            14,
            20,
            10,
            500,
            TimeSpan.FromHours(1)
        ).AddTicks(4321);
        var expectedCommittedAt = new DateTimeOffset(
            clockNow.ToUniversalTime().UtcTicks - (clockNow.ToUniversalTime().UtcTicks % 10L),
            TimeSpan.Zero
        );

        var package = CreatePackage(
            packageId,
            ownerId,
            canonicalId: isRemappingFromInactiveOldCanonical ? canonicalOldId : null,
            ingredientKind: isRemappingFromInactiveOldCanonical ? "Other" : null,
            originalName: "My Mystery Hop",
            alphaAcidPercent: 11.2m,
            currentAmount: 250m,
            concurrencyVersion: 3L
        );
        var oldCanonical = CreateCanonical(canonicalOldId, "Other", "Old Hop", isActive: false);
        var newCanonical = CreateCanonical(canonicalNewId, "Hop", "Simcoe", isActive: true);

        var matchingUsage1 = CreateUsage(ownerId, packageId, canonicalOldId);
        var matchingUsage2 = CreateUsage(ownerId, packageId, null);
        var alreadySameCanonicalUsage = CreateUsage(ownerId, packageId, canonicalNewId);
        var otherPackageUsage = CreateUsage(ownerId, otherPackageId, canonicalOldId);
        var foreignUsage = CreateUsage(otherOwnerId, packageId, canonicalOldId);

        var rev = new BrewUsageRevisionRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            UsageId = matchingUsage1.Id,
            BrewSessionId = matchingUsage1.BrewSessionId,
            RevisionNumber = 1,
            OperationId = Guid.NewGuid(),
            OriginalName = "My Mystery Hop",
            CanonicalAtUseId = isRemappingFromInactiveOldCanonical ? canonicalOldId : null,
            Amount = 50m,
            Unit = "g",
            IngredientKind = "Other",
            IsVoid = false,
            CreatedAt = expectedCommittedAt.AddDays(-1),
        };

        var activeRes1 = CreateReservation(
            ownerId,
            packageId,
            canonicalOldId,
            "Active",
            50m,
            0m,
            50m,
            expectedCommittedAt.AddHours(-2)
        );
        var activeRes2 = CreateReservation(
            ownerId,
            packageId,
            null,
            "Active",
            100m,
            20m,
            80m,
            expectedCommittedAt.AddHours(-1)
        );
        var releasedRes = CreateReservation(
            ownerId,
            packageId,
            canonicalOldId,
            "Released",
            50m,
            0m,
            0m,
            expectedCommittedAt
        );
        var poolRes = CreateReservation(
            ownerId,
            null,
            canonicalNewId,
            "Active",
            50m,
            0m,
            50m,
            expectedCommittedAt
        );
        var foreignRes = CreateReservation(
            otherOwnerId,
            packageId,
            canonicalOldId,
            "Active",
            50m,
            0m,
            50m,
            expectedCommittedAt
        );

        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([package]);
        uow.RegisterTable([oldCanonical, newCanonical]);
        uow.RegisterTable([
            matchingUsage1,
            matchingUsage2,
            alreadySameCanonicalUsage,
            otherPackageUsage,
            foreignUsage,
        ]);
        uow.RegisterTable([rev]);
        uow.RegisterTable([activeRes1, activeRes2, releasedRes, poolRes, foreignRes]);

        var repository = CreateRepository(uow, clockNow);
        var result = await repository.MapPackageToCanonicalAsync(
            ownerId,
            new PreparedInventoryPackageMapping(
                "map-ok",
                validRequestHash,
                packageId,
                canonicalNewId,
                3L
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var val = result.Value!;
        Assert.False(val.WasReplayed);
        Assert.Equal(packageId, val.PackageId);
        Assert.Equal(
            isRemappingFromInactiveOldCanonical ? canonicalOldId : null,
            val.PreviousCanonicalIngredientId
        );
        Assert.Equal(
            isRemappingFromInactiveOldCanonical ? "Old Hop" : null,
            val.PreviousCanonicalName
        );
        Assert.Equal(canonicalNewId, val.NewCanonicalIngredientId);
        Assert.Equal("Simcoe", val.NewCanonicalName);
        Assert.Equal(
            isRemappingFromInactiveOldCanonical ? "Other" : null,
            val.PreviousIngredientKind
        );
        Assert.Equal("Hop", val.ResolvedIngredientKind);
        Assert.Equal(2, val.UpdatedUsageCount);
        Assert.Equal(4L, val.PackageConcurrencyVersion);
        Assert.Equal(expectedCommittedAt, val.CommittedAt);

        Assert.Equal(2, val.AffectedReservations.Count);
        Assert.Equal(activeRes1.Id, val.AffectedReservations[0].ReservationId);
        Assert.Equal(canonicalOldId, val.AffectedReservations[0].CanonicalIngredientId);
        Assert.Equal(activeRes2.Id, val.AffectedReservations[1].ReservationId);
        Assert.Null(val.AffectedReservations[1].CanonicalIngredientId);

        // Package keeps original name & physical properties
        Assert.Equal(canonicalNewId, package.CanonicalIngredientId);
        Assert.Equal("Hop", package.IngredientKind);
        Assert.Equal("My Mystery Hop", package.OriginalName);
        Assert.Equal(11.2m, package.AlphaAcidPercent);
        Assert.Equal(250m, package.CurrentAmount);

        // Usages updated only for owner + packageId where different; revisions and reservations untouched
        Assert.Equal(canonicalNewId, matchingUsage1.CanonicalIngredientId);
        Assert.Equal(canonicalNewId, matchingUsage2.CanonicalIngredientId);
        Assert.Equal(canonicalNewId, alreadySameCanonicalUsage.CanonicalIngredientId);
        Assert.Equal(canonicalOldId, otherPackageUsage.CanonicalIngredientId);
        Assert.Equal(canonicalOldId, foreignUsage.CanonicalIngredientId);
        Assert.Equal(
            isRemappingFromInactiveOldCanonical ? canonicalOldId : null,
            rev.CanonicalAtUseId
        );
        Assert.Equal(canonicalOldId, activeRes1.CanonicalIngredientId);
        Assert.Null(activeRes2.CanonicalIngredientId);

        var mappingEvent = Assert.Single(uow.AddedEntities.OfType<InventoryMappingEventRow>());
        Assert.Equal(val.MappingEventId, mappingEvent.Id);
        Assert.Equal(
            isRemappingFromInactiveOldCanonical ? canonicalOldId : null,
            mappingEvent.OldCanonicalId
        );
        Assert.Equal(canonicalNewId, mappingEvent.NewCanonicalId);
        Assert.Equal(val.OperationId, mappingEvent.OperationId);
        Assert.Equal(expectedCommittedAt, mappingEvent.CreatedAt);

        var op = Assert.Single(uow.AddedEntities.OfType<DomainOperationRow>());
        Assert.Equal("MapInventoryPackageCanonical", op.Kind);
        var audit = Assert.Single(uow.AddedEntities.OfType<DomainAuditRow>());
        Assert.Equal("InventoryPackageCanonicalMapped", audit.Action);
        using var auditDoc = JsonDocument.Parse(Assert.Single(uow.CapturedAuditJson));
        Assert.True(
            InventoryMappingAuditSnapshot.TryParse(
                auditDoc,
                val.MappingEventId,
                val.PreviousCanonicalIngredientId,
                val.NewCanonicalIngredientId,
                out var parsedAudit
            )
        );
        Assert.NotNull(parsedAudit);
        Assert.Equal(val.PreviousCanonicalName, parsedAudit!.PreviousCanonicalName);
        Assert.Equal(val.NewCanonicalName, parsedAudit.NewCanonicalName);
        Assert.Equal(val.PreviousIngredientKind, parsedAudit.PreviousIngredientKind);
        Assert.Equal(val.ResolvedIngredientKind, parsedAudit.ResolvedIngredientKind);
        Assert.Equal(val.UpdatedUsageCount, parsedAudit.UpdatedUsageCount);
        Assert.Equal(val.AffectedReservations, parsedAudit.AffectedReservations);
    }

    [Fact]
    public async Task Live_mapping_orders_affected_reservations_by_created_at_then_id()
    {
        var t1 = new DateTimeOffset(2026, 12, 6, 9, 0, 0, TimeSpan.Zero);
        var t2 = t1.AddHours(1);
        var idLow = Guid.Parse("11111111-1111-1111-1111-111111111111");
        var idHigh = Guid.Parse("99999999-9999-9999-9999-999999999999");

        var package = CreatePackage(packageId, ownerId, canonicalId: null, concurrencyVersion: 1L);
        var canonical = CreateCanonical(canonicalNewId, "Hop", "Simcoe", isActive: true);

        var resT2 = CreateReservation(ownerId, packageId, null, "Active", 30m, 0m, 30m, t2);
        var resT1High = CreateReservation(ownerId, packageId, null, "Active", 20m, 0m, 20m, t1);
        resT1High.Id = idHigh;
        var resT1Low = CreateReservation(ownerId, packageId, null, "Active", 10m, 0m, 10m, t1);
        resT1Low.Id = idLow;

        var uow = new AuditCapturingUnitOfWork();
        uow.RegisterTable([package]);
        uow.RegisterTable([canonical]);
        // Stored out of chronological order and reverse Id order on tie
        uow.RegisterTable([resT2, resT1High, resT1Low]);

        var result = await CreateRepository(uow, t2)
            .MapPackageToCanonicalAsync(
                ownerId,
                new PreparedInventoryPackageMapping(
                    "map-order",
                    validRequestHash,
                    packageId,
                    canonicalNewId,
                    1L
                )
            );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Equal(
            [idLow, idHigh, resT2.Id],
            result.Value!.AffectedReservations.Select(r => r.ReservationId)
        );
    }

    [Fact]
    public async Task Replay_returns_immutable_snapshot_even_after_usage_reservation_or_canonical_changes()
    {
        var committedAt = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var opId = Guid.NewGuid();
        var mappingEventId = Guid.NewGuid();
        var resId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planIngredientId = Guid.NewGuid();

        var auditJson = $$"""
            {
              "schemaVersion": 1,
              "mappingEventId": "{{mappingEventId}}",
              "previousCanonicalIngredientId": "{{canonicalOldId}}",
              "previousCanonicalName": "Old Hop",
              "newCanonicalIngredientId": "{{canonicalNewId}}",
              "newCanonicalName": "Simcoe",
              "previousIngredientKind": "Other",
              "resolvedIngredientKind": "Hop",
              "updatedUsageCount": 3,
              "affectedReservations": [
                {
                  "reservationId": "{{resId}}",
                  "brewPlanId": "{{planId}}",
                  "planIngredientId": "{{planIngredientId}}",
                  "canonicalIngredientId": null,
                  "requiredAmount": 100,
                  "fulfilledAmount": 25,
                  "reservedAmount": 75,
                  "unit": "g"
                }
              ]
            }
            """;

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "MapInventoryPackageCanonical",
                IdempotencyKey = "map-replay",
                RequestHash = validRequestHash,
                Status = "Committed",
                CommittedAt = committedAt,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            },
        ]);
        uow.RegisterTable([
            new InventoryMappingEventRow
            {
                Id = mappingEventId,
                UserId = ownerId,
                InventoryItemId = packageId,
                OldCanonicalId = canonicalOldId,
                NewCanonicalId = canonicalNewId,
                OperationId = opId,
                CreatedAt = committedAt,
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
                Action = "InventoryPackageCanonicalMapped",
                Details = JsonDocument.Parse(auditJson),
                CreatedAt = committedAt,
            },
        ]);

        var repository = CreateRepository(uow, committedAt.AddHours(5));
        var result = await repository.MapPackageToCanonicalAsync(
            ownerId,
            new PreparedInventoryPackageMapping(
                "map-replay",
                validRequestHash,
                packageId,
                canonicalNewId,
                2L
            )
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var val = result.Value!;
        Assert.True(val.WasReplayed);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.Equal(0, uow.CommitCallCount);
        Assert.Equal(1, uow.RollbackCleanCallCount);
        Assert.Equal(opId, val.OperationId);
        Assert.Equal(mappingEventId, val.MappingEventId);
        Assert.Equal(canonicalOldId, val.PreviousCanonicalIngredientId);
        Assert.Equal("Old Hop", val.PreviousCanonicalName);
        Assert.Equal(canonicalNewId, val.NewCanonicalIngredientId);
        Assert.Equal("Simcoe", val.NewCanonicalName);
        Assert.Equal("Other", val.PreviousIngredientKind);
        Assert.Equal("Hop", val.ResolvedIngredientKind);
        Assert.Equal(3, val.UpdatedUsageCount);
        Assert.Equal(3L, val.PackageConcurrencyVersion);
        Assert.Equal(committedAt, val.CommittedAt);
        var affected = Assert.Single(val.AffectedReservations);
        Assert.Equal(resId, affected.ReservationId);
        Assert.Equal(planId, affected.BrewPlanId);
        Assert.Equal(planIngredientId, affected.PlanIngredientId);
        Assert.Null(affected.CanonicalIngredientId);
        Assert.Equal(100m, affected.RequiredAmount);
        Assert.Equal(25m, affected.FulfilledAmount);
        Assert.Equal(75m, affected.ReservedAmount);
        Assert.Equal("g", affected.Unit);
    }

    [Theory]
    [InlineData("different-kind")]
    [InlineData("non-committed-status")]
    [InlineData("different-request-hash")]
    public async Task Replay_conflicts_on_operation_mismatch(string scenario)
    {
        var committedAt = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        (string kind, string status, string hash) = scenario switch
        {
            "different-kind" => ("UpdateInventoryPackage", "Committed", validRequestHash),
            "non-committed-status" => (
                "MapInventoryPackageCanonical",
                "Prepared",
                validRequestHash
            ),
            "different-request-hash" => (
                "MapInventoryPackageCanonical",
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
                Kind = kind,
                IdempotencyKey = "map-conflict",
                RequestHash = hash,
                Status = status,
                CommittedAt = status == "Committed" ? committedAt : null,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            },
        ]);

        var result = await CreateRepository(uow, committedAt)
            .MapPackageToCanonicalAsync(
                ownerId,
                new PreparedInventoryPackageMapping(
                    "map-conflict",
                    validRequestHash,
                    packageId,
                    canonicalNewId,
                    1L
                )
            );

        Assert.Equal(new CommandError(CommandFailureKind.Conflict, "IdempotencyKey"), result.Error);
    }

    [Theory]
    [InlineData("missing-committed-at")]
    [InlineData("max-expected-version")]
    [InlineData("missing-mapping-event")]
    [InlineData("extra-mapping-event")]
    [InlineData("wrong-event-package")]
    [InlineData("wrong-event-new-canonical")]
    [InlineData("missing-audit")]
    [InlineData("wrong-audit-action")]
    [InlineData("bad-schema-version")]
    [InlineData("mismatched-event-id")]
    [InlineData("mismatched-old-canonical")]
    [InlineData("negative-usage-count")]
    [InlineData("duplicate-reservation-id")]
    [InlineData("invalid-reservation-accounting")]
    [InlineData("fractional-each-reservation")]
    [InlineData("invalid-resolved-kind")]
    public async Task Corrupted_historical_record_returns_invalid_data(string scenario)
    {
        var committedAt = new DateTimeOffset(2026, 12, 6, 10, 0, 0, TimeSpan.Zero);
        var opId = Guid.NewGuid();
        var eventId = Guid.NewGuid();
        var resId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planIngId = Guid.NewGuid();

        DateTimeOffset? opCommittedAt = committedAt;
        var expectedVersion = 1L;
        var includeEvent = true;
        var includeExtraEvent = false;
        var eventPkg = packageId;
        Guid? eventNewCanonical = canonicalNewId;
        var includeAudit = true;
        var auditAction = "InventoryPackageCanonicalMapped";
        var schemaVersion = 1;
        var auditEventId = eventId;
        Guid? auditOldCanonical = canonicalOldId;
        var updatedUsageCount = 1;
        var resolvedKind = "Hop";
        var reservationsJson = $$"""
            [
              {
                "reservationId": "{{resId}}",
                "brewPlanId": "{{planId}}",
                "planIngredientId": "{{planIngId}}",
                "canonicalIngredientId": null,
                "requiredAmount": 100,
                "fulfilledAmount": 0,
                "reservedAmount": 100,
                "unit": "g"
              }
            ]
            """;

        switch (scenario)
        {
            case "missing-committed-at":
                opCommittedAt = null;
                break;
            case "max-expected-version":
                expectedVersion = long.MaxValue;
                break;
            case "missing-mapping-event":
                includeEvent = false;
                break;
            case "extra-mapping-event":
                includeExtraEvent = true;
                break;
            case "wrong-event-package":
                eventPkg = otherPackageId;
                break;
            case "wrong-event-new-canonical":
                eventNewCanonical = canonicalOldId;
                break;
            case "missing-audit":
                includeAudit = false;
                break;
            case "wrong-audit-action":
                auditAction = "InventoryPackageUpdated";
                break;
            case "bad-schema-version":
                schemaVersion = 99;
                break;
            case "mismatched-event-id":
                auditEventId = Guid.NewGuid();
                break;
            case "mismatched-old-canonical":
                auditOldCanonical = null;
                break;
            case "negative-usage-count":
                updatedUsageCount = -1;
                break;
            case "duplicate-reservation-id":
                reservationsJson = $$"""
                    [
                      {
                        "reservationId": "{{resId}}",
                        "brewPlanId": "{{planId}}",
                        "planIngredientId": "{{planIngId}}",
                        "canonicalIngredientId": null,
                        "requiredAmount": 100,
                        "fulfilledAmount": 0,
                        "reservedAmount": 100,
                        "unit": "g"
                      },
                      {
                        "reservationId": "{{resId}}",
                        "brewPlanId": "{{planId}}",
                        "planIngredientId": "{{planIngId}}",
                        "canonicalIngredientId": null,
                        "requiredAmount": 100,
                        "fulfilledAmount": 0,
                        "reservedAmount": 100,
                        "unit": "g"
                      }
                    ]
                    """;
                break;
            case "invalid-reservation-accounting":
                reservationsJson = $$"""
                    [
                      {
                        "reservationId": "{{resId}}",
                        "brewPlanId": "{{planId}}",
                        "planIngredientId": "{{planIngId}}",
                        "canonicalIngredientId": null,
                        "requiredAmount": 50,
                        "fulfilledAmount": 30,
                        "reservedAmount": 30,
                        "unit": "g"
                      }
                    ]
                    """;
                break;
            case "fractional-each-reservation":
                reservationsJson = $$"""
                    [
                      {
                        "reservationId": "{{resId}}",
                        "brewPlanId": "{{planId}}",
                        "planIngredientId": "{{planIngId}}",
                        "canonicalIngredientId": null,
                        "requiredAmount": 1.5,
                        "fulfilledAmount": 0,
                        "reservedAmount": 1.5,
                        "unit": "each"
                      }
                    ]
                    """;
                break;
            case "invalid-resolved-kind":
                resolvedKind = "hop";
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scenario));
        }

        var oldCanonJson = auditOldCanonical is null ? "null" : $"\"{auditOldCanonical}\"";
        var prevNameJson = auditOldCanonical is null ? "null" : "\"Old Hop\"";
        var auditJson = $$"""
            {
              "schemaVersion": {{schemaVersion}},
              "mappingEventId": "{{auditEventId}}",
              "previousCanonicalIngredientId": {{oldCanonJson}},
              "previousCanonicalName": {{prevNameJson}},
              "newCanonicalIngredientId": "{{canonicalNewId}}",
              "newCanonicalName": "Simcoe",
              "previousIngredientKind": "Other",
              "resolvedIngredientKind": "{{resolvedKind}}",
              "updatedUsageCount": {{updatedUsageCount}},
              "affectedReservations": {{reservationsJson}}
            }
            """;

        var uow = new RepositoryTestUnitOfWork();
        uow.RegisterTable([
            new DomainOperationRow
            {
                Id = opId,
                UserId = ownerId,
                Kind = "MapInventoryPackageCanonical",
                IdempotencyKey = "map-bad",
                RequestHash = validRequestHash,
                Status = "Committed",
                CommittedAt = opCommittedAt,
                CreatedAt = committedAt,
                UpdatedAt = committedAt,
                ConcurrencyVersion = 1L,
            },
        ]);

        List<InventoryMappingEventRow> events = [];
        if (includeEvent)
        {
            events.Add(
                new InventoryMappingEventRow
                {
                    Id = eventId,
                    UserId = ownerId,
                    InventoryItemId = eventPkg,
                    OldCanonicalId = canonicalOldId,
                    NewCanonicalId = eventNewCanonical,
                    OperationId = opId,
                    CreatedAt = committedAt,
                }
            );
        }

        if (includeExtraEvent)
        {
            events.Add(
                new InventoryMappingEventRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    InventoryItemId = packageId,
                    OldCanonicalId = canonicalOldId,
                    NewCanonicalId = canonicalNewId,
                    OperationId = opId,
                    CreatedAt = committedAt,
                }
            );
        }

        uow.RegisterTable(events);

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
            .MapPackageToCanonicalAsync(
                ownerId,
                new PreparedInventoryPackageMapping(
                    "map-bad",
                    validRequestHash,
                    packageId,
                    canonicalNewId,
                    expectedVersion
                )
            );

        Assert.Equal(
            new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey"),
            result.Error
        );
    }

    private static InventoryMappingRepository CreateRepository(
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
        return new InventoryMappingRepository(uow, dbContext, new FixedTimeProvider(utcNow));
    }

    private static CanonicalIngredientRow CreateCanonical(
        Guid id,
        string kind,
        string name,
        bool isActive
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        return new CanonicalIngredientRow
        {
            Id = id,
            CanonicalKey = $"key.{id:N}",
            Kind = kind,
            Name = name,
            Aliases = [],
            IsActive = isActive,
            DefaultStockMode = "Tracked",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
    }

    private static InventoryItemRow CreatePackage(
        Guid id,
        Guid owner,
        Guid? canonicalId = null,
        string? ingredientKind = null,
        string originalName = "Unknown Hop",
        decimal? alphaAcidPercent = null,
        decimal currentAmount = 100m,
        DateTimeOffset? archivedAt = null,
        long concurrencyVersion = 1L
    )
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        return new InventoryItemRow
        {
            Id = id,
            UserId = owner,
            CanonicalIngredientId = canonicalId,
            OriginalName = originalName,
            InitialAmount = 100m,
            InitialUnit = "g",
            CurrentAmount = currentAmount,
            IngredientKind = ingredientKind,
            AlphaAcidPercent = alphaAcidPercent,
            PackageState = "Open",
            ArchivedAt = archivedAt,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = concurrencyVersion,
        };
    }

    private static BrewIngredientUsageRow CreateUsage(Guid owner, Guid itemId, Guid? canonicalId)
    {
        var now = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);
        return new BrewIngredientUsageRow
        {
            Id = Guid.NewGuid(),
            UserId = owner,
            BrewSessionId = Guid.NewGuid(),
            BrewPlanId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            InventoryItemId = itemId,
            CanonicalIngredientId = canonicalId,
            StockMode = "Tracked",
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
    }

    private static InventoryReservationRow CreateReservation(
        Guid owner,
        Guid? itemId,
        Guid? canonicalId,
        string status,
        decimal requiredAmount,
        decimal fulfilledAmount,
        decimal reservedAmount,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = owner,
            BrewPlanId = Guid.NewGuid(),
            PlanIngredientId = Guid.NewGuid(),
            PlanRevisionId = Guid.NewGuid(),
            InventoryItemId = itemId,
            CanonicalIngredientId = canonicalId,
            RequiredAmount = requiredAmount,
            RequiredUnit = "g",
            FulfilledAmount = fulfilledAmount,
            ReservedAmount = reservedAmount,
            Status = status,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            ConcurrencyVersion = 1L,
        };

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

    private sealed class AuditCapturingUnitOfWork : IUnitOfWork
    {
        private readonly RepositoryTestUnitOfWork inner = new();
        private readonly List<string> capturedAuditJson = [];

        public IReadOnlyList<object> AddedEntities => this.inner.AddedEntities;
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
