using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Common.Validation;
using BrewBotApp.Application.Equipment.Models.Queries;
using BrewBotApp.Application.Equipment.Queries;
using Xunit;

namespace BrewBotApp.Application.Tests.Equipment;

public sealed class EquipmentQueriesTests
{
    private static readonly Guid ownerId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    private static readonly Guid equipmentId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancellation_precedes_authentication_and_validation(bool detail)
    {
        var actor = new EquipmentActorFake(Guid.Empty);
        var repository = new EquipmentRepositoryFake();
        var queries = Create(repository, actor);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        if (detail)
        {
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                queries.GetEquipmentAsync(null!, cancellation.Token)
            );
        }
        else
        {
            await Assert.ThrowsAsync<OperationCanceledException>(() =>
                queries.ListEquipmentAsync(null!, cancellation.Token)
            );
        }
        Assert.Equal(0, repository.CallCount);
        Assert.Equal(0, actor.ReadCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Authentication_precedes_invalid_request(bool detail)
    {
        var repository = new EquipmentRepositoryFake();
        var queries = Create(repository, new EquipmentActorFake(Guid.Empty));
        var error = detail
            ? (await queries.GetEquipmentAsync(new EquipmentDetailsQuery(Guid.Empty))).Error
            : (await queries.ListEquipmentAsync(new EquipmentListQuery(Offset: -1))).Error;

        Assert.NotNull(error);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, error.Kind);
        Assert.Equal(0, repository.CallCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Null_request_is_invalid_without_repository_access(bool detail)
    {
        var repository = new EquipmentRepositoryFake();
        var queries = Create(repository);
        var error = detail
            ? (await queries.GetEquipmentAsync(null!)).Error
            : (await queries.ListEquipmentAsync(null!)).Error;

        Assert.NotNull(error);
        Assert.Equal(QueryFailureKind.InvalidRequest, error.Kind);
        Assert.Equal("query", error.Field);
        Assert.Equal(0, repository.CallCount);
    }

    [Fact]
    public async Task Empty_equipment_id_is_invalid_without_repository_access()
    {
        var repository = new EquipmentRepositoryFake();
        var result = await Create(repository)
            .GetEquipmentAsync(new EquipmentDetailsQuery(Guid.Empty));

        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("EquipmentId", result.Error.Field);
        Assert.Equal(0, repository.CallCount);
    }

    [Theory]
    [InlineData(-1, 0, 201, "bad", "bad", "Offset")]
    [InlineData(0, 0, 201, "bad", "bad", "Limit")]
    [InlineData(0, 201, 201, "bad", "bad", "Limit")]
    [InlineData(0, 1, 201, "bad", "bad", "Text")]
    [InlineData(0, 1, 200, "bad", "bad", "Kind")]
    [InlineData(0, 1, 200, "Kettle", "bad", "OperationalStatus")]
    public async Task List_validation_has_documented_precedence(
        int offset,
        int limit,
        int textLength,
        string kind,
        string status,
        string expectedField
    )
    {
        var repository = new EquipmentRepositoryFake();
        var query = new EquipmentListQuery(
            "  " + new string('x', textLength) + "  ",
            kind,
            status,
            Offset: offset,
            Limit: limit
        );
        var result = await Create(repository).ListEquipmentAsync(query);

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(expectedField, result.Error.Field);
        Assert.Equal(0, repository.CallCount);
    }

    [Theory]
    [InlineData(" kettle ", "Kettle")]
    [InlineData("FERMENTER", "Fermenter")]
    [InlineData(" mill ", "Mill")]
    [InlineData("CHILLER", "Chiller")]
    [InlineData("temperaturecontroller", "TemperatureController")]
    [InlineData(" measuringdevice ", "MeasuringDevice")]
    [InlineData("OTHER", "Other")]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    public async Task All_supported_kinds_are_normalized(string? input, string? expected)
    {
        var repository = new EquipmentRepositoryFake();
        var result = await Create(repository)
            .ListEquipmentAsync(new EquipmentListQuery(Kind: input));

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, repository.ListQuery!.Kind);
        Assert.Equal(1, repository.CallCount);
    }

    [Theory]
    [InlineData(" unknown ", "Unknown")]
    [InlineData("SERVICEABLE", "Serviceable")]
    [InlineData(" faulty ", "Faulty")]
    [InlineData("maintenance", "Maintenance")]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    public async Task All_supported_statuses_are_normalized(string? input, string? expected)
    {
        var repository = new EquipmentRepositoryFake();
        var result = await Create(repository)
            .ListEquipmentAsync(new EquipmentListQuery(OperationalStatus: input));

        Assert.True(result.IsSuccess);
        Assert.Equal(expected, repository.ListQuery!.OperationalStatus);
    }

    [Theory]
    [InlineData("Active", null, "Kind")]
    [InlineData("AllInOne", null, "Kind")]
    [InlineData("Kettle,Fermenter", null, "Kind")]
    [InlineData("%", null, "Kind")]
    [InlineData(null, "Archived", "OperationalStatus")]
    [InlineData(null, "Active", "OperationalStatus")]
    [InlineData(null, "Unknown,Faulty", "OperationalStatus")]
    public async Task Unknown_or_multi_value_filters_are_rejected(
        string? kind,
        string? status,
        string field
    )
    {
        var repository = new EquipmentRepositoryFake();
        var result = await Create(repository)
            .ListEquipmentAsync(new EquipmentListQuery(Kind: kind, OperationalStatus: status));

        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal(field, result.Error.Field);
        Assert.Equal(0, repository.CallCount);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("   ", null)]
    [InlineData("  kettle_%!\\  ", "kettle_%!\\")]
    public async Task Text_normalization_preserves_literal_characters_and_detaches_query(
        string? input,
        string? expected
    )
    {
        var repository = new EquipmentRepositoryFake();
        var actor = new EquipmentActorFake(ownerId);
        var query = new EquipmentListQuery(input, " kettle ", " UNKNOWN ", true, 7, 200);
        using var cancellation = new CancellationTokenSource();

        var result = await Create(repository, actor).ListEquipmentAsync(query, cancellation.Token);

        Assert.True(result.IsSuccess);
        Assert.NotSame(query, repository.ListQuery);
        Assert.Equal(input, query.Text);
        Assert.Equal(expected, repository.ListQuery!.Text);
        Assert.Equal("Kettle", repository.ListQuery.Kind);
        Assert.Equal("Unknown", repository.ListQuery.OperationalStatus);
        Assert.True(repository.ListQuery.IncludeArchived);
        Assert.Equal(7, repository.ListQuery.Offset);
        Assert.Equal(200, repository.ListQuery.Limit);
        Assert.Equal(ownerId, repository.OwnerId);
        Assert.Equal(cancellation.Token, repository.Token);
        Assert.Equal(1, actor.ReadCount);
        Assert.Equal(1, repository.CallCount);
    }

    [Fact]
    public async Task Text_boundary_uses_trimmed_length()
    {
        var repository = new EquipmentRepositoryFake();
        var result = await Create(repository)
            .ListEquipmentAsync(new EquipmentListQuery(Text: "  " + new string('x', 200) + "  "));

        Assert.True(result.IsSuccess);
        Assert.Equal(200, repository.ListQuery!.Text!.Length);
    }

    [Fact]
    public async Task Authenticated_detail_forwards_only_trusted_actor_id_and_token()
    {
        var repository = new EquipmentRepositoryFake();
        var actor = new EquipmentActorFake(ownerId);
        var query = new EquipmentDetailsQuery(equipmentId, true);
        using var cancellation = new CancellationTokenSource();

        var result = await Create(repository, actor).GetEquipmentAsync(query, cancellation.Token);

        Assert.Same(repository.DetailResult, result);
        Assert.Equal(query, repository.DetailQuery);
        Assert.Equal(ownerId, repository.OwnerId);
        Assert.Equal(cancellation.Token, repository.Token);
        Assert.Equal(1, actor.ReadCount);
        Assert.Equal(1, repository.CallCount);
    }

    [Fact]
    public async Task List_preserves_repository_result_and_error_identity()
    {
        var repository = new EquipmentRepositoryFake();
        var queries = Create(repository);
        Assert.Same(
            repository.ListResult,
            await queries.ListEquipmentAsync(new EquipmentListQuery())
        );

        repository.ListResult =
            QueryResult<BrewBotApp.Application.Equipment.Models.Results.EquipmentPage>.Failure(
                new QueryError(QueryFailureKind.InvalidData, "data")
            );
        Assert.Same(
            repository.ListResult,
            await queries.ListEquipmentAsync(new EquipmentListQuery())
        );
    }

    [Fact]
    public async Task Saved_zero_capacities_and_null_values_survive_application_without_defaults()
    {
        var repository = new EquipmentRepositoryFake();
        var query = new EquipmentListQuery();
        var summary = new BrewBotApp.Application.Equipment.Models.Results.EquipmentSummary(
            equipmentId,
            "Kettle",
            "Zero capacity",
            "Unknown",
            null,
            0m,
            0m,
            0m,
            0m,
            0m,
            DateTimeOffset.UnixEpoch,
            DateTimeOffset.UnixEpoch,
            null
        );
        repository.ListResult =
            QueryResult<BrewBotApp.Application.Equipment.Models.Results.EquipmentPage>.Success(
                new(query, [summary], 1, false)
            );

        var result = await Create(repository).ListEquipmentAsync(query);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value!.Items);
        Assert.Equal(0m, item.CapacityMl);
        Assert.Equal(0m, item.WorkingMinMl);
        Assert.Equal(0m, item.WorkingRecommendedMl);
        Assert.Equal(0m, item.WorkingMaxMl);
        Assert.Equal(0m, item.FermentationMaxMl);
        Assert.Null(item.StatusNote);
        Assert.Null(item.ArchivedAt);
    }

