using System.Text.RegularExpressions;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;
using static BrewBotApp.Get.IntegrationTests.Queries.BrewPlanReadTestSupport;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewSessionListReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private readonly PersistentGetFixture fixture = fixture;

    [Fact, Trait("GetScenario", "sessions.list")]
    public async Task Default_page_preserves_the_frozen_revision_and_stored_terminal_values()
    {
        var page = await this.ListAsync(new BrewSessionListQuery());

        Assert.Equal(
            new[] { Session(1), Session(2), Session(3), Session(5) },
            page.Items.Select(x => x.BrewSessionId)
        );
        Assert.Equal(4, page.TotalRows);
        Assert.False(page.HasMore);
        Assert.Equal(new BrewSessionListQuery(), page.Query);
        Assert.Equal(
            new[] { "Brewing", "Fermenting", "Packaging", "Cancelled" },
            page.Items.Select(x => x.Status)
        );
        Assert.Equal(new[] { P(3), P(4), P(5), P(7) }, page.Items.Select(x => x.BrewPlanId));
        Assert.Equal(new[] { R(5), R(6), R(7), R(9) }, page.Items.Select(x => x.PlanRevisionId));
        Assert.All(
            page.Items,
            item =>
            {
                Assert.Null(item.Name);
                Assert.Null(item.CompletedAt);
                Assert.Null(item.ArchivedAt);
                Assert.Equal(DateTimeOffset.Parse("2026-10-13T09:05:00Z"), item.StartedAt);
                Assert.Equal(DateTimeOffset.Parse("2026-10-13T09:05:00Z"), item.CreatedAt);
                Assert.Equal(DateTimeOffset.Parse("2026-10-13T10:30:00Z"), item.UpdatedAt);
            }
        );
        Assert.All(page.Items.Take(3), item => Assert.Null(item.CancelledAt));
        Assert.Equal(DateTimeOffset.Parse("2026-10-13T10:15:00Z"), page.Items[3].CancelledAt);
    }

    [Fact, Trait("GetScenario", "sessions.list")]
    public async Task Session_archive_filter_is_independent_of_status_and_the_source_plan_archive()
    {
        var completed = new BrewSessionListQuery(Statuses: ["Completed"]);
        var hidden = await this.ListAsync(completed);
        Assert.Empty(hidden.Items);
        Assert.Equal(0, hidden.TotalRows);

        var included = await this.ListAsync(completed with { IncludeArchived = true });
        var item = Assert.Single(included.Items);
        Assert.Equal(Session(4), item.BrewSessionId);
        Assert.Equal(R(8), item.PlanRevisionId);
        Assert.Equal(DateTimeOffset.Parse("2026-10-13T10:00:00Z"), item.CompletedAt);
        Assert.Equal(DateTimeOffset.Parse("2026-10-15T09:00:00Z"), item.ArchivedAt);
        Assert.Null(item.CancelledAt);

        var archivedPlan = await this.ListAsync(new BrewSessionListQuery(BrewPlanId: P(7)));
        Assert.Equal(Session(5), Assert.Single(archivedPlan.Items).BrewSessionId);
    }

    [Fact, Trait("GetScenario", "sessions.list")]
    public async Task Multiple_statuses_compose_with_plan_and_archive_filters()
    {
        var query = new BrewSessionListQuery(
            Statuses: [" cancelled ", " Brewing", "CANCELLED"],
            IncludeArchived: true
        );
        var page = await this.ListAsync(query);
        Assert.Equal(new[] { Session(1), Session(5) }, page.Items.Select(x => x.BrewSessionId));
        Assert.Equal(new[] { "Cancelled", "Brewing" }, page.Query.Statuses);
        Assert.Equal(2, page.TotalRows);

        var byPlan = await this.ListAsync(query with { BrewPlanId = P(3) });
        Assert.Equal(Session(1), Assert.Single(byPlan.Items).BrewSessionId);
        Assert.Equal(P(3), byPlan.Query.BrewPlanId);
        Assert.Empty((await this.ListAsync(query with { BrewPlanId = P(4) })).Items);
    }

    [Fact, Trait("GetScenario", "sessions.list")]
    public async Task Other_owner_and_nonmatching_plan_filters_yield_empty_pages()
    {
        foreach (
            var query in new[]
            {
                new BrewSessionListQuery(),
                new BrewSessionListQuery(BrewPlanId: P(3), IncludeArchived: true),
            }
        )
        {
            var empty = await this.ListAsync(query, ReadFixtureIds.OwnerB);
            Assert.Empty(empty.Items);
            Assert.Equal(0, empty.TotalRows);
            Assert.False(empty.HasMore);
        }

        foreach (var plan in new[] { P(1), P(8), P(99) })
        {
            var empty = await this.ListAsync(new BrewSessionListQuery(BrewPlanId: plan));
            Assert.Empty(empty.Items);
            Assert.Equal(0, empty.TotalRows);
            Assert.False(empty.HasMore);
        }
    }

    [Fact, Trait("GetScenario", "sessions.list")]
    public async Task Paging_keeps_tied_start_time_order_and_the_filtered_total()
    {
        var query = new BrewSessionListQuery(IncludeArchived: true, Offset: 1, Limit: 2);
        var first = await this.ListAsync(query);
        Assert.Equal(new[] { Session(2), Session(3) }, first.Items.Select(x => x.BrewSessionId));
        Assert.Equal(5, first.TotalRows);
        Assert.True(first.HasMore);

        var last = await this.ListAsync(query with { Offset = 3, Statuses = [] });
        Assert.Equal(new[] { Session(4), Session(5) }, last.Items.Select(x => x.BrewSessionId));
        Assert.Equal(5, last.TotalRows);
        Assert.False(last.HasMore);
        Assert.Null(last.Query.Statuses);

        foreach (var offset in new[] { 5, int.MaxValue })
        {
            var beyond = await this.ListAsync(query with { Offset = offset, Limit = 200 });
            Assert.Empty(beyond.Items);
            Assert.Equal(5, beyond.TotalRows);
            Assert.False(beyond.HasMore);
        }
    }

    [Fact, Trait("GetScenario", "sessions.list")]
    public async Task Invalid_unauthenticated_and_cancelled_calls_execute_no_sql()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewSessionQueries>();
        var invalid = await queries.ListSessionsAsync(
            new BrewSessionListQuery(BrewPlanId: Guid.Empty)
        );
        Assert.Equal(new QueryError(QueryFailureKind.InvalidRequest, "BrewPlanId"), invalid.Error);

        var anonymous = this.fixture.CreateSession(new TestActor(Guid.Empty));
        var unauthenticated = await anonymous
            .GetRequiredService<IBrewSessionQueries>()
            .ListSessionsAsync(null!);
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            unauthenticated.Error
        );

        var repository = session.GetRequiredService<IBrewSessionRepository>();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.ListSessionsAsync(Guid.Empty, new BrewSessionListQuery())
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repository.ListSessionsAsync(ReadFixtureIds.OwnerA, null!)
        );
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            queries.ListSessionsAsync(null!, cancelled.Token)
        );
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.ListSessionsAsync(Guid.Empty, null!, cancelled.Token)
        );

        foreach (var call in new[] { session, anonymous })
        {
            Assert.Empty(call.Recorder.Commands);
            call.Recorder.AssertZeroMutations();
            Assert.Empty(call.Context.ChangeTracker.Entries());
        }
    }

    private static Guid Session(int number) =>
        Guid.Parse($"00000013-0000-0000-0000-{number:000000000000}");

    private async Task<BrewSessionPage> ListAsync(BrewSessionListQuery query, Guid? owner = null)
    {
        var session = this.fixture.CreateSession(new TestActor(owner ?? ReadFixtureIds.OwnerA));
        var result = await session
            .GetRequiredService<IBrewSessionQueries>()
            .ListSessionsAsync(query);
        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.InRange(session.Recorder.SelectCount, 1, 2);
        session.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
        var page = Assert.IsType<BrewSessionPage>(result.Value);
        if (page.Items.Count > 0)
        {
            Assert.Contains(
                session.Recorder.Commands,
                sql =>
                    Regex.IsMatch(
                        sql,
                        @"(?i)\bORDER\s+BY\s+(?:\w+\.)?started_at\s+DESC\s*,\s*(?:\w+\.)?id\b(?!\s+DESC)"
                    )
            );
        }
        Assert.All(
            session.Recorder.Commands,
            sql =>
            {
                Assert.DoesNotMatch(
                    @"(?i)\b(?:FROM|JOIN)\s+(?:brew\.)?brew_(?:plan|plan_revision|usage_revision|ingredient_usage|session_step|calculation|measurement)\b",
                    sql
                );
                foreach (
                    var excluded in new[]
                    {
                        "internal_notes",
                        "public_notes",
                        "reminders_enabled",
                        "concurrency_version",
                        "current_calculation_id",
                    }
                )
                {
                    Assert.DoesNotContain(excluded, sql, StringComparison.OrdinalIgnoreCase);
                }
            }
        );
        return page;
    }
}
