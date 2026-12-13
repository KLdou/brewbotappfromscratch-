using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewSessionProgressReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private static readonly Guid session1Id = Guid.Parse("00000013-0000-0000-0000-000000000001");
    private static readonly Guid session3Id = Guid.Parse("00000013-0000-0000-0000-000000000003");
    private static readonly Guid session4Id = Guid.Parse("00000013-0000-0000-0000-000000000004");
    private static readonly Guid session5Id = Guid.Parse("00000013-0000-0000-0000-000000000005");
    private static readonly Guid actualStep1Id = Guid.Parse("0000002e-0000-0000-0000-000000000001");
    private static readonly Guid actualStep2Id = Guid.Parse("0000002e-0000-0000-0000-000000000002");

    private readonly PersistentGetFixture fixture = fixture;

    [Fact]
    [Trait("GetScenario", "sessions.progress")]
    public async Task GetSessionProgressAsync_reads_live_postgresql_sessions_and_enforces_ownership_and_archival()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewSessionProgressQueries>();

        // Session1: Completed step 1 (09:08..09:40 = 1920s) + Active step 2 (started 09:13)
        var asOf = DateTimeOffset.Parse("2026-10-13T09:18:00Z");
        var res1 = await queries.GetSessionProgressAsync(
            new BrewSessionProgressQuery(session1Id, AsOf: asOf)
        );
        Assert.True(res1.IsSuccess, $"Unexpected error: {res1.Error}");
        var p1 = Assert.IsType<BrewSessionProgress>(res1.Value);
        Assert.Equal("Brewing", p1.Status);
        Assert.Equal("Saved Revision 5", p1.FrozenPlanNameSnapshot);
        Assert.Equal(2, p1.TotalStepCount);
        Assert.Equal(1, p1.CompletedStepCount);
        Assert.Equal(1, p1.ActiveStepCount);

        var cur = Assert.Single(p1.CurrentSteps);
        Assert.Equal(actualStep2Id, cur.StepId);
        Assert.Equal(300L, cur.ElapsedSeconds); // 09:18 - 09:13 = 5 min
        Assert.Contains(p1.Steps, s => s.StepId == actualStep1Id && s.ElapsedSeconds == 1920L);

        // Session3: Packaging with 0 steps
        var res3 = await queries.GetSessionProgressAsync(new BrewSessionProgressQuery(session3Id));
        Assert.True(res3.IsSuccess);
        Assert.Equal("Packaging", res3.Value!.Status);
        Assert.Empty(res3.Value.Steps);

        // Session4: Archived Completed session hidden by default, visible with IncludeArchived = true
        var hidden4 = await queries.GetSessionProgressAsync(
            new BrewSessionProgressQuery(session4Id)
        );
        Assert.False(hidden4.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, hidden4.Error!.Kind);

        var visible4 = await queries.GetSessionProgressAsync(
            new BrewSessionProgressQuery(session4Id, IncludeArchived: true)
        );
        Assert.True(visible4.IsSuccess);
        Assert.Equal("Completed", visible4.Value!.Status);

        // Session5: Cancelled session on archived plan remains visible
        var res5 = await queries.GetSessionProgressAsync(new BrewSessionProgressQuery(session5Id));
        Assert.True(res5.IsSuccess);
        Assert.Equal("Cancelled", res5.Value!.Status);

        // Cross-owner NotFound
        var foreignSession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerB));
        var foreignQueries = foreignSession.GetRequiredService<IBrewSessionProgressQueries>();
        var foreignRes = await foreignQueries.GetSessionProgressAsync(
            new BrewSessionProgressQuery(session1Id)
        );
        Assert.False(foreignRes.IsSuccess);
        Assert.Equal(QueryFailureKind.NotFound, foreignRes.Error!.Kind);

        session.Recorder.AssertZeroMutations();
        foreignSession.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
        Assert.Empty(foreignSession.Context.ChangeTracker.Entries());
    }
}
