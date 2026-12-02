using BrewBotApp.Application.BrewMeasurements.Models.Queries;
using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Infrastructure.Tests.Repositories;

namespace BrewBotApp.Infrastructure.Tests;

public sealed class BrewMeasurementProjectionTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid otherOwnerId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid planId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid planRevisionId = Guid.Parse(
        "44444444-4444-4444-4444-444444444444"
    );
    private static readonly Guid sessionId = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly Guid otherSessionId = Guid.Parse(
        "66666666-6666-6666-6666-666666666666"
    );
    private static readonly Guid measurementId1 = Guid.Parse(
        "77777777-0000-0000-0000-000000000001"
    );
    private static readonly Guid measurementId2 = Guid.Parse(
        "77777777-0000-0000-0000-000000000002"
    );
    private static readonly Guid measurementId3 = Guid.Parse(
        "77777777-0000-0000-0000-000000000003"
    );
    private static readonly Guid measurementId4 = Guid.Parse(
        "77777777-0000-0000-0000-000000000004"
    );
    private static readonly Guid measurementId5 = Guid.Parse(
        "77777777-0000-0000-0000-000000000005"
    );
    private static readonly Guid revisionId1 = Guid.Parse("88888888-0000-0000-0000-000000000001");
    private static readonly Guid revisionId2 = Guid.Parse("88888888-0000-0000-0000-000000000002");
    private static readonly Guid revisionId3 = Guid.Parse("88888888-0000-0000-0000-000000000003");
    private static readonly Guid revisionId4 = Guid.Parse("88888888-0000-0000-0000-000000000004");
    private static readonly Guid revisionId5 = Guid.Parse("88888888-0000-0000-0000-000000000005");
    private static readonly Guid correctionId1 = Guid.Parse("99999999-0000-0000-0000-000000000001");
    private static readonly Guid correctionId2 = Guid.Parse("99999999-0000-0000-0000-000000000002");
    private static readonly Guid correctionId3 = Guid.Parse("99999999-0000-0000-0000-000000000003");
    private static readonly Guid correctionId4 = Guid.Parse("99999999-0000-0000-0000-000000000004");
    private static readonly Guid selectionId1 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000001");
    private static readonly Guid selectionId2 = Guid.Parse("aaaaaaaa-0000-0000-0000-000000000002");
    private static readonly DateOnly d14 = new(2026, 10, 14);
    private static readonly DateOnly d15 = new(2026, 10, 15);
    private static readonly DateTimeOffset baseTime = new(2026, 10, 16, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Repository_orders_distinct_same_day_observed_at_with_offsets_and_nulls_last()
    {
        var unitOfWork = new RepositoryTestUnitOfWork();
        unitOfWork.RegisterTable([CreateSessionRow()]);
        unitOfWork.RegisterTable([
            CreateMeasurementRow(measurementId1, "Density", revisionId1),
            CreateMeasurementRow(measurementId2, "Density", revisionId2),
            CreateMeasurementRow(measurementId3, "Density", revisionId3),
            CreateMeasurementRow(measurementId4, "Density", revisionId4),
            CreateMeasurementRow(measurementId5, "Density", revisionId5),
        ]);
        unitOfWork.RegisterTable([
            // D14 14:00Z -> 2nd overall
            CreateRevisionRow(
                revisionId1,
                measurementId1,
                1,
                d14,
                new DateTimeOffset(2026, 10, 14, 14, 0, 0, TimeSpan.Zero)
            ),
            // D14 10:00+02:00 (08:00Z) -> 3rd overall
            CreateRevisionRow(
                revisionId2,
                measurementId2,
                1,
                d14,
                new DateTimeOffset(2026, 10, 14, 10, 0, 0, TimeSpan.FromHours(2))
            ),
            // D14 null -> 4th overall (ID 3 < ID 4)
            CreateRevisionRow(revisionId3, measurementId3, 1, d14, null),
            // D14 null -> 5th overall (ID 4 > ID 3)
            CreateRevisionRow(revisionId4, measurementId4, 1, d14, null),
            // D15 null -> 1st overall (ObservedOn DESC dominates)
            CreateRevisionRow(revisionId5, measurementId5, 1, d15, null),
        ]);
        unitOfWork.RegisterTable(Array.Empty<MeasurementCorrectionRow>());
        unitOfWork.RegisterTable(Array.Empty<BrewMeasurementSelectionRow>());

        var repository = new BrewMeasurementRepository(unitOfWork);
        var result = await repository.ListMeasurementsAsync(
            ownerId,
            new BrewMeasurementListQuery(sessionId)
        );

        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        var page = result.Value!;
        Assert.Equal(5, page.TotalRows);
        Assert.False(page.HasMore);
        Assert.Equal(
            [measurementId5, measurementId1, measurementId2, measurementId3, measurementId4],
            page.Items.Select(x => x.MeasurementId)
        );
    }

    [Fact]
    public async Task Repository_handles_multi_role_selection_and_ordinal_correction_sorting()
    {
        var unitOfWork = new RepositoryTestUnitOfWork();
        unitOfWork.RegisterTable([CreateSessionRow()]);
        unitOfWork.RegisterTable([CreateMeasurementRow(measurementId1, "Density", revisionId1)]);
        unitOfWork.RegisterTable([
            CreateRevisionRow(
                revisionId1,
                measurementId1,
                1,
                d14,
                null,
                rawValue: 0m,
                rawUnit: "C"
            ),
        ]);
        unitOfWork.RegisterTable([
            // Later CreatedAt -> last
            CreateCorrectionRow(
                correctionId1,
                revisionId1,
                "a-formula",
                "1",
                baseTime.AddMinutes(2)
            ),
            // Same CreatedAt, lowercase 'a' sorts AFTER uppercase 'B' in ordinal order
            CreateCorrectionRow(
                correctionId2,
                revisionId1,
                "a-formula",
                "2",
                baseTime.AddMinutes(1)
            ),
            // Same CreatedAt, 'B-formula', '2' sorts AFTER '10' in ordinal string order
            CreateCorrectionRow(
                correctionId3,
                revisionId1,
                "B-formula",
                "2",
                baseTime.AddMinutes(1)
            ),
            CreateCorrectionRow(
                correctionId4,
                revisionId1,
                "B-formula",
                "10",
                baseTime.AddMinutes(1)
            ),
        ]);
        unitOfWork.RegisterTable([
            CreateSelectionRow(selectionId1, measurementId1, "PreBoilVolume"),
            CreateSelectionRow(selectionId2, measurementId1, "OG"),
        ]);

        var repository = new BrewMeasurementRepository(unitOfWork);
        var listResult = await repository.ListMeasurementsAsync(
            ownerId,
            new BrewMeasurementListQuery(sessionId)
        );

        Assert.True(listResult.IsSuccess);
        var page = listResult.Value!;
        Assert.Equal(1, page.TotalRows);
        var item = Assert.Single(page.Items);
        Assert.Equal(0m, item.CurrentRevision.RawValue);
        Assert.Equal(["OG", "PreBoilVolume"], item.SelectedRoles);
        Assert.Equal(
            [correctionId4, correctionId3, correctionId2, correctionId1],
            item.CurrentRevision.Corrections.Select(c => c.CorrectionId)
        );

        var detailResult = await repository.GetMeasurementAsync(
            ownerId,
            new BrewMeasurementDetailsQuery(sessionId, measurementId1)
        );
        Assert.True(detailResult.IsSuccess);
        var details = detailResult.Value!;
        Assert.Equal(["OG", "PreBoilVolume"], details.Selections.Select(s => s.Role));
        Assert.Equal(
            [correctionId4, correctionId3, correctionId2, correctionId1],
            details.CurrentRevision.Corrections.Select(c => c.CorrectionId)
        );
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("empty-pointer")]
    [InlineData("foreign-owner")]
    [InlineData("other-session")]
    [InlineData("other-measurement")]
    [InlineData("zero-revision-number")]
    public async Task List_gate_rejects_broken_non_null_pointer_across_filters_and_offsets_while_allowing_unset(
        string defect
    )
    {
        var unitOfWork = new RepositoryTestUnitOfWork();
        unitOfWork.RegisterTable([CreateSessionRow()]);
        unitOfWork.RegisterTable([
            CreateMeasurementRow(measurementId1, "Density", revisionId1),
            // Unset header must be allowed and ignored by integrity gate
            CreateMeasurementRow(measurementId2, "Other", null),
            CreateMeasurementRow(
                measurementId3,
                "Density",
                defect == "empty-pointer" ? Guid.Empty : revisionId3
            ),
        ]);

        var revisions = new List<MeasurementRevisionRow>
        {
            CreateRevisionRow(revisionId1, measurementId1, 1, d14, null),
        };
        if (defect is not "missing" and not "empty-pointer")
        {
            revisions.Add(
                CreateRevisionRow(
                    revisionId3,
                    defect == "other-measurement" ? measurementId1 : measurementId3,
                    defect == "zero-revision-number" ? 0 : 1,
                    d14,
                    null,
                    userId: defect == "foreign-owner" ? otherOwnerId : ownerId,
                    brewSessionId: defect == "other-session" ? otherSessionId : sessionId,
                    isVoid: true
                )
            );
        }

        unitOfWork.RegisterTable(revisions);
        unitOfWork.RegisterTable(Array.Empty<MeasurementCorrectionRow>());
        unitOfWork.RegisterTable(Array.Empty<BrewMeasurementSelectionRow>());

        var repository = new BrewMeasurementRepository(unitOfWork);
        var result = await repository.ListMeasurementsAsync(
            ownerId,
            new BrewMeasurementListQuery(
                sessionId,
                Kind: "PH",
                Stage: "Mash",
                ObservedFrom: d15,
                ObservedThrough: d15,
                Offset: 50,
                Limit: 10
            )
        );

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId"),
            result.Error
        );
    }

    [Theory]
    [InlineData("empty-pointer", false)]
    [InlineData("missing", false)]
    [InlineData("different-id", false)]
    [InlineData("different-id", true)]
    [InlineData("foreign-owner", false)]
    [InlineData("foreign-owner", true)]
    [InlineData("other-session", false)]
    [InlineData("other-session", true)]
    [InlineData("other-measurement", false)]
    [InlineData("other-measurement", true)]
    [InlineData("zero-revision-number", false)]
    [InlineData("unset-with-revision", false)]
    public void Validate_detail_root_checks_broken_pointer_before_void_filtering(
        string defect,
        bool isVoid
    )
    {
        var currentRevision = defect is "empty-pointer" or "missing"
            ? null
            : CreateRevisionContext(revisionId1, measurementId1, 1) with
            {
                Id = defect == "different-id" ? revisionId2 : revisionId1,
                OwnerId = defect == "foreign-owner" ? otherOwnerId : ownerId,
                BrewSessionId = defect == "other-session" ? otherSessionId : sessionId,
                MeasurementId = defect == "other-measurement" ? measurementId2 : measurementId1,
                RevisionNumber = defect == "zero-revision-number" ? 0 : 1,
                IsVoid = isVoid,
            };

        var root = new BrewMeasurementDetailRootContext
        {
            MeasurementId = measurementId1,
            OwnerId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Density",
            CurrentRevisionId = defect switch
            {
                "empty-pointer" => Guid.Empty,
                "unset-with-revision" => null,
                _ => revisionId1,
            },
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            CurrentRevision = currentRevision,
        };

        var errorResult = BrewMeasurementProjection.ValidateDetailRoot(
            ownerId,
            new BrewMeasurementDetailsQuery(sessionId, measurementId1),
            root
        );

        Assert.NotNull(errorResult);
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId"),
            errorResult!.Error
        );
    }

    [Theory]
    [InlineData("unset")]
    [InlineData("void")]
    public void Validate_detail_root_returns_not_found_for_unset_or_valid_void_pointer(string mode)
    {
        var root = new BrewMeasurementDetailRootContext
        {
            MeasurementId = measurementId1,
            OwnerId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Density",
            CurrentRevisionId = mode == "unset" ? null : revisionId1,
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            CurrentRevision =
                mode == "unset"
                    ? null
                    : CreateRevisionContext(revisionId1, measurementId1, 1) with
                    {
                        IsVoid = true,
                    },
        };

        var result = BrewMeasurementProjection.ValidateDetailRoot(
            ownerId,
            new BrewMeasurementDetailsQuery(sessionId, measurementId1),
            root
        );

        Assert.NotNull(result);
        Assert.Equal(new QueryError(QueryFailureKind.NotFound), result!.Error);
    }

    [Theory]
    [InlineData("missing-current-in-revisions")]
    [InlineData("wrong-owner-revision")]
    [InlineData("wrong-session-revision")]
    [InlineData("wrong-measurement-revision")]
    [InlineData("duplicate-revision-number")]
    [InlineData("zero-revision-number")]
    public void Build_details_returns_invalid_data_on_revisions_when_detail_assembly_is_unresolved(
        string defect
    )
    {
        var current = CreateRevisionContext(revisionId2, measurementId1, 2);
        var root = new BrewMeasurementDetailRootContext
        {
            MeasurementId = measurementId1,
            OwnerId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Density",
            CurrentRevisionId = revisionId2,
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            CurrentRevision = current,
        };

        var r1 = CreateRevisionContext(revisionId1, measurementId1, 1);
        IReadOnlyList<BrewMeasurementRevisionContext> revisions = defect switch
        {
            "missing-current-in-revisions" => [r1],
            "wrong-owner-revision" => [r1 with { OwnerId = otherOwnerId }, current],
            "wrong-session-revision" => [r1 with { BrewSessionId = otherSessionId }, current],
            "wrong-measurement-revision" => [r1 with { MeasurementId = measurementId2 }, current],
            "duplicate-revision-number" => [r1 with { RevisionNumber = 2 }, current],
            "zero-revision-number" => [r1 with { RevisionNumber = 0 }, current],
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };

        var result = BrewMeasurementProjection.BuildDetails(
            ownerId,
            new BrewMeasurementDetailsQuery(sessionId, measurementId1),
            root,
            revisions,
            [],
            []
        );

        Assert.False(result.IsSuccess);
        Assert.Null(result.Value);
        Assert.Equal(new QueryError(QueryFailureKind.InvalidData, "Revisions"), result.Error);
    }

    [Fact]
    public void Build_page_validates_current_revision_and_computes_overflow_safe_has_more()
    {
        var query = new BrewMeasurementListQuery(sessionId, Offset: int.MaxValue, Limit: 50);
        var validHeader = new BrewMeasurementListHeaderContext
        {
            MeasurementId = measurementId1,
            OwnerId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Density",
            CurrentRevisionId = revisionId1,
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            CurrentRevision = CreateRevisionContext(revisionId1, measurementId1, 1),
        };

        var overflowSafe = BrewMeasurementProjection.BuildPage(
            ownerId,
            query,
            totalRows: 1,
            [validHeader],
            [],
            []
        );
        Assert.True(overflowSafe.IsSuccess);
        Assert.False(overflowSafe.Value!.HasMore);

        var mismatchedHeader = validHeader with
        {
            CurrentRevision = validHeader.CurrentRevision with { MeasurementId = measurementId2 },
        };
        var invalidResult = BrewMeasurementProjection.BuildPage(
            ownerId,
            new BrewMeasurementListQuery(sessionId),
            totalRows: 1,
            [mismatchedHeader],
            [],
            []
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidData, "CurrentRevisionId"),
            invalidResult.Error
        );
    }

    [Fact]
    public async Task Repository_enforces_boundary_guards_before_persistence()
    {
        var repository = new BrewMeasurementRepository(new RepositoryTestUnitOfWork());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.ListMeasurementsAsync(Guid.Empty, new BrewMeasurementListQuery(sessionId))
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repository.ListMeasurementsAsync(ownerId, null!)
        );
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.GetMeasurementAsync(
                Guid.Empty,
                new BrewMeasurementDetailsQuery(sessionId, measurementId1)
            )
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repository.GetMeasurementAsync(ownerId, null!)
        );

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.ListMeasurementsAsync(Guid.Empty, null!, cancelled.Token)
        );
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetMeasurementAsync(Guid.Empty, null!, cancelled.Token)
        );
    }

    private static BrewSessionRow CreateSessionRow() =>
        new()
        {
            Id = sessionId,
            UserId = ownerId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            Status = "Fermenting",
            StartedAt = baseTime,
            RemindersEnabled = true,
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            ConcurrencyVersion = 1L,
        };

    private static BrewMeasurementRow CreateMeasurementRow(
        Guid id,
        string kind,
        Guid? currentRevisionId
    ) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            BrewSessionId = sessionId,
            Kind = kind,
            CurrentRevisionId = currentRevisionId,
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            ConcurrencyVersion = 1L,
        };

    private static MeasurementRevisionRow CreateRevisionRow(
        Guid id,
        Guid measurementId,
        int revisionNumber,
        DateOnly observedOn,
        DateTimeOffset? observedAt,
        decimal rawValue = 1.015m,
        string rawUnit = "SG",
        Guid? userId = null,
        Guid? brewSessionId = null,
        bool isVoid = false
    ) =>
        new()
        {
            Id = id,
            UserId = userId ?? ownerId,
            MeasurementId = measurementId,
            BrewSessionId = brewSessionId ?? sessionId,
            RevisionNumber = revisionNumber,
            OperationId = Guid.NewGuid(),
            RawValue = rawValue,
            RawUnit = rawUnit,
            Stage = "Fermentation",
            Method = "Hydrometer",
            ObservedOn = observedOn,
            ObservedAt = observedAt,
            ObservedTimeZone = "Europe/Minsk",
            TimePrecision = observedAt is null ? "Date" : "Instant",
            FermentationContext = "AlcoholPresent",
            IsVoid = isVoid,
            CreatedAt = baseTime,
        };

    private static MeasurementCorrectionRow CreateCorrectionRow(
        Guid id,
        Guid revisionId,
        string formulaKey,
        string formulaVersion,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            MeasurementRevisionId = revisionId,
            BrewSessionId = sessionId,
            FormulaKey = formulaKey,
            FormulaVersion = formulaVersion,
            State = "Calculated",
            CorrectedValue = 1.012m,
            CorrectedUnit = "SG",
            CreatedAt = createdAt,
        };

    private static BrewMeasurementSelectionRow CreateSelectionRow(
        Guid id,
        Guid measurementId,
        string role
    ) =>
        new()
        {
            Id = id,
            UserId = ownerId,
            BrewSessionId = sessionId,
            MeasurementId = measurementId,
            Role = role,
            OperationId = Guid.NewGuid(),
            CreatedAt = baseTime,
            UpdatedAt = baseTime,
            ConcurrencyVersion = 1L,
        };

    private static BrewMeasurementRevisionContext CreateRevisionContext(
        Guid id,
        Guid measurementId,
        int revisionNumber
    ) =>
        new()
        {
            Id = id,
            OwnerId = ownerId,
            BrewSessionId = sessionId,
            MeasurementId = measurementId,
            RevisionNumber = revisionNumber,
            RawValue = 1.015m,
            RawUnit = "SG",
            Stage = "Fermentation",
            Method = "Hydrometer",
            ObservedOn = d14,
            ObservedAt = null,
            ObservedTimeZone = "Europe/Minsk",
            TimePrecision = "Date",
            FermentationContext = "AlcoholPresent",
            IsVoid = false,
            CreatedAt = baseTime,
        };
}
