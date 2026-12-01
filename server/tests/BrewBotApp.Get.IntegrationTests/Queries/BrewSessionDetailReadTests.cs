using System.Text.RegularExpressions;
using BrewBotApp.Application.BrewSessions;
using BrewBotApp.Application.BrewSessions.Models.Queries;
using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.BrewSessions.Queries;
using BrewBotApp.Application.Common.Queries;
using BrewBotApp.TestSupport.Fixtures.Reads;
using Xunit;

namespace BrewBotApp.Get.IntegrationTests.Queries;

public sealed class BrewSessionDetailReadTests(PersistentGetFixture fixture)
    : IClassFixture<PersistentGetFixture>
{
    private static readonly Guid session1Id = Guid.Parse("00000013-0000-0000-0000-000000000001");
    private static readonly Guid session2Id = Guid.Parse("00000013-0000-0000-0000-000000000002");
    private static readonly Guid session3Id = Guid.Parse("00000013-0000-0000-0000-000000000003");
    private static readonly Guid session4Id = Guid.Parse("00000013-0000-0000-0000-000000000004");
    private static readonly Guid session5Id = Guid.Parse("00000013-0000-0000-0000-000000000005");
    private static readonly Guid missingSessionId = Guid.Parse(
        "00000013-0000-0000-0000-000000000099"
    );

    private static readonly Guid plan3Id = Guid.Parse("0000000f-0000-0000-0000-000000000003");
    private static readonly Guid plan4Id = Guid.Parse("0000000f-0000-0000-0000-000000000004");
    private static readonly Guid plan5Id = Guid.Parse("0000000f-0000-0000-0000-000000000005");
    private static readonly Guid plan6Id = Guid.Parse("0000000f-0000-0000-0000-000000000006");
    private static readonly Guid plan7Id = Guid.Parse("0000000f-0000-0000-0000-000000000007");

    private static readonly Guid revision5Id = Guid.Parse("00000010-0000-0000-0000-000000000005");
    private static readonly Guid revision6Id = Guid.Parse("00000010-0000-0000-0000-000000000006");
    private static readonly Guid revision7Id = Guid.Parse("00000010-0000-0000-0000-000000000007");
    private static readonly Guid revision8Id = Guid.Parse("00000010-0000-0000-0000-000000000008");
    private static readonly Guid revision9Id = Guid.Parse("00000010-0000-0000-0000-000000000009");

    private static readonly Guid planIngredient7Id = Guid.Parse(
        "00000011-0000-0000-0000-000000000007"
    );
    private static readonly Guid planStep7Id = Guid.Parse("00000012-0000-0000-0000-000000000007");
    private static readonly Guid planStep8Id = Guid.Parse("00000012-0000-0000-0000-000000000008");

    private static readonly Guid actualStep1Id = Guid.Parse("0000002e-0000-0000-0000-000000000001");
    private static readonly Guid actualStep2Id = Guid.Parse("0000002e-0000-0000-0000-000000000002");
    private static readonly Guid actualStep3Id = Guid.Parse("0000002e-0000-0000-0000-000000000003");

    private static readonly Guid usage1Id = Guid.Parse("0000002f-0000-0000-0000-000000000001");
    private static readonly Guid usage2Id = Guid.Parse("0000002f-0000-0000-0000-000000000002");
    private static readonly Guid usage4Id = Guid.Parse("0000002f-0000-0000-0000-000000000004");

    private static readonly Guid usageRevision2Id = Guid.Parse(
        "00000030-0000-0000-0000-000000000002"
    );
    private static readonly Guid usageRevision3Id = Guid.Parse(
        "00000030-0000-0000-0000-000000000003"
    );
    private static readonly Guid usageRevision6Id = Guid.Parse(
        "00000030-0000-0000-0000-000000000006"
    );

    private static readonly Guid pilsnerMaltId = Guid.Parse("71fe8bd8-792c-ef34-8b1e-398a6e562d5e");
    private static readonly Guid ownerAPilsnerPackage1Id = Guid.Parse(
        "00000003-0000-0000-0000-000000000001"
    );

    private readonly PersistentGetFixture fixture = fixture;

    [Fact, Trait("GetScenario", "sessions.detail")]
    public async Task Session1_returns_frozen_plan_reference_effective_usages_without_void_and_ordered_steps()
    {
        var details = await this.GetDetailAsync(new BrewSessionDetailsQuery(session1Id));

        Assert.Equal(
            new BrewSessionSummary(
                session1Id,
                plan3Id,
                revision5Id,
                null,
                "Brewing",
                DateTimeOffset.Parse("2026-10-13T09:05:00Z"),
                null,
                null,
                DateTimeOffset.Parse("2026-10-13T09:05:00Z"),
                DateTimeOffset.Parse("2026-10-13T10:30:00Z"),
                null
            ),
            details.Metadata
        );
        Assert.Equal(
            new BrewSessionFrozenPlanReference(plan3Id, revision5Id, 2, "Saved Revision 5"),
            details.FrozenPlanReference
        );
        Assert.True(details.RemindersEnabled);
        Assert.Null(details.InternalNotes);
        Assert.Null(details.PublicNotes);

        Assert.Equal(
            [
                new BrewSessionActualIngredient(
                    usage1Id,
                    usageRevision2Id,
                    2,
                    planIngredient7Id,
                    ownerAPilsnerPackage1Id,
                    "Tracked",
                    "Saved lot P-04",
                    pilsnerMaltId,
                    96.25m,
                    "g",
                    "Malt",
                    null,
                    null,
                    null,
                    null,
                    null,
                    0m,
                    80m,
                    "DryBasis",
                    4.2m,
                    null,
                    null,
                    null,
                    "Milled",
                    DateTimeOffset.Parse("2026-10-13T09:12:00Z"),
                    DateTimeOffset.Parse("2026-10-13T09:22:00Z"),
                    "Corrected actual amount"
                ),
                new BrewSessionActualIngredient(
                    usage2Id,
                    usageRevision3Id,
                    1,
                    null,
                    null,
                    "AssumedAvailable",
                    "Saved acid sample",
                    null,
                    2.125m,
                    "ml",
                    "WaterAddition",
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    null,
                    10m,
                    "MassFraction",
                    1.12m,
                    null,
                    null,
                    DateTimeOffset.Parse("2026-10-13T09:23:00Z"),
                    null
                ),
            ],
            details.ActualIngredients
        );

        Assert.Equal(
            [
                new BrewSessionActualStep(
                    actualStep1Id,
                    planStep7Id,
                    null,
                    "Timed",
                    "Actual mash rest",
                    1,
                    "Completed",
                    DateTimeOffset.Parse("2026-10-13T09:05:00Z"),
                    DateTimeOffset.Parse("2026-10-13T09:35:00Z"),
                    DateTimeOffset.Parse("2026-10-13T09:08:00Z"),
                    DateTimeOffset.Parse("2026-10-13T09:40:00Z"),
                    DateTimeOffset.Parse("2026-10-13T09:42:00Z"),
                    "Rest needed extra minutes"
                ),
                new BrewSessionActualStep(
                    actualStep2Id,
                    planStep8Id,
                    actualStep1Id,
                    "Action",
                    "Mash check",
                    1,
                    "Active",
                    DateTimeOffset.Parse("2026-10-13T09:10:00Z"),
                    null,
                    DateTimeOffset.Parse("2026-10-13T09:13:00Z"),
                    null,
                    null,
                    null
                ),
            ],
            details.ActualSteps
        );
    }

    [Fact, Trait("GetScenario", "sessions.detail")]
    public async Task Sessions_with_unset_usage_or_no_children_return_empty_collections()
    {
        var session2 = await this.GetDetailAsync(new BrewSessionDetailsQuery(session2Id));
        Assert.Equal(
            new BrewSessionSummary(
                session2Id,
                plan4Id,
                revision6Id,
                null,
                "Fermenting",
                DateTimeOffset.Parse("2026-10-13T09:05:00Z"),
                null,
                null,
                DateTimeOffset.Parse("2026-10-13T09:05:00Z"),
                DateTimeOffset.Parse("2026-10-13T10:30:00Z"),
                null
            ),
            session2.Metadata
        );
        Assert.Equal(
            new BrewSessionFrozenPlanReference(plan4Id, revision6Id, 1, "Saved Revision 6"),
            session2.FrozenPlanReference
        );
        Assert.True(session2.RemindersEnabled);
        Assert.Empty(session2.ActualIngredients);
        Assert.Empty(session2.ActualSteps);

        var session3 = await this.GetDetailAsync(new BrewSessionDetailsQuery(session3Id));
        Assert.Equal(
            new BrewSessionSummary(
                session3Id,
                plan5Id,
                revision7Id,
                null,
                "Packaging",
                DateTimeOffset.Parse("2026-10-13T09:05:00Z"),
                null,
                null,
                DateTimeOffset.Parse("2026-10-13T09:05:00Z"),
                DateTimeOffset.Parse("2026-10-13T10:30:00Z"),
                null
            ),
            session3.Metadata
        );
        Assert.Equal(
            new BrewSessionFrozenPlanReference(plan5Id, revision7Id, 1, "Saved Revision 7"),
            session3.FrozenPlanReference
        );
        Assert.True(session3.RemindersEnabled);
        Assert.Empty(session3.ActualIngredients);
        Assert.Empty(session3.ActualSteps);
    }

    [Fact, Trait("GetScenario", "sessions.detail")]
    public async Task Archived_session_is_hidden_by_default_and_visible_when_included()
    {
        var hiddenSession = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var hiddenResult = await hiddenSession
            .GetRequiredService<IBrewSessionQueries>()
            .GetSessionAsync(new BrewSessionDetailsQuery(session4Id));

        Assert.Equal(new QueryError(QueryFailureKind.NotFound), hiddenResult.Error);
        Assert.Equal(1, hiddenSession.Recorder.SelectCount);
        VerifyNoChildQueries(hiddenSession);
        VerifyReadBoundaries(hiddenSession);

        var details = await this.GetDetailAsync(
            new BrewSessionDetailsQuery(session4Id, IncludeArchived: true)
        );
        Assert.Equal(
            new BrewSessionSummary(
                session4Id,
                plan6Id,
                revision8Id,
                null,
                "Completed",
                DateTimeOffset.Parse("2026-10-13T09:05:00Z"),
                DateTimeOffset.Parse("2026-10-13T10:00:00Z"),
                null,
                DateTimeOffset.Parse("2026-10-13T09:05:00Z"),
                DateTimeOffset.Parse("2026-10-13T10:30:00Z"),
                DateTimeOffset.Parse("2026-10-15T09:00:00Z")
            ),
            details.Metadata
        );
        Assert.Equal(
            new BrewSessionFrozenPlanReference(plan6Id, revision8Id, 1, "Saved Revision 8"),
            details.FrozenPlanReference
        );
        Assert.True(details.RemindersEnabled);
        Assert.Null(details.InternalNotes);
        Assert.Null(details.PublicNotes);
        Assert.Empty(details.ActualIngredients);
        Assert.Empty(details.ActualSteps);
    }

    [Fact, Trait("GetScenario", "sessions.detail")]
    public async Task Cancelled_session_on_archived_plan_remains_visible_with_effective_usage_and_step()
    {
        var details = await this.GetDetailAsync(new BrewSessionDetailsQuery(session5Id));

        Assert.Equal(
            new BrewSessionSummary(
                session5Id,
                plan7Id,
                revision9Id,
                null,
                "Cancelled",
                DateTimeOffset.Parse("2026-10-13T09:05:00Z"),
                null,
                DateTimeOffset.Parse("2026-10-13T10:15:00Z"),
                DateTimeOffset.Parse("2026-10-13T09:05:00Z"),
                DateTimeOffset.Parse("2026-10-13T10:30:00Z"),
                null
            ),
            details.Metadata
        );
        Assert.Equal(
            new BrewSessionFrozenPlanReference(plan7Id, revision9Id, 1, "Saved Revision 9"),
            details.FrozenPlanReference
        );
        Assert.False(details.RemindersEnabled);
        Assert.Null(details.InternalNotes);
        Assert.Null(details.PublicNotes);
        Assert.Equal(
            new BrewSessionActualIngredient(
                usage4Id,
                usageRevision6Id,
                1,
                null,
                null,
                "AssumedAvailable",
                "Saved tablet",
                null,
                2m,
                "each",
                "FiningOrProcessingAid",
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                null,
                DateTimeOffset.Parse("2026-10-13T09:17:00Z"),
                DateTimeOffset.Parse("2026-10-13T09:26:00Z"),
                null
            ),
            Assert.Single(details.ActualIngredients)
        );
        Assert.Equal(
            new BrewSessionActualStep(
                actualStep3Id,
                null,
                null,
                "Wait",
                "Stopped hold",
                0,
                "Cancelled",
                null,
                null,
                null,
                null,
                null,
                null
            ),
            Assert.Single(details.ActualSteps)
        );
    }

    [Fact, Trait("GetScenario", "sessions.detail")]
    public async Task Unknown_and_foreign_sessions_return_not_found_in_one_select()
    {
        var cases = new[]
        {
            (ReadFixtureIds.OwnerA, new BrewSessionDetailsQuery(missingSessionId, false)),
            (ReadFixtureIds.OwnerA, new BrewSessionDetailsQuery(missingSessionId, true)),
            (ReadFixtureIds.OwnerB, new BrewSessionDetailsQuery(session1Id, false)),
            (ReadFixtureIds.OwnerB, new BrewSessionDetailsQuery(session1Id, true)),
            (ReadFixtureIds.OwnerB, new BrewSessionDetailsQuery(session4Id, false)),
            (ReadFixtureIds.OwnerB, new BrewSessionDetailsQuery(session4Id, true)),
            (ReadFixtureIds.OwnerB, new BrewSessionDetailsQuery(session5Id, false)),
            (ReadFixtureIds.OwnerB, new BrewSessionDetailsQuery(session5Id, true)),
        };

        foreach (var (owner, query) in cases)
        {
            var session = this.fixture.CreateSession(new TestActor(owner));
            var result = await session
                .GetRequiredService<IBrewSessionQueries>()
                .GetSessionAsync(query);

            Assert.Equal(new QueryError(QueryFailureKind.NotFound), result.Error);
            Assert.Equal(1, session.Recorder.SelectCount);
            VerifyNoChildQueries(session);
            VerifyReadBoundaries(session);
        }
    }

    [Fact, Trait("GetScenario", "sessions.detail")]
    public async Task Invalid_unauthenticated_owner_guard_and_cancelled_calls_execute_no_sql()
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var queries = session.GetRequiredService<IBrewSessionQueries>();

        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "query"),
            (await queries.GetSessionAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.InvalidRequest, "BrewSessionId"),
            (await queries.GetSessionAsync(new BrewSessionDetailsQuery(Guid.Empty, true))).Error
        );

        var anonymous = this.fixture.CreateSession(new TestActor(Guid.Empty));
        var anonymousQueries = anonymous.GetRequiredService<IBrewSessionQueries>();
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await anonymousQueries.GetSessionAsync(null!)).Error
        );
        Assert.Equal(
            new QueryError(QueryFailureKind.AuthenticationRequired),
            (await anonymousQueries.GetSessionAsync(new BrewSessionDetailsQuery(Guid.Empty))).Error
        );

        var repository = session.GetRequiredService<IBrewSessionRepository>();
        await Assert.ThrowsAsync<ArgumentException>(() =>
            repository.GetSessionAsync(Guid.Empty, new BrewSessionDetailsQuery(session1Id))
        );
        await Assert.ThrowsAsync<ArgumentNullException>(() =>
            repository.GetSessionAsync(ReadFixtureIds.OwnerA, null!)
        );

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            queries.GetSessionAsync(null!, cancelled.Token)
        );
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            repository.GetSessionAsync(Guid.Empty, null!, cancelled.Token)
        );

        foreach (var call in new[] { session, anonymous })
        {
            Assert.Empty(call.Recorder.Commands);
            call.Recorder.AssertZeroMutations();
            Assert.Empty(call.Context.ChangeTracker.Entries());
        }
    }

    private async Task<BrewSessionDetails> GetDetailAsync(BrewSessionDetailsQuery query)
    {
        var session = this.fixture.CreateSession(new TestActor(ReadFixtureIds.OwnerA));
        var result = await session.GetRequiredService<IBrewSessionQueries>().GetSessionAsync(query);
        Assert.True(result.IsSuccess, $"Unexpected error: {result.Error}");
        Assert.Equal(3, session.Recorder.SelectCount);
        VerifyReadBoundaries(session);

        var rootSql = session.Recorder.Commands[0];
        var usageSql = session.Recorder.Commands[1];
        var stepSql = session.Recorder.Commands[2];
        Assert.Contains("brew_session", rootSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_plan_revision", rootSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_ingredient_usage", usageSql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("brew_usage_revision", usageSql, StringComparison.OrdinalIgnoreCase);
        Assert.Matches(@"(?i)(?:\w+\.)?""?current_revision_id""?\s+IS\s+NOT\s+NULL", usageSql);
        Assert.Contains("is_void", usageSql, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch(
            @"(?i)(?:\bis_void\s*=\s*false|\bNOT\s*\(?\s*(?:\w+\.)?""?is_void""?)",
            usageSql
        );
        Assert.Contains("brew_session_step", stepSql, StringComparison.OrdinalIgnoreCase);

        return Assert.IsType<BrewSessionDetails>(result.Value);
    }

    private static void VerifyNoChildQueries(QuerySession session)
    {
        Assert.All(
            session.Recorder.Commands,
            sql =>
            {
                Assert.DoesNotContain(
                    "brew_ingredient_usage",
                    sql,
                    StringComparison.OrdinalIgnoreCase
                );
                Assert.DoesNotContain(
                    "brew_usage_revision",
                    sql,
                    StringComparison.OrdinalIgnoreCase
                );
                Assert.DoesNotContain("brew_session_step", sql, StringComparison.OrdinalIgnoreCase);
            }
        );
    }

    private static void VerifyReadBoundaries(QuerySession session)
    {
        session.Recorder.AssertZeroMutations();
        Assert.Empty(session.Context.ChangeTracker.Entries());
        Assert.All(
            session.Recorder.Commands,
            sql =>
            {
                Assert.DoesNotMatch(
                    @"(?i)\b(?:FROM|JOIN)\s+(?:""?brew""?\.)?""?(?:brew_plan|brew_plan_ingredient|brew_plan_step|brew_plan_equipment|brew_plan_water|brew_plan_water_addition|inventory_item|inventory_transaction|inventory_valuation|canonical_ingredient|recipe|recipe_version|brew_measurement|brew_calculation|brew_event|brew_equipment_use|packaging_entry|usage_ledger_allocation|domain_operation)""?(?=\s|$)",
                    sql
                );
                foreach (
                    var excluded in new[]
                    {
                        "concurrency_version",
                        "current_calculation_id",
                        "valuation_id",
                        "operation_id",
                        "canonical_ingredient_id",
                        "source_recipe_version_id",
                        "target_volume_ml",
                        "beer_style_id",
                    }
                )
                {
                    Assert.DoesNotContain(excluded, sql, StringComparison.OrdinalIgnoreCase);
                }
            }
        );
    }
}
