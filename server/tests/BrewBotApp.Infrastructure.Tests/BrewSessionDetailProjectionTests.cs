using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Tests.Repositories;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class BrewSessionDetailProjectionTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherOwnerId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid planId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid otherPlanId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid planRevisionId = Guid.Parse(
        "55555555-5555-5555-5555-555555555555"
    );
    private static readonly Guid otherPlanRevisionId = Guid.Parse(
        "66666666-6666-6666-6666-666666666666"
    );
    private static readonly Guid sessionId = Guid.Parse("77777777-7777-7777-7777-777777777777");
    private static readonly Guid otherSessionId = Guid.Parse(
        "88888888-8888-8888-8888-888888888888"
    );
    private static readonly Guid usageId1 = Guid.Parse("99999999-0000-0000-0000-000000000001");
    private static readonly Guid usageId2 = Guid.Parse("99999999-0000-0000-0000-000000000002");
    private static readonly Guid usageId3 = Guid.Parse("99999999-0000-0000-0000-000000000003");
    private static readonly Guid usageId4 = Guid.Parse("99999999-0000-0000-0000-000000000004");
    private static readonly Guid usageId5 = Guid.Parse("99999999-0000-0000-0000-000000000005");
    private static readonly Guid usageId6 = Guid.Parse("99999999-0000-0000-0000-000000000006");
    private static readonly Guid usageId7 = Guid.Parse("99999999-0000-0000-0000-000000000007");
    private static readonly Guid revisionId1 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid revisionId2 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly Guid revisionId3 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000003");
    private static readonly Guid revisionId4 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000004");
    private static readonly Guid revisionId5 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000005");
    private static readonly Guid revisionId6 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000006");
    private static readonly Guid revisionId7 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000007");
    private static readonly Guid stepId1 = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000001");
    private static readonly Guid stepId2 = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000002");
    private static readonly Guid stepId3 = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000003");
    private static readonly Guid stepId5 = Guid.Parse("bbbbbbbb-0000-0000-0000-000000000005");
    private static readonly Guid planIngredientId = Guid.Parse(
        "cccccccc-0000-0000-0000-000000000001"
    );
    private static readonly Guid inventoryItemId = Guid.Parse(
        "dddddddd-0000-0000-0000-000000000001"
    );
    private static readonly Guid canonicalId = Guid.Parse("eeeeeeee-0000-0000-0000-000000000001");
    private static readonly Guid planStepId = Guid.Parse("ffffffff-0000-0000-0000-000000000001");
    private static readonly DateTimeOffset baseTime = new(2026, 10, 13, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData("missing")]
    [InlineData("empty-plan")]
    [InlineData("empty-revision")]
    [InlineData("different-id")]
    [InlineData("different-owner")]
    [InlineData("different-plan")]
    [InlineData("zero-number")]
    [InlineData("negative-number")]
    [InlineData("blank-snapshot")]
    public void Invalid_frozen_plan_reference_returns_invalid_data_on_plan_revision_id(
        string defect
    )
    {
        var frozenRevision =
            defect == "missing"
                ? null
                : CreateValidFrozenRevision() with
                {
                    Id = defect == "different-id" ? otherPlanRevisionId : planRevisionId,
                    OwnerId = defect == "different-owner" ? otherOwnerId : ownerId,
                    PlanId = defect == "different-plan" ? otherPlanId : planId,
                    RevisionNumber =
                        defect == "zero-number" ? 0
                        : defect == "negative-number" ? -1
                        : 2,
                    NameSnapshot = defect == "blank-snapshot" ? "   " : "Saved Revision",
                };
        var root = CreateValidRoot(frozenRevision) with
        {
            BrewPlanId = defect == "empty-plan" ? Guid.Empty : planId,
            PlanRevisionId = defect == "empty-revision" ? Guid.Empty : planRevisionId,
        };

        var rootError = BrewSessionDetailProjection.ValidateRoot(ownerId, sessionId, root);
        var buildResult = BrewSessionDetailProjection.BuildDetails(
            ownerId,
            sessionId,
            root,
            [],
            []
        );

        Assert.Equal(new QueryError(QueryFailureKind.InvalidData, "PlanRevisionId"), rootError);
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidData, "PlanRevisionId"),
            buildResult.Error
        );
    }

    [Theory]
    [InlineData("empty-pointer", false)]
    [InlineData("missing", false)]
    [InlineData("different-id", false)]
    [InlineData("different-id", true)]
    [InlineData("foreign-owner", false)]
    [InlineData("foreign-owner", true)]
    [InlineData("other-usage", false)]
    [InlineData("other-usage", true)]
    [InlineData("other-session", false)]
    [InlineData("other-session", true)]
    [InlineData("zero-revision-number", false)]
    [InlineData("unset-pointer-with-revision", false)]
    public void Broken_usage_pointer_is_validated_before_void_exclusion_without_partial_results(
        string defect,
        bool isVoid
    )
    {
        var validUsage = CreateUsage(
            usageId1,
            revisionId1,
            CreateUsageRevision(usageId1, revisionId1, baseTime.AddMinutes(10))
        );
        var revision = defect is "empty-pointer" or "missing"
            ? null
            : CreateUsageRevision(usageId2, revisionId2, baseTime.AddMinutes(12)) with
            {
                Id = defect == "different-id" ? revisionId3 : revisionId2,
                OwnerId = defect == "foreign-owner" ? otherOwnerId : ownerId,
                UsageId = defect == "other-usage" ? usageId3 : usageId2,
                SessionId = defect == "other-session" ? otherSessionId : sessionId,
                RevisionNumber = defect == "zero-revision-number" ? 0 : 1,
                IsVoid = isVoid,
            };
        var brokenUsage = new BrewSessionUsageContext
        {
            UsageId = usageId2,
            OwnerId = ownerId,
            SessionId = sessionId,
            PlanId = planId,
            PlanRevisionId = planRevisionId,
            StockMode = "AssumedAvailable",
            CurrentRevisionId = defect switch
            {
                "empty-pointer" => Guid.Empty,
                "unset-pointer-with-revision" => null,
                _ => revisionId2,
            },
            Revision = revision,
        };

        var result = BrewSessionDetailProjection.BuildDetails(
            ownerId,
            sessionId,
            CreateValidRoot(CreateValidFrozenRevision()),
            [validUsage, brokenUsage],
            []
        );

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId"),
            result.Error
        );
    }

    [Fact]
    public void Build_details_orders_usages_by_occurred_at_nulls_last_then_usage_id_and_orders_steps()
    {
        var offsetSameInstant = new DateTimeOffset(2026, 10, 13, 11, 10, 0, TimeSpan.FromHours(2));
        var usages = new[]
        {
            // Unset pointer -> omitted
            CreateUsage(usageId1, null, null),
            // Null occurred_at with smallest non-excluded UsageId -> must still come after non-nulls
            CreateUsage(usageId2, revisionId2, CreateUsageRevision(usageId2, revisionId2, null)),
            // Valid voided usage with earliest time -> omitted
            CreateUsage(
                usageId3,
                revisionId3,
                CreateUsageRevision(usageId3, revisionId3, baseTime.AddMinutes(5)) with
                {
                    IsVoid = true,
                    Amount = 0m,
                }
            ),
            // Latest non-null occurred_at
            CreateUsage(
                usageId4,
                revisionId4,
                CreateUsageRevision(usageId4, revisionId4, baseTime.AddMinutes(20))
            ),
            // Tied earlier occurred_at, larger UsageId
            CreateUsage(
                usageId6,
                revisionId6,
                CreateUsageRevision(usageId6, revisionId6, offsetSameInstant)
            ),
            // Tied earlier occurred_at, smaller UsageId
            CreateUsage(
                usageId5,
                revisionId5,
                CreateUsageRevision(usageId5, revisionId5, baseTime.AddMinutes(10))
            ),
            // Second null occurred_at with larger UsageId -> must be last
            CreateUsage(usageId7, revisionId7, CreateUsageRevision(usageId7, revisionId7, null)),
        };

        var steps = new[]
        {
            CreateStep(stepId1, position: 2),
            CreateStep(stepId3, position: 1),
            CreateStep(stepId2, position: 1),
            CreateStep(stepId5, position: 0),
        };

        var result = BrewSessionDetailProjection.BuildDetails(
            ownerId,
            sessionId,
            CreateValidRoot(CreateValidFrozenRevision()) with
            {
                Name = "Custom Batch Name",
                CompletedAt = baseTime.AddMinutes(90),
                ArchivedAt = baseTime.AddDays(1),
                RemindersEnabled = false,
                InternalNotes = "Private brew log note",
                PublicNotes = "Shareable tasting note",
            },
            usages,
            steps
        );

        Assert.True(result.IsSuccess);
        var details = result.Value!;
        Assert.Equal("Custom Batch Name", details.Metadata.Name);
        Assert.Equal(baseTime.AddMinutes(90), details.Metadata.CompletedAt);
        Assert.Equal(baseTime.AddDays(1), details.Metadata.ArchivedAt);
        Assert.False(details.RemindersEnabled);
        Assert.Equal("Private brew log note", details.InternalNotes);
        Assert.Equal("Shareable tasting note", details.PublicNotes);
        Assert.Equal(
            new[] { usageId5, usageId6, usageId4, usageId2, usageId7 },
            details.ActualIngredients.Select(item => item.UsageId)
        );
        Assert.Equal(
            new[] { stepId5, stepId2, stepId3, stepId1 },
            details.ActualSteps.Select(step => step.StepId)
        );
    }

    [Fact]
    public void Build_details_preserves_all_actual_ingredient_and_step_fields_including_zero()
    {
        var usage = new BrewSessionUsageContext
        {
            UsageId = usageId1,
            OwnerId = ownerId,
            SessionId = sessionId,
            PlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanIngredientId = planIngredientId,
            InventoryItemId = inventoryItemId,
            StockMode = "Tracked",
            CurrentRevisionId = revisionId1,
            Revision = new BrewSessionUsageRevisionContext
            {
                Id = revisionId1,
                OwnerId = ownerId,
                UsageId = usageId1,
                SessionId = sessionId,
                RevisionNumber = 3,
                IsVoid = false,
                OriginalName = "Hallertau Mittelfrüh",
                CanonicalAtUseId = canonicalId,
                Amount = 42.5m,
                Unit = "g",
                IngredientKind = "Hop",
                ManufacturerName = "Bavaria Hops",
                CountryOfOrigin = "Germany",
                Form = "Pellet",
                CropYear = 2025,
                AlphaAcidPercent = 0m,
                ColorEbc = 0m,
                ExtractPercent = 78.5m,
                ExtractBasis = "AsIs",
                MoisturePercent = 8.1m,
                ConcentrationPercent = 99.5m,
                ConcentrationBasis = "MassFraction",
                DensityGPerMl = 1.05m,
                GrainState = "Whole",
                OccurredAt = baseTime.AddMinutes(30),
                CreatedAt = baseTime.AddMinutes(31),
                Notes = "Late kettle addition",
            },
        };
        var step = new BrewSessionStepContext
        {
            StepId = stepId1,
            OwnerId = ownerId,
            SessionId = sessionId,
            PlanId = planId,
            PlanRevisionId = planRevisionId,
            PlanStepId = planStepId,
            ParentStepId = stepId2,
            Kind = "Timed",
            NameSnapshot = "Boil 60m",
            Position = 1,
            Status = "Completed",
            EstimatedStartAt = baseTime.AddMinutes(10),
            EstimatedEndAt = baseTime.AddMinutes(70),
            ActualStartAt = baseTime.AddMinutes(12),
            ActualEndAt = baseTime.AddMinutes(72),
            ConfirmedAt = baseTime.AddMinutes(73),
            Notes = "Rolling boil achieved",
        };

        var result = BrewSessionDetailProjection.BuildDetails(
            ownerId,
            sessionId,
            CreateValidRoot(CreateValidFrozenRevision()),
            [usage],
            [step]
        );

        Assert.True(result.IsSuccess);
        var details = result.Value!;
        Assert.Equal(
            new BrewSessionActualIngredient(
                usageId1,
                revisionId1,
                3,
                planIngredientId,
                inventoryItemId,
                "Tracked",
                "Hallertau Mittelfrüh",
                canonicalId,
                42.5m,
                "g",
                "Hop",
                "Bavaria Hops",
                "Germany",
                "Pellet",
                2025,
                0m,
                0m,
                78.5m,
                "AsIs",
                8.1m,
                99.5m,
                "MassFraction",
                1.05m,
                "Whole",
                baseTime.AddMinutes(30),
                baseTime.AddMinutes(31),
                "Late kettle addition"
            ),
            Assert.Single(details.ActualIngredients)
        );
        Assert.Equal(
            new BrewSessionActualStep(
                stepId1,
                planStepId,
                stepId2,
                "Timed",
                "Boil 60m",
                1,
                "Completed",
                baseTime.AddMinutes(10),
                baseTime.AddMinutes(70),
                baseTime.AddMinutes(12),
                baseTime.AddMinutes(72),
                baseTime.AddMinutes(73),
                "Rolling boil achieved"
            ),
            Assert.Single(details.ActualSteps)
        );
    }

    [Fact]
    public async Task Repository_uses_saved_revision_ids_when_higher_revisions_exist()
    {
        var unitOfWork = new RepositoryTestUnitOfWork();
        var laterPlanRevision = CreatePlanRevisionRow();
        laterPlanRevision.Id = otherPlanRevisionId;
        laterPlanRevision.RevisionNumber = 3;
        laterPlanRevision.NameSnapshot = "Later plan revision";
        unitOfWork.RegisterTable([CreateSessionRow()]);
        unitOfWork.RegisterTable([laterPlanRevision, CreatePlanRevisionRow()]);
        unitOfWork.RegisterTable([
            new BrewIngredientUsageRow
            {
                Id = usageId1,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                StockMode = "AssumedAvailable",
                CurrentRevisionId = revisionId1,
            },
        ]);
        unitOfWork.RegisterTable([
            new BrewUsageRevisionRow
            {
                Id = revisionId2,
                UserId = ownerId,
                UsageId = usageId1,
                BrewSessionId = sessionId,
                RevisionNumber = 2,
                OriginalName = "Later usage revision",
                Amount = 35m,
                Unit = "g",
                CreatedAt = baseTime.AddMinutes(20),
            },
            new BrewUsageRevisionRow
            {
                Id = revisionId1,
                UserId = ownerId,
                UsageId = usageId1,
                BrewSessionId = sessionId,
                RevisionNumber = 1,
                OriginalName = "Selected usage revision",
                Amount = 12m,
                Unit = "g",
                CreatedAt = baseTime.AddMinutes(10),
            },
        ]);
        unitOfWork.RegisterTable(Array.Empty<BrewSessionStepRow>());

        var repository = new BrewSessionRepository(unitOfWork);
        var result = await repository.GetSessionAsync(
            ownerId,
            new BrewSessionDetailsQuery(sessionId)
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var details = Assert.IsType<BrewSessionDetails>(result.Value);
        Assert.Equal(
            new BrewSessionFrozenPlanReference(planId, planRevisionId, 2, "Saved Revision"),
            details.FrozenPlanReference
        );
        var usage = Assert.Single(details.ActualIngredients);
        Assert.Equal(revisionId1, usage.RevisionId);
        Assert.Equal("Selected usage revision", usage.OriginalName);
        Assert.Equal(12m, usage.Amount);
    }

    [Theory]
    [InlineData("missing-revision")]
    [InlineData("foreign-revision")]
    [InlineData("other-usage-revision")]
    [InlineData("other-session-revision")]
    public async Task Repository_rejects_missing_or_mismatched_usage_revision_behind_non_null_pointer(
        string defect
    )
    {
        var unitOfWork = new RepositoryTestUnitOfWork();
        unitOfWork.RegisterTable([CreateSessionRow()]);
        unitOfWork.RegisterTable([CreatePlanRevisionRow()]);
        unitOfWork.RegisterTable([
            new BrewIngredientUsageRow
            {
                Id = usageId1,
                UserId = ownerId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                StockMode = "AssumedAvailable",
                CurrentRevisionId = revisionId1,
                CreatedAt = baseTime,
                UpdatedAt = baseTime,
                ConcurrencyVersion = 1L,
            },
        ]);
        unitOfWork.RegisterTable(
            defect == "missing-revision"
                ? Array.Empty<BrewUsageRevisionRow>()
                :
                [
                    new BrewUsageRevisionRow
                    {
                        Id = revisionId1,
                        UserId = defect == "foreign-revision" ? otherOwnerId : ownerId,
                        UsageId = defect == "other-usage-revision" ? usageId2 : usageId1,
                        BrewSessionId =
                            defect == "other-session-revision" ? otherSessionId : sessionId,
                        RevisionNumber = 1,
                        OperationId = Guid.NewGuid(),
                        OriginalName = "Mismatched pointer target",
                        Amount = 0m,
                        Unit = "g",
                        IsVoid = true,
                        CreatedAt = baseTime,
                    },
                ]
        );
        unitOfWork.RegisterTable(Array.Empty<BrewSessionStepRow>());

        var repository = new BrewSessionRepository(unitOfWork);
        var result = await repository.GetSessionAsync(
            ownerId,
            new BrewSessionDetailsQuery(sessionId)
        );

        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId"),
            result.Error
        );
    }

    [Fact]
    public async Task Repository_rejects_missing_frozen_plan_revision_and_guards_boundaries()
    {
        var unitOfWork = new RepositoryTestUnitOfWork();
        unitOfWork.RegisterTable([CreateSessionRow()]);
        unitOfWork.RegisterTable(Array.Empty<BrewPlanRevisionRow>());
        var repository = new BrewSessionRepository(unitOfWork);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.GetSessionAsync(Guid.Empty, new BrewSessionDetailsQuery(sessionId))
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repository.GetSessionAsync(ownerId, null!)
        );
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetSessionAsync(Guid.Empty, null!, cancelled.Token)
        );

        var result = await repository.GetSessionAsync(
            ownerId,
            new BrewSessionDetailsQuery(sessionId)
        );
        Assert.Equal(new QueryError(QueryFailureKind.InvalidData, "PlanRevisionId"), result.Error);
    }

    private static BrewSessionRow CreateSessionRow() =>
        new()
        {
            Id = sessionId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            Status = "Brewing",
            StartedAt = baseTime,
            RemindersEnabled = true,
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            ConcurrencyVersion = 1L,
        };

    private static BrewPlanRevisionRow CreatePlanRevisionRow() =>
        new()
        {
            Id = planRevisionId,
            UserId = ownerId,
            BrewPlanId = planId,
            SourceRecipeVersionId = Guid.NewGuid(),
            RevisionNumber = 2,
            NameSnapshot = "Saved Revision",
            OperationId = Guid.NewGuid(),
            CreatedAt = baseTime,
        };

    private static BrewSessionRootContext CreateValidRoot(
        BrewSessionFrozenRevisionContext? frozenRevision
    ) =>
        new()
        {
            BrewSessionId = sessionId,
            OwnerId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            Name = null,
            Status = "Brewing",
            StartedAt = baseTime,
            CompletedAt = null,
            CancelledAt = null,
            CreatedAt = baseTime,
            UpdatedAt = baseTime.AddMinutes(30),
            ArchivedAt = null,
            RemindersEnabled = true,
            InternalNotes = null,
            PublicNotes = null,
            FrozenRevision = frozenRevision,
        };

    private static BrewSessionFrozenRevisionContext CreateValidFrozenRevision() =>
        new()
        {
            Id = planRevisionId,
            OwnerId = ownerId,
            PlanId = planId,
            RevisionNumber = 2,
            NameSnapshot = "Saved Revision",
        };

    private static BrewSessionUsageContext CreateUsage(
        Guid usageId,
        Guid? currentRevisionId,
        BrewSessionUsageRevisionContext? revision
    ) =>
        new()
        {
            UsageId = usageId,
            OwnerId = ownerId,
            SessionId = sessionId,
            PlanId = planId,
            PlanRevisionId = planRevisionId,
            StockMode = "AssumedAvailable",
            CurrentRevisionId = currentRevisionId,
            Revision = revision,
        };

    private static BrewSessionUsageRevisionContext CreateUsageRevision(
        Guid usageId,
        Guid revisionId,
        DateTimeOffset? occurredAt
    ) =>
        new()
        {
            Id = revisionId,
            OwnerId = ownerId,
            UsageId = usageId,
            SessionId = sessionId,
            RevisionNumber = 1,
            IsVoid = false,
            OriginalName = "Saved Addition",
            Amount = 10m,
            Unit = "g",
            OccurredAt = occurredAt,
            CreatedAt = baseTime.AddMinutes(15),
        };

    private static BrewSessionStepContext CreateStep(Guid stepId, int position) =>
        new()
        {
            StepId = stepId,
            OwnerId = ownerId,
            SessionId = sessionId,
            PlanId = planId,
            PlanRevisionId = planRevisionId,
            Kind = "Timed",
            NameSnapshot = "Saved Step",
            Position = position,
            Status = "Pending",
        };
}