    [Theory]
    [InlineData("\0")]
    [InlineData(" \0 ")]
    [InlineData("kettle\0a")]
    public async Task List_rejects_null_character_in_text(string text)
    {
        var repository = new EquipmentRepositoryFake();
        var result = await Create(repository)
            .ListEquipmentAsync(new EquipmentListQuery(Text: text));

        Assert.False(result.IsSuccess);
        Assert.Equal(QueryFailureKind.InvalidRequest, result.Error!.Kind);
        Assert.Equal("Text", result.Error.Field);
        Assert.Equal(0, repository.CallCount);
    }

    [Fact]
    public void Constructor_requires_each_behavioral_dependency()
    {
        var repository = new EquipmentRepositoryFake();
        var access = new QueryAccessService(new EquipmentActorFake(ownerId));
        var validator = new QueryRequestValidator();
        Assert.Throws<ArgumentNullException>(() => new EquipmentQueries(null!, access, validator));
        Assert.Throws<ArgumentNullException>(() =>
            new EquipmentQueries(repository, null!, validator)
        );
        Assert.Throws<ArgumentNullException>(() => new EquipmentQueries(repository, access, null!));
    }

    private static EquipmentQueries Create(
        EquipmentRepositoryFake repository,
        EquipmentActorFake? actor = null
    ) =>
        new(
            repository,
            new QueryAccessService(actor ?? new EquipmentActorFake(ownerId)),
            new QueryRequestValidator()
        );
}
