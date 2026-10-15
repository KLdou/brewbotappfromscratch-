using BrewBotApp.Application.BrewPlans.Models.Queries;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.BrewPlans.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

internal static class BrewPlanReadTestSupport
{
    public static Guid P(int number) =>
        Guid.Parse($"0000000f-0000-0000-0000-{number:000000000000}");

    public static Guid R(int number) =>
        Guid.Parse($"00000010-0000-0000-0000-{number:000000000000}");

    public static Guid I(int number) =>
        Guid.Parse($"00000011-0000-0000-0000-{number:000000000000}");

    public static Guid S(int number) =>
        Guid.Parse($"00000012-0000-0000-0000-{number:000000000000}");

    public static async Task<BrewPlanPage> ListAsync(
        PersistentGetFixture fixture,
        Guid owner,
        BrewPlanListQuery query
    )
    {
        var session = fixture.CreateSession(new TestActor(owner));
        var result = await session.GetRequiredService<IBrewPlanQueries>().ListPlansAsync(query);
        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.InRange(session.Recorder.SelectCount, 1, 2);
        VerifyRead(session);
        Assert.All(
            session.Recorder.Commands,
            sql =>
            {
                Assert.DoesNotContain(".notes", sql, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(
                    ".concurrency_version",
                    sql,
                    StringComparison.OrdinalIgnoreCase
                );
                Assert.DoesNotContain("brew_session", sql, StringComparison.OrdinalIgnoreCase);
            }
        );
        return Assert.IsType<BrewPlanPage>(result.Value);
    }

    public static async Task<BrewPlanDetails> DetailAsync(
        PersistentGetFixture fixture,
        int plan,
        int? revision = null,
        bool archived = false,
        Guid? owner = null
    )
    {
        var session = fixture.CreateSession(new TestActor(owner ?? ReadFixtureIds.OwnerA));
        var result = await session
            .GetRequiredService<IBrewPlanQueries>()
            .GetPlanAsync(
                new BrewPlanDetailsQuery(
                    P(plan),
                    revision.HasValue ? R(revision.Value) : null,
                    archived
                )
            );
        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.InRange(session.Recorder.SelectCount, 1, 4);
        VerifyRead(session);
        return Assert.IsType<BrewPlanDetails>(result.Value);
    }

    public static void VerifyRead(QuerySession session)
    {
        session.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
        foreach (var sql in session.Recorder.Commands)
        {
            foreach (
                var excluded in new[]
                {
                    "brew_plan_equipment",
                    "brew_plan_water",
                    "brew_calculation",
                    "inventory_reservation",
                    "internal_notes",
                    "public_notes",
                    "reminders_enabled",
                    "operation_id",
                }
            )
            {
                Assert.DoesNotContain(excluded, sql, StringComparison.OrdinalIgnoreCase);
            }
        }
    }
}
