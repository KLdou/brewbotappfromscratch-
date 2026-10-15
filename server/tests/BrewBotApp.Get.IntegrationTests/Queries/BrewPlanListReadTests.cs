using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;
using static BrewBotApp.Get.IntegrationTests.Queries.BrewPlanReadTestSupport;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewPlanListReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact, Trait("GetScenario", "plans.list")]
    public async Task Owner_order_current_revision_and_archive_visibility_are_exact()
    {
        var page = await ListAsync(this.fixture, ReadFixtureIds.OwnerA, new BrewPlanListQuery());
        Assert.Equal(
            new[] { P(6), P(5), P(4), P(3), P(1), P(2), ReadFixtureIds.OwnerABrewPlan },
            page.Items.Select(x => x.PlanId)
        );
        Assert.Equal(7, page.TotalRows);
        Assert.False(page.HasMore);
        Assert.All(page.Items, x => Assert.Null(x.ArchivedAt));
        var current = Assert.Single(page.Items, x => x.PlanId == P(2));
        Assert.Equal(R(3), current.CurrentRevisionId);
        Assert.Equal(R(3), current.CurrentRevision.RevisionId);
        Assert.Equal(2, current.CurrentRevision.RevisionNumber);
        Assert.Equal("Saved Owner A Source", current.SourceRecipeName);
        Assert.Equal("Saved Revision 3", current.CurrentRevision.NameSnapshot);
        var archived = await ListAsync(
            this.fixture,
            ReadFixtureIds.OwnerA,
            new BrewPlanListQuery(IncludeArchived: true)
        );
        Assert.Equal(
            new[] { P(7), P(6), P(5), P(4), P(3), P(1), P(2), ReadFixtureIds.OwnerABrewPlan },
            archived.Items.Select(x => x.PlanId)
        );
        Assert.Equal(8, archived.TotalRows);
        Assert.Equal(DateTimeOffset.Parse("2026-10-14T09:00:00Z"), archived.Items[0].ArchivedAt);
    }

    [Fact, Trait("GetScenario", "plans.list")]
    public async Task Other_owner_and_empty_owner_remain_isolated()
    {
        var page = await ListAsync(this.fixture, ReadFixtureIds.OwnerB, new BrewPlanListQuery());
        Assert.Equal(
            new[] { P(8), ReadFixtureIds.OwnerBBrewPlan },
            page.Items.Select(x => x.PlanId)
        );
        Assert.Equal(2, page.TotalRows);
        var empty = await ListAsync(
            this.fixture,
            Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
            new BrewPlanListQuery()
        );
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.TotalRows);
        Assert.False(empty.HasMore);
    }

    [Fact, Trait("GetScenario", "plans.list")]
    public async Task Name_search_is_literal_case_insensitive_and_root_only()
    {
        foreach (var text in new[] { "  %_!\\  ", "fixture brewplan %_!\\ literal" })
        {
            var page = await ListAsync(
                this.fixture,
                ReadFixtureIds.OwnerA,
                new BrewPlanListQuery(Text: text)
            );
            Assert.Equal(P(1), Assert.Single(page.Items).PlanId);
            Assert.Equal(1, page.TotalRows);
            Assert.Equal(text.Trim(), page.Query.Text);
        }
        var own = await ListAsync(
            this.fixture,
            ReadFixtureIds.OwnerA,
            new BrewPlanListQuery(Text: "sAmE nAmE")
        );
        Assert.Equal(P(2), Assert.Single(own.Items).PlanId);
        var other = await ListAsync(
            this.fixture,
            ReadFixtureIds.OwnerB,
            new BrewPlanListQuery(Text: "same name")
        );
        Assert.Equal(P(8), Assert.Single(other.Items).PlanId);
        foreach (
            var text in new[]
            {
                "Saved Revision",
                "Saved Owner A Source",
                "Saved historical plan notes",
                "' OR 1=1 --",
            }
        )
        {
            var page = await ListAsync(
                this.fixture,
                ReadFixtureIds.OwnerA,
                new BrewPlanListQuery(Text: text)
            );
            Assert.Empty(page.Items);
            Assert.Equal(0, page.TotalRows);
        }
    }

    [Fact, Trait("GetScenario", "plans.list")]
    public async Task Status_or_and_text_archive_filters_compose()
    {
        var started = await ListAsync(
            this.fixture,
            ReadFixtureIds.OwnerA,
            new BrewPlanListQuery(Statuses: [" started ", "STARTED"])
        );
        Assert.Equal(new[] { P(5), P(4), P(3) }, started.Items.Select(x => x.PlanId));
        Assert.Equal(new[] { "Started" }, started.Query.Statuses);
        var union = await ListAsync(
            this.fixture,
            ReadFixtureIds.OwnerA,
            new BrewPlanListQuery(Statuses: ["draft", "planned"])
        );
        Assert.Equal(
            new[] { P(1), P(2), ReadFixtureIds.OwnerABrewPlan },
            union.Items.Select(x => x.PlanId)
        );
        Assert.Empty(
            (
                await ListAsync(
                    this.fixture,
                    ReadFixtureIds.OwnerA,
                    new BrewPlanListQuery(Statuses: ["Cancelled"])
                )
            ).Items
        );
        var cancelled = await ListAsync(
            this.fixture,
            ReadFixtureIds.OwnerA,
            new BrewPlanListQuery(
                Text: "cancelled",
                Statuses: ["Cancelled", "Draft"],
                IncludeArchived: true
            )
        );
        Assert.Equal(P(7), Assert.Single(cancelled.Items).PlanId);
        Assert.Empty(
            (
                await ListAsync(
                    this.fixture,
                    ReadFixtureIds.OwnerA,
                    new BrewPlanListQuery(Text: "%_!\\", Statuses: ["Planned"])
                )
            ).Items
        );
    }

    [Fact, Trait("GetScenario", "plans.list")]
    public async Task Tied_time_paging_count_and_overflow_boundaries_are_exact()
    {
        var tie = await ListAsync(
            this.fixture,
            ReadFixtureIds.OwnerA,
            new BrewPlanListQuery(Offset: 4, Limit: 1)
        );
        Assert.Equal(P(1), Assert.Single(tie.Items).PlanId);
        Assert.Equal(7, tie.TotalRows);
        Assert.True(tie.HasMore);
        var end = await ListAsync(
            this.fixture,
            ReadFixtureIds.OwnerA,
            new BrewPlanListQuery(Offset: 5, Limit: 2)
        );
        Assert.Equal(
            new[] { P(2), ReadFixtureIds.OwnerABrewPlan },
            end.Items.Select(x => x.PlanId)
        );
        Assert.Equal(7, end.TotalRows);
        Assert.False(end.HasMore);
        foreach (var offset in new[] { 7, int.MaxValue })
        {
            var page = await ListAsync(
                this.fixture,
                ReadFixtureIds.OwnerA,
                new BrewPlanListQuery(Offset: offset, Limit: 200)
            );
            Assert.Empty(page.Items);
            Assert.Equal(7, page.TotalRows);
            Assert.False(page.HasMore);
        }
        var emptyStatuses = await ListAsync(
            this.fixture,
            ReadFixtureIds.OwnerA,
            new BrewPlanListQuery(Statuses: [])
        );
        Assert.Equal(7, emptyStatuses.TotalRows);
    }

    [Fact, Trait("GetScenario", "plans.list")]
    public async Task Invalid_auth_and_cancelled_inputs_execute_no_sql()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewPlanQueries>();
        foreach (
            var query in new BrewPlanListQuery?[]
            {
                null,
                new(Offset: -1),
                new(Limit: 0),
                new(Limit: 201),
                new(Text: new string('x', 201)),
                new(Statuses: ["Ready"]),
                new(Statuses: [null!]),
                new(Statuses: Enumerable.Repeat("Draft", 6).ToArray()),
            }
        )
        {
            Assert.Equal(
                QueryFailureKind.InvalidRequest,
                (await queries.ListPlansAsync(query!)).Error!.Kind
            );
        }
        var anonymous = this.fixture.CreateSession(new TestActor(Guid.Empty));
        Assert.Equal(
            QueryFailureKind.AuthenticationRequired,
            (await anonymous.GetRequiredService<IBrewPlanQueries>().ListPlansAsync(null!))
                .Error!
                .Kind
        );
        Assert.Equal(0, anonymous.Recorder.SelectCount);
        VerifyRead(anonymous);
        var repository = session.GetRequiredService<IBrewPlanRepository>();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.ListPlansAsync(Guid.Empty, new BrewPlanListQuery())
        );
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            queries.ListPlansAsync(null!, cancelled.Token)
        );
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.ListPlansAsync(
                ReadFixtureIds.OwnerA,
                new BrewPlanListQuery(),
                cancelled.Token
            )
        );
        Assert.Equal(0, session.Recorder.SelectCount);
        VerifyRead(session);
    }
}
