using BrewBotApp.Application.Common.Queries;
using BrewBotApp.Application.Inventory.Models.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class InventoryPackageHistoryReadTests : IClassFixture<PersistentGetFixture>
{
    private const string expectedInventoryHistoryFixtureSha256 =
        "164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df";

    private static readonly DateTimeOffset baseTime = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private static readonly Guid t1Id = Guid.Parse("0000003b-0000-0000-0000-000000000001");
    private static readonly Guid t2Id = Guid.Parse("0000003b-0000-0000-0000-000000000002");
    private static readonly Guid t3Id = Guid.Parse("0000003b-0000-0000-0000-000000000003");
    private static readonly Guid t4Id = Guid.Parse("0000003b-0000-0000-0000-000000000004");
    private static readonly Guid t5Id = Guid.Parse("0000003b-0000-0000-0000-000000000005");
    private static readonly Guid t6Id = Guid.Parse("0000003b-0000-0000-0000-000000000006");

    private static readonly Guid o1Id = Guid.Parse("0000003c-0000-0000-0000-000000000001");
    private static readonly Guid o2Id = Guid.Parse("0000003c-0000-0000-0000-000000000002");
    private static readonly Guid o3Id = Guid.Parse("0000003c-0000-0000-0000-000000000003");
    private static readonly Guid o4Id = Guid.Parse("0000003c-0000-0000-0000-000000000004");
    private static readonly Guid o5Id = Guid.Parse("0000003c-0000-0000-0000-000000000005");
    private static readonly Guid o6Id = Guid.Parse("0000003c-0000-0000-0000-000000000006");

    private readonly PersistentGetFixture fixture;
    private readonly Xunit.Abstractions.ITestOutputHelper output;

    public InventoryPackageHistoryReadTests(
        PersistentGetFixture fixture,
        Xunit.Abstractions.ITestOutputHelper output
    )
    {
        this.fixture = fixture;
        this.output = output;
        this.output.WriteLine($"DOTNET_WORKER_PROCESSOR_COUNT={Environment.ProcessorCount}");
    }

    [Fact]
    [Trait("GetScenario", "inventory.history")]
    public async Task OwnerAEmptyPackage_history_returns_four_signed_rows_in_created_desc_uuid_asc_order()
    {
        this.AssertInventoryHistoryProfileActive();

        var queries = this.fixture.PackageQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var query = new InventoryPackageHistoryQuery(ReadFixtureIds.OwnerAEmptyPackage);

        var result = await queries.ListPackageHistoryAsync(query);

        Assert.True(result.IsSuccess);
        var page = result.Value!;
        Assert.Equal(ReadFixtureIds.OwnerAEmptyPackage, page.PackageId);
        Assert.Equal("g", page.Unit);
        Assert.Equal(query, page.Query);
        Assert.Equal(4, page.TotalRows);
        Assert.False(page.HasMore);
        Assert.Equal([t4Id, t2Id, t3Id, t1Id], page.Items.Select(x => x.Id));

        var t4 = page.Items[0];
        Assert.Equal(ReadFixtureIds.OwnerAEmptyPackage, t4.PackageId);
        Assert.Equal(o4Id, t4.OperationId);
        Assert.Equal("Waste", t4.Kind);
        Assert.Equal(-100m, t4.AmountDelta);
        Assert.Equal("g", t4.Unit);
        Assert.Equal("Fixture discard", t4.Reason);
        Assert.Equal(new DateTimeOffset(2026, 10, 16, 10, 30, 0, TimeSpan.Zero), t4.OccurredAt);
        Assert.Equal(baseTime.AddMinutes(3), t4.CreatedAt);
        Assert.Null(t4.CorrectionOfId);

        var t2 = page.Items[1];
        Assert.Equal(o2Id, t2.OperationId);
        Assert.Equal("ManualAdjustment", t2.Kind);
        Assert.Equal(-400.125m, t2.AmountDelta);
        Assert.Equal("g", t2.Unit);
        Assert.Equal("Fixture recount", t2.Reason);
        Assert.Equal(baseTime.AddMinutes(1), t2.OccurredAt);
        Assert.Equal(baseTime.AddMinutes(2), t2.CreatedAt);
        Assert.Null(t2.CorrectionOfId);

        var t3 = page.Items[2];
        Assert.Equal(o3Id, t3.OperationId);
        Assert.Equal("Correction", t3.Kind);
        Assert.Equal(0.125m, t3.AmountDelta);
        Assert.Equal("g", t3.Unit);
        Assert.Equal("Fixture correction of recount", t3.Reason);
        Assert.Null(t3.OccurredAt);
        Assert.Equal(baseTime.AddMinutes(2), t3.CreatedAt);
        Assert.Equal(t2Id, t3.CorrectionOfId);

        var t1 = page.Items[3];
        Assert.Equal(o1Id, t1.OperationId);
        Assert.Equal("Receipt", t1.Kind);
        Assert.Equal(500m, t1.AmountDelta);
        Assert.Equal("g", t1.Unit);
        Assert.Equal("Fixture receipt", t1.Reason);
        Assert.Null(t1.OccurredAt);
        Assert.Equal(baseTime, t1.CreatedAt);
        Assert.Null(t1.CorrectionOfId);

        Assert.Equal(3, recorder.SelectCount);
        VerifyReadBoundaries(recorder, context);
    }

    [Fact]
    [Trait("GetScenario", "inventory.history")]
    public async Task OwnerAEmptyPackage_paging_splits_tied_rows_and_preserves_total_on_beyond_end()
    {
        this.AssertInventoryHistoryProfileActive();

        var queries = this.fixture.PackageQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );

        var firstPageResult = await queries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(ReadFixtureIds.OwnerAEmptyPackage, Offset: 0, Limit: 2)
        );
        Assert.True(firstPageResult.IsSuccess);
        Assert.Equal([t4Id, t2Id], firstPageResult.Value!.Items.Select(x => x.Id));
        Assert.Equal(4, firstPageResult.Value.TotalRows);
        Assert.True(firstPageResult.Value.HasMore);
        Assert.Equal(3, recorder.SelectCount);
        VerifyReadBoundaries(recorder, context);

        recorder.Reset();
        var secondPageResult = await queries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(ReadFixtureIds.OwnerAEmptyPackage, Offset: 2, Limit: 2)
        );
        Assert.True(secondPageResult.IsSuccess);
        Assert.Equal([t3Id, t1Id], secondPageResult.Value!.Items.Select(x => x.Id));
        Assert.Equal(4, secondPageResult.Value.TotalRows);
        Assert.False(secondPageResult.Value.HasMore);
        Assert.Equal(3, recorder.SelectCount);
        VerifyReadBoundaries(recorder, context);

        recorder.Reset();
        var beyondEndResult = await queries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(
                ReadFixtureIds.OwnerAEmptyPackage,
                Offset: 100,
                Limit: 2
            )
        );
        Assert.True(beyondEndResult.IsSuccess);
        Assert.Empty(beyondEndResult.Value!.Items);
        Assert.Equal(4, beyondEndResult.Value.TotalRows);
        Assert.False(beyondEndResult.Value.HasMore);
        Assert.Equal(2, recorder.SelectCount);
        VerifyReadBoundaries(recorder, context);
    }

    [Fact]
    [Trait("GetScenario", "inventory.history")]
    public async Task OwnerAPilsnerPackage1_without_history_returns_empty_success_page_in_two_selects()
    {
        this.AssertInventoryHistoryProfileActive();

        var queries = this.fixture.PackageQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        var result = await queries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(ReadFixtureIds.OwnerAPilsnerPackage1)
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(ReadFixtureIds.OwnerAPilsnerPackage1, result.Value!.PackageId);
        Assert.Equal("g", result.Value.Unit);
        Assert.Empty(result.Value.Items);
        Assert.Equal(0, result.Value.TotalRows);
        Assert.False(result.Value.HasMore);
        Assert.Equal(2, recorder.SelectCount);
        VerifyReadBoundaries(recorder, context);
    }

    [Fact]
    [Trait("GetScenario", "inventory.history")]
    public async Task Archived_and_other_owner_packages_enforce_scope_and_explicit_opt_in()
    {
        this.AssertInventoryHistoryProfileActive();

        var ownerAQueries = this.fixture.PackageQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorderA,
            out var contextA
        );

        var hiddenArchived = await ownerAQueries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(ReadFixtureIds.OwnerAArchivedPackage)
        );
        Assert.False(hiddenArchived.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, hiddenArchived.Error!.Kind);
        Assert.Null(hiddenArchived.Error.Field);
        Assert.Equal(1, recorderA.SelectCount);
        VerifyReadBoundaries(recorderA, contextA);

        recorderA.Reset();
        var visibleArchived = await ownerAQueries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(
                ReadFixtureIds.OwnerAArchivedPackage,
                IncludeArchived: true
            )
        );
        Assert.True(visibleArchived.IsSuccess);
        Assert.Equal(1, visibleArchived.Value!.TotalRows);
        Assert.False(visibleArchived.Value.HasMore);
        var t5 = Assert.Single(visibleArchived.Value.Items);
        Assert.Equal(t5Id, t5.Id);
        Assert.Equal(o5Id, t5.OperationId);
        Assert.Equal("Receipt", t5.Kind);
        Assert.Equal(500m, t5.AmountDelta);
        Assert.Equal("g", t5.Unit);
        Assert.Equal("Fixture archived package receipt", t5.Reason);
        Assert.Null(t5.OccurredAt);
        Assert.Equal(baseTime, t5.CreatedAt);
        Assert.Null(t5.CorrectionOfId);
        Assert.Equal(3, recorderA.SelectCount);
        VerifyReadBoundaries(recorderA, contextA);

        recorderA.Reset();
        var foreignPackage = await ownerAQueries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(ReadFixtureIds.OwnerBPackage, IncludeArchived: true)
        );
        Assert.False(foreignPackage.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreignPackage.Error!.Kind);
        Assert.Equal(1, recorderA.SelectCount);
        VerifyReadBoundaries(recorderA, contextA);

        recorderA.Reset();
        var missingPackage = await ownerAQueries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(
                Guid.Parse("00000003-0000-0000-0000-000000000099"),
                IncludeArchived: true
            )
        );
        Assert.False(missingPackage.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, missingPackage.Error!.Kind);
        Assert.Equal(1, recorderA.SelectCount);
        VerifyReadBoundaries(recorderA, contextA);

        var ownerBQueries = this.fixture.PackageQueriesFor(
            ReadFixtureIds.OwnerB,
            out var recorderB,
            out var contextB
        );
        var ownerBOwnPackage = await ownerBQueries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(ReadFixtureIds.OwnerBPackage)
        );
        Assert.True(ownerBOwnPackage.IsSuccess);
        Assert.Equal(1, ownerBOwnPackage.Value!.TotalRows);
        var t6 = Assert.Single(ownerBOwnPackage.Value.Items);
        Assert.Equal(t6Id, t6.Id);
        Assert.Equal(o6Id, t6.OperationId);
        Assert.Equal("Receipt", t6.Kind);
        Assert.Equal(3000m, t6.AmountDelta);
        Assert.Equal("Fixture other owner receipt", t6.Reason);
        Assert.Equal(3, recorderB.SelectCount);
        VerifyReadBoundaries(recorderB, contextB);

        recorderB.Reset();
        var ownerBReadsOwnerA = await ownerBQueries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(ReadFixtureIds.OwnerAEmptyPackage)
        );
        Assert.False(ownerBReadsOwnerA.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, ownerBReadsOwnerA.Error!.Kind);
        Assert.Equal(1, recorderB.SelectCount);
        VerifyReadBoundaries(recorderB, contextB);
    }

    [Fact]
    [Trait("GetScenario", "inventory.history")]
    public async Task Pre_cancelled_invalid_and_unauthenticated_requests_execute_no_sql()
    {
        this.AssertInventoryHistoryProfileActive();

        var queries = this.fixture.PackageQueriesFor(
            ReadFixtureIds.OwnerA,
            out var recorder,
            out var context
        );
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            queries.ListPackageHistoryAsync(
                new InventoryPackageHistoryQuery(ReadFixtureIds.OwnerAEmptyPackage),
                cts.Token
            )
        );

        var nullQuery = await queries.ListPackageHistoryAsync(null!);
        var emptyPackage = await queries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(Guid.Empty)
        );
        var negativeOffset = await queries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(ReadFixtureIds.OwnerAEmptyPackage, Offset: -1)
        );
        var overLimit = await queries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(ReadFixtureIds.OwnerAEmptyPackage, Limit: 201)
        );

        Assert.Equal("query", nullQuery.Error!.Field);
        Assert.Equal("PackageId", emptyPackage.Error!.Field);
        Assert.Equal("Offset", negativeOffset.Error!.Field);
        Assert.Equal("Limit", overLimit.Error!.Field);
        Assert.Empty(recorder.Commands);
        VerifyReadBoundaries(recorder, context);

        var anonymousQueries = this.fixture.PackageQueriesFor(
            Guid.Empty,
            out var anonRecorder,
            out var anonContext
        );
        var anonResult = await anonymousQueries.ListPackageHistoryAsync(
            new InventoryPackageHistoryQuery(ReadFixtureIds.OwnerAEmptyPackage)
        );
        Assert.False(anonResult.IsSuccess);
        Assert.Equal(QueryFailureKind.AuthenticationRequired, anonResult.Error!.Kind);
        Assert.Empty(anonRecorder.Commands);
        VerifyReadBoundaries(anonRecorder, anonContext);
    }

    private void AssertInventoryHistoryProfileActive()
    {
        Assert.NotNull(this.fixture.Identity);
        Assert.Equal(
            ReadFixtureProfiles
                .Resolve(ReadFixtureProfiles.InventoryHistoryId)
                .LoadExpectedManifest()
                .FixtureSha256,
            this.fixture.Identity!.FixtureSha256
        );
        Assert.Equal(expectedInventoryHistoryFixtureSha256, this.fixture.Identity.FixtureSha256);
    }

    private static void VerifyReadBoundaries(
        ReadCommandRecorder recorder,
        BrewBotApp.Infrastructure.Persistence.BrewBotDbContext context
    )
    {
        recorder.AssertZeroMutations();
        Assert.Empty(context.ChangeTracker.Entries());
        Assert.All(
            recorder.Commands,
            sql =>
            {
                Assert.DoesNotContain("domain_operation", sql, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain("app_user", sql, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(
                    "usage_ledger_allocation",
                    sql,
                    StringComparison.OrdinalIgnoreCase
                );
            }
        );
    }
}
