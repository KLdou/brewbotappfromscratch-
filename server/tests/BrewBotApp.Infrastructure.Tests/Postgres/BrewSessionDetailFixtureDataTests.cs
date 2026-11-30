using System.Security.Cryptography;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewSessionDetailFixtureDataTests
{
    private static readonly DateTimeOffset fixtureTime = new(2026, 10, 13, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Factories_supply_exact_new_owned_rows_in_id_order()
    {
        var steps = BrewSessionDetailFixtureData.CreateSteps();
        var usages = BrewSessionDetailFixtureData.CreateUsages();
        var revisions = BrewSessionDetailFixtureData.CreateRevisions();
        var operations = BrewSessionDetailFixtureData.CreateOperations();

        AssertIds("2e", 3, steps.Select(x => (x.Id, x.UserId)));
        AssertIds("2f", 5, usages.Select(x => (x.Id, x.UserId)));
        AssertIds("30", 6, revisions.Select(x => (x.Id, x.UserId)));
        AssertIds("31", 6, operations.Select(x => (x.Id, x.UserId)));
    }

    [Fact]
    public void Steps_preserve_equal_position_hierarchy_estimates_and_actual_timestamps()
    {
        var steps = BrewSessionDetailFixtureData.CreateSteps();
        Assert.Collection(
            steps,
            root =>
            {
                Assert.Equal(
                    (
                        BrewPlanFixtureIds.Session1,
                        BrewPlanFixtureIds.Plan3,
                        BrewPlanFixtureIds.Revision5
                    ),
                    (root.BrewSessionId, root.BrewPlanId, root.PlanRevisionId)
                );
                Assert.Equal(BrewPlanFixtureIds.Step7, root.PlanStepId);
                Assert.Null(root.ParentStepId);
                Assert.Equal(
                    ("Timed", "Actual mash rest", 1, "Completed"),
                    (root.Kind, root.NameSnapshot, root.Position, root.Status)
                );
                Assert.Equal(
                    (Time(5), Time(35), Time(8), Time(40), Time(42)),
                    (
                        root.EstimatedStartAt,
                        root.EstimatedEndAt,
                        root.ActualStartAt,
                        root.ActualEndAt,
                        root.ConfirmedAt
                    )
                );
                Assert.Equal("Rest needed extra minutes", root.Notes);
            },
            child =>
            {
                Assert.Equal(
                    (
                        BrewPlanFixtureIds.Session1,
                        BrewPlanFixtureIds.Plan3,
                        BrewPlanFixtureIds.Revision5
                    ),
                    (child.BrewSessionId, child.BrewPlanId, child.PlanRevisionId)
                );
                Assert.Equal(BrewPlanFixtureIds.Step8, child.PlanStepId);
                Assert.Equal(Id("2e", 1), child.ParentStepId);
                Assert.Equal(
                    ("Action", "Mash check", 1, "Active"),
                    (child.Kind, child.NameSnapshot, child.Position, child.Status)
                );
                Assert.Equal(
                    (Time(10), null, Time(13), null, null),
                    (
                        child.EstimatedStartAt,
                        child.EstimatedEndAt,
                        child.ActualStartAt,
                        child.ActualEndAt,
                        child.ConfirmedAt
                    )
                );
                Assert.Null(child.Notes);
            },
            stopped =>
            {
                Assert.Equal(
                    (
                        BrewPlanFixtureIds.Session5,
                        BrewPlanFixtureIds.Plan7,
                        BrewPlanFixtureIds.Revision9
                    ),
                    (stopped.BrewSessionId, stopped.BrewPlanId, stopped.PlanRevisionId)
                );
                Assert.Null(stopped.PlanStepId);
                Assert.Null(stopped.ParentStepId);
                Assert.Equal(
                    ("Wait", "Stopped hold", 0, "Cancelled"),
                    (stopped.Kind, stopped.NameSnapshot, stopped.Position, stopped.Status)
                );
                Assert.Equal(
                    (null, null, null, null, null),
                    (
                        stopped.EstimatedStartAt,
                        stopped.EstimatedEndAt,
                        stopped.ActualStartAt,
                        stopped.ActualEndAt,
                        stopped.ConfirmedAt
                    )
                );
                Assert.Null(stopped.Notes);
            }
        );
        Assert.All(
            steps,
            x =>
                Assert.Equal(
                    (Time(5), Time(45), 1L),
                    (x.CreatedAt, x.UpdatedAt, x.ConcurrencyVersion)
                )
        );
    }

    [Fact]
    public void Usage_headers_have_exact_frozen_anchors_and_selected_revisions()
    {
        var usages = BrewSessionDetailFixtureData.CreateUsages();
        Assert.Equal(
            new[]
            {
                (
                    BrewPlanFixtureIds.Session1,
                    BrewPlanFixtureIds.Plan3,
                    BrewPlanFixtureIds.Revision5,
                    (Guid?)Id("30", 2)
                ),
                (
                    BrewPlanFixtureIds.Session1,
                    BrewPlanFixtureIds.Plan3,
                    BrewPlanFixtureIds.Revision5,
                    (Guid?)Id("30", 3)
                ),
                (
                    BrewPlanFixtureIds.Session1,
                    BrewPlanFixtureIds.Plan3,
                    BrewPlanFixtureIds.Revision5,
                    (Guid?)Id("30", 5)
                ),
                (
                    BrewPlanFixtureIds.Session5,
                    BrewPlanFixtureIds.Plan7,
                    BrewPlanFixtureIds.Revision9,
                    (Guid?)Id("30", 6)
                ),
                (
                    BrewPlanFixtureIds.Session2,
                    BrewPlanFixtureIds.Plan4,
                    BrewPlanFixtureIds.Revision6,
                    null
                ),
            },
            usages.Select(u =>
                (u.BrewSessionId, u.BrewPlanId, u.PlanRevisionId, u.CurrentRevisionId)
            )
        );
        var tracked = Assert.Single(usages, u => u.StockMode == "Tracked");
        Assert.Equal(Id("2f", 1), tracked.Id);
        Assert.Equal(BrewPlanFixtureIds.Ingredient7, tracked.PlanIngredientId);
        Assert.Equal(ReadFixtureIds.OwnerAPilsnerPackage1, tracked.InventoryItemId);
        Assert.Equal(ReadFixtureIds.PilsnerMalt, tracked.CanonicalIngredientId);
        Assert.All(
            usages.Skip(1),
            u =>
            {
                Assert.Equal("AssumedAvailable", u.StockMode);
                Assert.Null(u.PlanIngredientId);
                Assert.Null(u.InventoryItemId);
                Assert.Null(u.CanonicalIngredientId);
            }
        );
        Assert.All(
            usages,
            x =>
                Assert.Equal(
                    (Time(10), Time(45), 1L),
                    (x.CreatedAt, x.UpdatedAt, x.ConcurrencyVersion)
                )
        );
    }

    [Fact]
    public void Revisions_distinguish_saved_quantities_void_history_and_unknown_occurrence()
    {
        var rows = BrewSessionDetailFixtureData.CreateRevisions();
        Assert.Equal(
            new[]
            {
                (
                    Id("2f", 1),
                    1,
                    "Saved lot P-04",
                    105m,
                    "g",
                    (DateTimeOffset?)Time(12),
                    false,
                    "Malt"
                ),
                (Id("2f", 1), 2, "Saved lot P-04", 96.25m, "g", Time(12), false, "Malt"),
                (Id("2f", 2), 1, "Saved acid sample", 2.125m, "ml", null, false, "WaterAddition"),
                (
                    Id("2f", 3),
                    1,
                    "Saved erroneous addition",
                    5m,
                    "g",
                    Time(15),
                    false,
                    (string?)null
                ),
                (Id("2f", 3), 2, "Saved erroneous addition", 0m, "g", Time(15), true, null),
                (
                    Id("2f", 4),
                    1,
                    "Saved tablet",
                    2m,
                    "each",
                    Time(17),
                    false,
                    "FiningOrProcessingAid"
                ),
            },
            rows.Select(x =>
                (
                    x.UsageId,
                    x.RevisionNumber,
                    x.OriginalName,
                    x.Amount,
                    x.Unit,
                    x.OccurredAt,
                    x.IsVoid,
                    x.IngredientKind
                )
            )
        );
        Assert.All(
            rows.Take(2),
            x =>
            {
                Assert.Equal(ReadFixtureIds.PilsnerMalt, x.CanonicalAtUseId);
                Assert.Equal("Milled", x.GrainState);
                Assert.Equal(4.2m, x.MoisturePercent);
                Assert.Equal(0m, x.ColorEbc);
                Assert.Equal(80m, x.ExtractPercent);
                Assert.Equal("DryBasis", x.ExtractBasis);
            }
        );
        Assert.Equal("Corrected actual amount", rows[1].Notes);
        Assert.Equal(10m, rows[2].ConcentrationPercent);
        Assert.Equal("MassFraction", rows[2].ConcentrationBasis);
        Assert.Equal(1.12m, rows[2].DensityGPerMl);
        Assert.Equal("Duplicate entry was voided", rows[4].Notes);
        Assert.All(rows, x => Assert.Null(x.ValuationId));
    }

    [Fact]
    public void Every_historical_revision_has_its_own_committed_operation_in_the_same_context()
    {
        var usages = BrewSessionDetailFixtureData.CreateUsages().ToDictionary(u => u.Id);
        var revisions = BrewSessionDetailFixtureData.CreateRevisions();
        var operations = BrewSessionDetailFixtureData.CreateOperations();
        Assert.Equal(6, revisions.Count);
        Assert.Equal(6, operations.Count);
        for (var i = 0; i < revisions.Count; i++)
        {
            var revision = revisions[i];
            var usage = usages[revision.UsageId];
            var operation = operations[i];
            var number = i + 1;
            var time = Time(20 + number);
            var key = $"fixture-brew-session-detail:usage:{number}";
            var hash = Convert
                .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))
                .ToLowerInvariant();
            var kind = number switch
            {
                2 => "FixtureCorrectUsage",
                5 => "FixtureVoidUsage",
                _ => "FixtureRecordUsage",
            };

            Assert.Equal(operation.Id, revision.OperationId);
            Assert.Equal(usage.UserId, revision.UserId);
            Assert.Equal(usage.BrewSessionId, revision.BrewSessionId);
            Assert.Equal(usage.UserId, operation.UserId);
            Assert.Equal(usage.BrewSessionId, operation.TargetSessionId);
            Assert.Equal(usage.BrewPlanId, operation.TargetPlanId);
            Assert.Equal(
                ("Committed", key, hash, kind),
                (operation.Status, operation.IdempotencyKey, operation.RequestHash, operation.Kind)
            );
            Assert.Equal(time, revision.CreatedAt);
            Assert.Equal(time, operation.CommittedAt);
            Assert.Equal(
                (time, time, 1L),
                (operation.CreatedAt, operation.UpdatedAt, operation.ConcurrencyVersion)
            );
            Assert.Null(operation.CandidateUsageRevisionId);
            Assert.Null(operation.ConfirmedAt);
        }
    }

    [Fact]
    public void Factories_return_fresh_detached_instances()
    {
        AssertFresh(BrewSessionDetailFixtureData.CreateSteps);
        AssertFresh(BrewSessionDetailFixtureData.CreateUsages);
        AssertFresh(BrewSessionDetailFixtureData.CreateRevisions);
        AssertFresh(BrewSessionDetailFixtureData.CreateOperations);
    }

    private static void AssertFresh<TRow>(Func<IReadOnlyList<TRow>> factory)
        where TRow : class
    {
        var first = factory();
        var second = factory();
        Assert.NotEmpty(first);
        Assert.Equal(first.Count, second.Count);
        Assert.NotSame(first, second);
        for (var i = 0; i < first.Count; i++)
        {
            Assert.NotSame(first[i], second[i]);
        }
    }

    private static void AssertIds(
        string prefix,
        int count,
        IEnumerable<(Guid Id, Guid UserId)> rows
    )
    {
        Assert.Equal(
            Enumerable.Range(1, count).Select(n => (Id(prefix, n), ReadFixtureIds.OwnerA)),
            rows
        );
    }

    private static Guid Id(string prefix, int number) =>
        Guid.Parse($"000000{prefix}-0000-0000-0000-{number:000000000000}");

    private static DateTimeOffset Time(int minutes) => fixtureTime.AddMinutes(minutes);
}
