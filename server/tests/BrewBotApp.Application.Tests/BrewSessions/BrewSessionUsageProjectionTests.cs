using static BrewBotApp.Application.BrewSessions.BrewSessionUsageProjection;

namespace BrewBotApp.Application.Tests.BrewSessions;

public sealed class BrewSessionUsageProjectionTests
{
    private static readonly Guid sessionPlanId = Guid.Parse("11111111-1111-1111-1111-111111111101");
    private static readonly Guid plan2Id = Guid.Parse("11111111-1111-1111-1111-111111111102");
    private static readonly Guid plan3Id = Guid.Parse("11111111-1111-1111-1111-111111111103");
    private static readonly Guid plan4Id = Guid.Parse("11111111-1111-1111-1111-111111111104");

    private static readonly Guid canonicalC = Guid.Parse("22222222-2222-2222-2222-222222222201");
    private static readonly Guid canonicalD = Guid.Parse("22222222-2222-2222-2222-222222222202");

    private static readonly Guid pkgA = Guid.Parse("33333333-3333-3333-3333-333333333301");
    private static readonly Guid pkgB = Guid.Parse("33333333-3333-3333-3333-333333333302");

    private static readonly Guid line1 = Guid.Parse("44444444-4444-4444-4444-444444444401");
    private static readonly Guid line2 = Guid.Parse("44444444-4444-4444-4444-444444444402");
    private static readonly Guid lineP2A = Guid.Parse("44444444-4444-4444-4444-444444444411");
    private static readonly Guid lineP2B = Guid.Parse("44444444-4444-4444-4444-444444444412");
    private static readonly Guid lineP3 = Guid.Parse("44444444-4444-4444-4444-444444444421");
    private static readonly Guid lineP4 = Guid.Parse("44444444-4444-4444-4444-444444444431");

    private static readonly Guid res1 = Guid.Parse("55555555-5555-5555-5555-555555555501");
    private static readonly Guid res2 = Guid.Parse("55555555-5555-5555-5555-555555555502");
    private static readonly Guid resP2A = Guid.Parse("55555555-5555-5555-5555-555555555511");
    private static readonly Guid resP2B = Guid.Parse("55555555-5555-5555-5555-555555555512");
    private static readonly Guid resP3 = Guid.Parse("55555555-5555-5555-5555-555555555521");
    private static readonly Guid resP4 = Guid.Parse("55555555-5555-5555-5555-555555555531");

    private static readonly DateTimeOffset dtDec20 = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset dtDec30 = new(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly dDec20 = new(2026, 12, 20);
    private static readonly DateOnly dDec30 = new(2026, 12, 30);

    [Fact]
    public void Decision_100g_example_at_30g_cuts_future_plan_only_and_protects_sibling()
    {
        var input = new ProjectionInput(
            sessionPlanId,
            SessionIsActive: true,
            Packages: [new(pkgA, canonicalC, "g", 100m, 70m)],
            Reservations:
            [
                Res(res1, sessionPlanId, line1, canonicalC, null, "g", 20m, 0m, 20m, "Active"),
                Res(res2, sessionPlanId, line2, canonicalC, null, "g", 40m, 0m, 40m, "Active"),
                Res(
                    resP2A,
                    plan2Id,
                    lineP2A,
                    canonicalC,
                    null,
                    "g",
                    40m,
                    0m,
                    40m,
                    "Active",
                    at: dtDec30
                ),
            ],
            AffectedOwnLines: [new(line1, 0m, 30m)]
        );

        var result = Project(input);
        Assert.Equal(UsageProjectionStatus.Valid, result.Status);
        Assert.True(result.RequiresOtherPlanConfirmation);
        Assert.False(result.RequiresSiblingConfirmation);

        var own = Assert.Single(result.OwnChanges);
        Assert.Equal(res1, own.ReservationId);
        Assert.Equal(20m, own.NewFulfilledAmount);
        Assert.Equal(0m, own.NewReservedAmount);
        Assert.Equal("Fulfilled", own.NewStatus);

        var other = Assert.Single(result.OtherPlanChanges);
        Assert.Equal(resP2A, other.ReservationId);
        Assert.Equal(-10m, other.ReservedDelta);
        Assert.Equal(30m, other.NewReservedAmount);
        Assert.Equal(10m, other.ResultingDeficitAmount);
        Assert.Equal("Active", other.NewStatus);

        Assert.Empty(result.SiblingChanges);
    }

    [Fact]
    public void Decision_100g_example_at_70g_cuts_future_plan_then_sibling_leaving_30g()
    {
        var input = new ProjectionInput(
            sessionPlanId,
            SessionIsActive: true,
            Packages: [new(pkgA, canonicalC, "g", 100m, 30m)],
            Reservations:
            [
                Res(res1, sessionPlanId, line1, canonicalC, null, "g", 20m, 0m, 20m, "Active"),
                Res(res2, sessionPlanId, line2, canonicalC, null, "g", 40m, 0m, 40m, "Active"),
                Res(
                    resP2A,
                    plan2Id,
                    lineP2A,
                    canonicalC,
                    null,
                    "g",
                    40m,
                    0m,
                    40m,
                    "Active",
                    at: dtDec30
                ),
            ],
            AffectedOwnLines: [new(line1, 0m, 70m)]
        );

        var result = Project(input);
        Assert.Equal(UsageProjectionStatus.Valid, result.Status);
        Assert.True(result.RequiresOtherPlanConfirmation);
        Assert.True(result.RequiresSiblingConfirmation);

        var other = Assert.Single(result.OtherPlanChanges);
        Assert.Equal(resP2A, other.ReservationId);
        Assert.Equal(-40m, other.ReservedDelta);
        Assert.Equal(0m, other.NewReservedAmount);
        Assert.Equal(40m, other.ResultingDeficitAmount);
        Assert.Equal("Active", other.NewStatus);

        var sibling = Assert.Single(result.SiblingChanges);
        Assert.Equal(res2, sibling.ReservationId);
        Assert.Equal(-10m, sibling.ReservedDelta);
        Assert.Equal(30m, sibling.NewReservedAmount);
        Assert.Equal(10m, sibling.ResultingDeficitAmount);
        Assert.Equal("Active", sibling.NewStatus);
    }

    [Fact]
    public void Same_canonical_swap_A_0_to_25_and_B_60_to_35_leaves_P2_60_and_own_unchanged()
    {
        var input = new ProjectionInput(
            sessionPlanId,
            SessionIsActive: true,
            Packages: [new(pkgA, canonicalC, "g", 0m, 25m), new(pkgB, canonicalC, "g", 60m, 35m)],
            Reservations:
            [
                Res(res1, sessionPlanId, line1, canonicalC, null, "g", 25m, 25m, 0m, "Fulfilled"),
                Res(
                    resP2A,
                    plan2Id,
                    lineP2A,
                    canonicalC,
                    null,
                    "g",
                    60m,
                    0m,
                    60m,
                    "Active",
                    at: dtDec30
                ),
            ],
            AffectedOwnLines: [new(line1, 25m, 25m)]
        );

        var result = Project(input);
        Assert.Equal(UsageProjectionStatus.Valid, result.Status);
        Assert.Empty(result.AllChanges);
        Assert.False(result.RequiresOtherPlanConfirmation);
        Assert.False(result.RequiresSiblingConfirmation);
    }

    [Fact]
    public void Same_line_full_and_partial_swap_emit_zero_changes_without_drift()
    {
        var fullSwap = new ProjectionInput(
            sessionPlanId,
            SessionIsActive: true,
            Packages: [new(pkgA, canonicalC, "g", 0m, 30m), new(pkgB, canonicalC, "g", 50m, 20m)],
            Reservations:
            [
                Res(res1, sessionPlanId, line1, canonicalC, null, "g", 30m, 30m, 0m, "Fulfilled"),
            ],
            AffectedOwnLines: [new(line1, 30m, 30m)]
        );
        var fullResult = Project(fullSwap);
        Assert.Equal(UsageProjectionStatus.Valid, fullResult.Status);
        Assert.Empty(fullResult.AllChanges);

        var partialSwap = new ProjectionInput(
            sessionPlanId,
            SessionIsActive: true,
            Packages: [new(pkgA, canonicalC, "g", 0m, 20m), new(pkgB, canonicalC, "g", 50m, 30m)],
            Reservations:
            [
                Res(res1, sessionPlanId, line1, canonicalC, null, "g", 50m, 20m, 30m, "Active"),
            ],
            AffectedOwnLines: [new(line1, 20m, 20m)]
        );
        var partialResult = Project(partialSwap);
        Assert.Equal(UsageProjectionStatus.Valid, partialResult.Status);
        Assert.Empty(partialResult.AllChanges);
    }

    [Fact]
    public void Cross_pool_swap_restores_old_pool_line_and_cuts_short_new_pool_other_plan()
    {
        var input = new ProjectionInput(
            sessionPlanId,
            SessionIsActive: true,
            Packages: [new(pkgA, canonicalC, "g", 0m, 25m), new(pkgB, canonicalD, "g", 40m, 15m)],
            Reservations:
            [
                Res(res1, sessionPlanId, line1, canonicalC, null, "g", 25m, 25m, 0m, "Fulfilled"),
                Res(res2, sessionPlanId, line2, canonicalD, null, "g", 25m, 0m, 0m, "Active"),
                Res(
                    resP2A,
                    plan2Id,
                    lineP2A,
                    canonicalD,
                    null,
                    "g",
                    30m,
                    0m,
                    30m,
                    "Active",
                    at: dtDec30
                ),
            ],
            AffectedOwnLines: [new(line1, 25m, 0m), new(line2, 0m, 25m)]
        );

        var result = Project(input);
        Assert.Equal(UsageProjectionStatus.Valid, result.Status);
        Assert.True(result.RequiresOtherPlanConfirmation);
        Assert.False(result.RequiresSiblingConfirmation);

        var rev1 = result.OwnChanges.Single(c => c.ReservationId == res1);
        Assert.Equal(UsageReservationChangeKind.OwnFulfillmentReversal, rev1.Kind);
        Assert.Equal(0m, rev1.NewFulfilledAmount);
        Assert.Equal(25m, rev1.NewReservedAmount);
        Assert.Equal("Active", rev1.NewStatus);

        var ful2 = result.OwnChanges.Single(c => c.ReservationId == res2);
        Assert.Equal(UsageReservationChangeKind.OwnFulfillment, ful2.Kind);
        Assert.Equal(25m, ful2.NewFulfilledAmount);
        Assert.Equal("Fulfilled", ful2.NewStatus);

        var cutP2 = Assert.Single(result.OtherPlanChanges);
        Assert.Equal(resP2A, cutP2.ReservationId);
        Assert.Equal(-15m, cutP2.ReservedDelta);
        Assert.Equal(15m, cutP2.NewReservedAmount);
        Assert.Equal(15m, cutP2.ResultingDeficitAmount);
    }

    [Fact]
    public void Overuse_30_to_25_keeps_fulfilled_and_25_to_15_restores_5_and_void_excess_keeps_fulfilled()
    {
        var step1 = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 10m, 15m)],
                Reservations:
                [
                    Res(
                        res1,
                        sessionPlanId,
                        line1,
                        canonicalC,
                        null,
                        "g",
                        20m,
                        20m,
                        0m,
                        "Fulfilled"
                    ),
                ],
                AffectedOwnLines: [new(line1, 30m, 25m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, step1.Status);
        Assert.Empty(step1.AllChanges);

        var step2 = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 15m, 25m)],
                Reservations:
                [
                    Res(
                        res1,
                        sessionPlanId,
                        line1,
                        canonicalC,
                        null,
                        "g",
                        20m,
                        20m,
                        0m,
                        "Fulfilled"
                    ),
                ],
                AffectedOwnLines: [new(line1, 25m, 15m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, step2.Status);
        var rev = Assert.Single(step2.OwnChanges);
        Assert.Equal(15m, rev.NewFulfilledAmount);
        Assert.Equal(5m, rev.NewReservedAmount);
        Assert.Equal("Active", rev.NewStatus);

        var voidExcess = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 0m, 15m)],
                Reservations:
                [
                    Res(
                        res1,
                        sessionPlanId,
                        line1,
                        canonicalC,
                        null,
                        "g",
                        20m,
                        20m,
                        0m,
                        "Fulfilled"
                    ),
                ],
                AffectedOwnLines: [new(line1, 35m, 20m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, voidExcess.Status);
        Assert.Empty(voidExcess.AllChanges);
    }

    [Fact]
    public void Association_reversal_25_to_15_with_3_free_restores_3_only_without_cutting_other_plans()
    {
        var input = new ProjectionInput(
            sessionPlanId,
            SessionIsActive: true,
            Packages: [new(pkgA, canonicalC, "g", 43m, 43m)],
            Reservations:
            [
                Res(res1, sessionPlanId, line1, canonicalC, null, "g", 25m, 25m, 0m, "Fulfilled"),
                Res(
                    resP2A,
                    plan2Id,
                    lineP2A,
                    canonicalC,
                    null,
                    "g",
                    40m,
                    0m,
                    40m,
                    "Active",
                    at: dtDec30
                ),
            ],
            AffectedOwnLines: [new(line1, 25m, 15m)]
        );

        var result = Project(input);
        Assert.Equal(UsageProjectionStatus.Valid, result.Status);
        Assert.Empty(result.OtherPlanChanges);
        Assert.Empty(result.SiblingChanges);

        var rev = Assert.Single(result.OwnChanges);
        Assert.Equal(15m, rev.NewFulfilledAmount);
        Assert.Equal(3m, rev.NewReservedAmount);
        Assert.Equal(7m, rev.ResultingDeficitAmount);
        Assert.Equal("Active", rev.NewStatus);
    }

    [Fact]
    public void Reassignment_and_unlink_at_unchanged_physical_balance_update_reservations_without_cuts()
    {
        var reassign = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 80m, 80m)],
                Reservations:
                [
                    Res(
                        res1,
                        sessionPlanId,
                        line1,
                        canonicalC,
                        null,
                        "g",
                        20m,
                        20m,
                        0m,
                        "Fulfilled"
                    ),
                    Res(res2, sessionPlanId, line2, canonicalC, null, "g", 40m, 0m, 40m, "Active"),
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        40m,
                        0m,
                        40m,
                        "Active",
                        at: dtDec30
                    ),
                ],
                AffectedOwnLines: [new(line1, 20m, 0m), new(line2, 0m, 20m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, reassign.Status);
        Assert.Empty(reassign.OtherPlanChanges);
        Assert.Empty(reassign.SiblingChanges);
        var c1 = reassign.OwnChanges.Single(c => c.ReservationId == res1);
        var c2 = reassign.OwnChanges.Single(c => c.ReservationId == res2);
        Assert.Equal(0m, c1.NewFulfilledAmount);
        Assert.Equal(20m, c1.NewReservedAmount);
        Assert.Equal(20m, c2.NewFulfilledAmount);
        Assert.Equal(20m, c2.NewReservedAmount);

        var unlink = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 80m, 80m)],
                Reservations:
                [
                    Res(
                        res1,
                        sessionPlanId,
                        line1,
                        canonicalC,
                        null,
                        "g",
                        20m,
                        20m,
                        0m,
                        "Fulfilled"
                    ),
                    Res(res2, sessionPlanId, line2, canonicalC, null, "g", 40m, 0m, 40m, "Active"),
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        40m,
                        0m,
                        40m,
                        "Active",
                        at: dtDec30
                    ),
                ],
                AffectedOwnLines: [new(line1, 20m, 0m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, unlink.Status);
        Assert.Empty(unlink.OtherPlanChanges);
        Assert.Empty(unlink.SiblingChanges);
        var u1 = Assert.Single(unlink.OwnChanges);
        Assert.Equal(0m, u1.NewFulfilledAmount);
        Assert.Equal(0m, u1.NewReservedAmount);
        Assert.Equal(20m, u1.ResultingDeficitAmount);
    }

    [Fact]
    public void No_session_line_usage_and_terminal_correction_affect_other_plans_without_own_changes()
    {
        var noLine = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 50m, 30m)],
                Reservations:
                [
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        40m,
                        0m,
                        40m,
                        "Active",
                        at: dtDec30
                    ),
                ],
                AffectedOwnLines: []
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, noLine.Status);
        Assert.Empty(noLine.OwnChanges);
        Assert.Equal(-10m, Assert.Single(noLine.OtherPlanChanges).ReservedDelta);

        var terminal = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: false,
                Packages: [new(pkgA, canonicalC, "g", 50m, 30m)],
                Reservations:
                [
                    Res(
                        res1,
                        sessionPlanId,
                        line1,
                        canonicalC,
                        null,
                        "g",
                        20m,
                        20m,
                        0m,
                        "Fulfilled"
                    ),
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        40m,
                        0m,
                        40m,
                        "Active",
                        at: dtDec30
                    ),
                ],
                AffectedOwnLines: [new(line1, 20m, 0m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, terminal.Status);
        Assert.Empty(terminal.OwnChanges);
        Assert.Equal(-10m, Assert.Single(terminal.OtherPlanChanges).ReservedDelta);
    }

    [Fact]
    public void Date_tie_with_two_rows_from_P1_and_one_from_P2_requires_clarification_with_no_executable_cuts()
    {
        var baseInput = new ProjectionInput(
            sessionPlanId,
            SessionIsActive: true,
            Packages: [new(pkgA, canonicalC, "g", 60m, 45m)],
            Reservations:
            [
                Res(
                    resP2A,
                    plan2Id,
                    lineP2A,
                    canonicalC,
                    null,
                    "g",
                    20m,
                    0m,
                    20m,
                    "Active",
                    at: dtDec30
                ),
                Res(
                    resP2B,
                    plan2Id,
                    lineP2B,
                    canonicalC,
                    null,
                    "g",
                    20m,
                    0m,
                    20m,
                    "Active",
                    at: dtDec30
                ),
                Res(
                    resP3,
                    plan3Id,
                    lineP3,
                    canonicalC,
                    null,
                    "g",
                    20m,
                    0m,
                    20m,
                    "Active",
                    at: dtDec30
                ),
            ],
            AffectedOwnLines: []
        );

        var ambiguous = Project(baseInput);
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, ambiguous.Status);
        Assert.Empty(ambiguous.AllChanges);
        Assert.False(ambiguous.RequiresOtherPlanConfirmation);
        Assert.NotNull(ambiguous.Clarification);
        Assert.Equal([plan2Id, plan3Id], ambiguous.Clarification!.CandidatePlanIds);
        Assert.Equal(15m, ambiguous.Clarification.RemainingShortageAmount);

        // Explicit alternate choice picks plan3Id
        var poolKey = new ReservationPoolKey(
            UsageReservationPoolScope.CanonicalPool,
            canonicalC,
            "g"
        );
        var chosen = Project(
            baseInput with
            {
                ExplicitAffectedPlanChoices = [new(poolKey, plan3Id)],
            }
        );
        Assert.Equal(UsageProjectionStatus.Valid, chosen.Status);
        var cut = Assert.Single(chosen.OtherPlanChanges);
        Assert.Equal(plan3Id, cut.BrewPlanId);
        Assert.Equal(-15m, cut.ReservedDelta);
    }

    [Fact]
    public void Missing_date_requires_clarification_and_multiple_cuts_require_choice_at_each_unresolved_rank()
    {
        var poolKey = new ReservationPoolKey(
            UsageReservationPoolScope.CanonicalPool,
            canonicalC,
            "g"
        );
        var missingDate = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 60m, 50m)],
                Reservations:
                [
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        30m,
                        0m,
                        30m,
                        "Active",
                        at: dtDec30
                    ),
                    Res(resP3, plan3Id, lineP3, canonicalC, null, "g", 30m, 0m, 30m, "Active"),
                ],
                AffectedOwnLines: []
            )
        );
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, missingDate.Status);
        Assert.Equal([plan2Id, plan3Id], missingDate.Clarification!.CandidatePlanIds);

        var threeTied = new ProjectionInput(
            sessionPlanId,
            SessionIsActive: true,
            Packages: [new(pkgA, canonicalC, "g", 60m, 25m)],
            Reservations:
            [
                Res(
                    resP2A,
                    plan2Id,
                    lineP2A,
                    canonicalC,
                    null,
                    "g",
                    20m,
                    0m,
                    20m,
                    "Active",
                    on: dDec30
                ),
                Res(
                    resP3,
                    plan3Id,
                    lineP3,
                    canonicalC,
                    null,
                    "g",
                    20m,
                    0m,
                    20m,
                    "Active",
                    on: dDec30
                ),
                Res(
                    resP4,
                    plan4Id,
                    lineP4,
                    canonicalC,
                    null,
                    "g",
                    20m,
                    0m,
                    20m,
                    "Active",
                    on: dDec30
                ),
            ],
            AffectedOwnLines: []
        );

        var rank1 = Project(threeTied);
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, rank1.Status);
        Assert.Equal([plan2Id, plan3Id, plan4Id], rank1.Clarification!.CandidatePlanIds);
        Assert.Empty(rank1.Clarification.ResolvedChoicePrefix);

        var rank2 = Project(
            threeTied with
            {
                ExplicitAffectedPlanChoices = [new(poolKey, plan3Id)],
            }
        );
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, rank2.Status);
        Assert.Equal([plan2Id, plan4Id], rank2.Clarification!.CandidatePlanIds);
        Assert.Equal(15m, rank2.Clarification.RemainingShortageAmount);
        Assert.Equal(
            [new ScopedPlanChoice(poolKey, plan3Id)],
            rank2.Clarification.ResolvedChoicePrefix
        );

        var resolved = Project(
            threeTied with
            {
                ExplicitAffectedPlanChoices = [new(poolKey, plan3Id), new(poolKey, plan4Id)],
            }
        );
        Assert.Equal(UsageProjectionStatus.Valid, resolved.Status);
        Assert.Equal(2, resolved.OtherPlanChanges.Count);
        Assert.Equal(plan3Id, resolved.OtherPlanChanges[0].BrewPlanId);
        Assert.Equal(-20m, resolved.OtherPlanChanges[0].ReservedDelta);
        Assert.Equal(plan4Id, resolved.OtherPlanChanges[1].BrewPlanId);
        Assert.Equal(-15m, resolved.OtherPlanChanges[1].ReservedDelta);
    }

    [Fact]
    public void Stale_unrelated_unused_and_duplicate_explicit_targets_return_invalid()
    {
        var poolKey = new ReservationPoolKey(
            UsageReservationPoolScope.CanonicalPool,
            canonicalC,
            "g"
        );
        var input = new ProjectionInput(
            sessionPlanId,
            SessionIsActive: true,
            Packages: [new(pkgA, canonicalC, "g", 60m, 45m)],
            Reservations:
            [
                Res(
                    resP2A,
                    plan2Id,
                    lineP2A,
                    canonicalC,
                    null,
                    "g",
                    30m,
                    0m,
                    30m,
                    "Active",
                    at: dtDec30
                ),
                Res(
                    resP3,
                    plan3Id,
                    lineP3,
                    canonicalC,
                    null,
                    "g",
                    30m,
                    0m,
                    30m,
                    "Active",
                    at: dtDec30
                ),
            ],
            AffectedOwnLines: []
        );

        Assert.Equal(
            UsageProjectionStatus.Invalid,
            Project(input with { ExplicitAffectedPlanChoices = [new(poolKey, plan4Id)] }).Status
        );
        Assert.Equal(
            UsageProjectionStatus.Invalid,
            Project(
                input with
                {
                    ExplicitAffectedPlanChoices = [new(poolKey, plan2Id), new(poolKey, plan3Id)],
                }
            ).Status
        );
        Assert.Equal(
            UsageProjectionStatus.Invalid,
            Project(
                input with
                {
                    ExplicitAffectedPlanChoices = [new(poolKey, plan2Id), new(poolKey, plan2Id)],
                }
            ).Status
        );
        Assert.Equal(
            UsageProjectionStatus.Invalid,
            Project(
                input with
                {
                    ExplicitAffectedPlanChoices = [new(poolKey, sessionPlanId)],
                }
            ).Status
        );
    }

    [Fact]
    public void C1_rank_retry_preserves_auto_selected_higher_rank_and_multi_scope_allows_same_plan_in_package_and_pool()
    {
        var poolKey = new ReservationPoolKey(
            UsageReservationPoolScope.CanonicalPool,
            canonicalC,
            "g"
        );
        // Latest plan2Id (10g, Dec30), then two tied (20g each, Dec20), cut 15g
        var retryInput = new ProjectionInput(
            sessionPlanId,
            SessionIsActive: true,
            Packages: [new(pkgA, canonicalC, "g", 50m, 35m)],
            Reservations:
            [
                Res(
                    resP2A,
                    plan2Id,
                    lineP2A,
                    canonicalC,
                    null,
                    "g",
                    10m,
                    0m,
                    10m,
                    "Active",
                    at: dtDec30
                ),
                Res(
                    resP3,
                    plan3Id,
                    lineP3,
                    canonicalC,
                    null,
                    "g",
                    20m,
                    0m,
                    20m,
                    "Active",
                    at: dtDec20
                ),
                Res(
                    resP4,
                    plan4Id,
                    lineP4,
                    canonicalC,
                    null,
                    "g",
                    20m,
                    0m,
                    20m,
                    "Active",
                    at: dtDec20
                ),
            ],
            AffectedOwnLines: []
        );

        var first = Project(retryInput);
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, first.Status);
        Assert.Equal(poolKey, first.Clarification!.PoolKey);
        Assert.Equal(5m, first.Clarification.RemainingShortageAmount);
        Assert.Equal([plan3Id, plan4Id], first.Clarification.CandidatePlanIds);
        Assert.Equal(
            [new ScopedPlanChoice(poolKey, plan2Id)],
            first.Clarification.ResolvedChoicePrefix
        );

        // Retry with prefix + chosen tie-breaker does NOT bypass plan2Id
        var retryChoices = first
            .Clarification.ResolvedChoicePrefix.Append(new ScopedPlanChoice(poolKey, plan3Id))
            .ToArray();
        var second = Project(retryInput with { ExplicitAffectedPlanChoices = retryChoices });
        Assert.Equal(UsageProjectionStatus.Valid, second.Status);
        Assert.Equal(2, second.OtherPlanChanges.Count);
        Assert.Equal(plan2Id, second.OtherPlanChanges[0].BrewPlanId);
        Assert.Equal(-10m, second.OtherPlanChanges[0].ReservedDelta);
        Assert.Equal(plan3Id, second.OtherPlanChanges[1].BrewPlanId);
        Assert.Equal(-5m, second.OtherPlanChanges[1].ReservedDelta);

        // Intentional explicit alternate ordering overrides plan2Id
        var alt = Project(
            retryInput with
            {
                ExplicitAffectedPlanChoices = [new(poolKey, plan3Id)],
            }
        );
        Assert.Equal(UsageProjectionStatus.Valid, alt.Status);
        var altCut = Assert.Single(alt.OtherPlanChanges);
        Assert.Equal(plan3Id, altCut.BrewPlanId);
        Assert.Equal(-15m, altCut.ReservedDelta);

        // Multi-scope: same plan2Id needs choice in BOTH Package(pkgA) and CanonicalPool(canonicalC)
        var pkgKey = new ReservationPoolKey(UsageReservationPoolScope.Package, pkgA, "g");
        var multiInput = new ProjectionInput(
            sessionPlanId,
            SessionIsActive: true,
            Packages: [new(pkgA, canonicalC, "g", 80m, 40m)],
            Reservations:
            [
                // Pinned tie on pkgA: 30+30=60, pkgA 80->40 => pinned cut 20
                Res(
                    resP2A,
                    plan2Id,
                    lineP2A,
                    canonicalC,
                    pkgA,
                    "g",
                    30m,
                    0m,
                    30m,
                    "Active",
                    at: dtDec30
                ),
                Res(
                    resP3,
                    plan3Id,
                    lineP3,
                    canonicalC,
                    pkgA,
                    "g",
                    30m,
                    0m,
                    30m,
                    "Active",
                    at: dtDec30
                ),
                // Pool tie on canonicalC: 15+15=30; poolFreeBefore = 80-60 = 20, poolFreeAfter = 0 => pool cut 20
                Res(
                    resP2B,
                    plan2Id,
                    lineP2B,
                    canonicalC,
                    null,
                    "g",
                    15m,
                    0m,
                    15m,
                    "Active",
                    at: dtDec30
                ),
                Res(
                    resP4,
                    plan4Id,
                    lineP4,
                    canonicalC,
                    null,
                    "g",
                    15m,
                    0m,
                    15m,
                    "Active",
                    at: dtDec30
                ),
            ],
            AffectedOwnLines: []
        );

        // Out-of-order scope choice fails closed
        Assert.Equal(
            UsageProjectionStatus.Invalid,
            Project(
                multiInput with
                {
                    ExplicitAffectedPlanChoices = [new(poolKey, plan2Id), new(pkgKey, plan2Id)],
                }
            ).Status
        );

        // Step 1: pkgA tie first
        var m1 = Project(multiInput);
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, m1.Status);
        Assert.Equal(pkgKey, m1.Clarification!.PoolKey);
        Assert.Equal([plan2Id, plan3Id], m1.Clarification.CandidatePlanIds);

        // Step 2: choose plan2Id for pkgA -> poolC tie next with prefix containing pkgA choice
        var m2 = Project(multiInput with { ExplicitAffectedPlanChoices = [new(pkgKey, plan2Id)] });
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, m2.Status);
        Assert.Equal(poolKey, m2.Clarification!.PoolKey);
        Assert.Equal([plan2Id, plan4Id], m2.Clarification.CandidatePlanIds);
        Assert.Equal(
            [new ScopedPlanChoice(pkgKey, plan2Id)],
            m2.Clarification.ResolvedChoicePrefix
        );

        // Step 3: same plan2Id chosen for BOTH pkgA and poolC -> Valid!
        var m3 = Project(
            multiInput with
            {
                ExplicitAffectedPlanChoices = [new(pkgKey, plan2Id), new(poolKey, plan2Id)],
            }
        );
        Assert.Equal(UsageProjectionStatus.Valid, m3.Status);
        Assert.Contains(
            m3.OtherPlanChanges,
            c =>
                c.Scope == UsageReservationPoolScope.Package
                && c.BrewPlanId == plan2Id
                && c.ReservedDelta == -20m
        );
        Assert.Contains(
            m3.OtherPlanChanges,
            c =>
                c.Scope == UsageReservationPoolScope.CanonicalPool
                && c.BrewPlanId == plan2Id
                && c.ReservedDelta == -15m
        );
    }

    [Fact]
    public void Distinct_units_pinned_supply_existing_deficit_and_exact_decimals_behave_accurately()
    {
        // Distinct units never mix
        var diffUnits = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "ml", 100m, 10m)],
                Reservations:
                [
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        50m,
                        0m,
                        50m,
                        "Active",
                        at: dtDec30
                    ),
                ],
                AffectedOwnLines: []
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, diffUnits.Status);
        Assert.Empty(diffUnits.AllChanges);

        // Pinned supply on pkgA is not fungible with pkgB
        var pinned = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages:
                [
                    new(pkgA, canonicalC, "g", 30m, 10m),
                    new(pkgB, canonicalC, "g", 100m, 100m),
                ],
                Reservations:
                [
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        pkgA,
                        "g",
                        30m,
                        0m,
                        30m,
                        "Active",
                        at: dtDec30
                    ),
                ],
                AffectedOwnLines: []
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, pinned.Status);
        var pCut = Assert.Single(pinned.OtherPlanChanges);
        Assert.Equal(UsageReservationPoolScope.Package, pCut.Scope);
        Assert.Equal(-20m, pCut.ReservedDelta);

        // Existing deficit preserved & exact 6-decimal precision
        var deficit = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 50m, 40.876544m)],
                Reservations:
                [
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        100m,
                        0m,
                        70m,
                        "Active",
                        at: dtDec30
                    ),
                ],
                AffectedOwnLines: []
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, deficit.Status);
        var dCut = Assert.Single(deficit.OtherPlanChanges);
        // old shortage = 70-50 = 20; new shortage = 70 - 40.876544 = 29.123456; cut = 9.123456
        Assert.Equal(-9.123456m, dCut.ReservedDelta);
        Assert.Equal(60.876544m, dCut.NewReservedAmount);
        Assert.Equal(39.123456m, dCut.ResultingDeficitAmount);
    }

    [Fact]
    public void Input_permutation_produces_identical_result()
    {
        var pkgList = new PackageBalanceSnapshot[]
        {
            new(pkgA, canonicalC, "g", 60m, 20m),
            new(pkgB, canonicalC, "g", 40m, 40m),
        };
        var resList = new ReservationSnapshot[]
        {
            Res(res1, sessionPlanId, line1, canonicalC, null, "g", 20m, 0m, 20m, "Active"),
            Res(res2, sessionPlanId, line2, canonicalC, null, "g", 40m, 0m, 40m, "Active"),
            Res(
                resP2A,
                plan2Id,
                lineP2A,
                canonicalC,
                null,
                "g",
                20m,
                0m,
                20m,
                "Active",
                on: dDec20
            ),
            Res(resP3, plan3Id, lineP3, canonicalC, null, "g", 20m, 0m, 20m, "Active", on: dDec30),
        };

        var r1 = Project(
            new ProjectionInput(sessionPlanId, true, pkgList, resList, [new(line1, 0m, 40m)])
        );
        var r2 = Project(
            new ProjectionInput(
                sessionPlanId,
                true,
                pkgList.Reverse().ToArray(),
                resList.Reverse().ToArray(),
                [new(line1, 0m, 40m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, r1.Status);
        Assert.Equal(r1.AllChanges, r2.AllChanges);
    }

    [Fact]
    public void Invalid_inputs_and_inconsistent_prior_fulfilled_are_rejected()
    {
        var cases = new ProjectionInput[]
        {
            // Duplicate package ID
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 10m, 10m), new(pkgA, canonicalC, "g", 10m, 10m)],
                [],
                []
            ),
            // Duplicate reservation ID
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 10m, 10m)],
                [
                    Res(res1, sessionPlanId, line1, canonicalC, null, "g", 5m, 0m, 5m, "Active"),
                    Res(res1, sessionPlanId, line2, canonicalC, null, "g", 5m, 0m, 5m, "Active"),
                ],
                []
            ),
            // Negative physical balance
            new(sessionPlanId, true, [new(pkgA, canonicalC, "g", 10m, -1m)], [], []),
            // Fractional each
            new(sessionPlanId, true, [new(pkgA, canonicalC, "each", 1.5m, 1m)], [], []),
            // Fulfilled + Reserved > Required
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 100m, 100m)],
                [Res(res1, sessionPlanId, line1, canonicalC, null, "g", 10m, 6m, 5m, "Active")],
                []
            ),
            // Non-Active with positive reserved
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 100m, 100m)],
                [Res(res1, sessionPlanId, line1, canonicalC, null, "g", 10m, 0m, 5m, "Released")],
                []
            ),
            // Unknown status
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 100m, 100m)],
                [Res(res1, sessionPlanId, line1, canonicalC, null, "g", 10m, 0m, 0m, "Paused")],
                []
            ),
            // Inconsistent prior fulfilled vs capped before
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 100m, 90m)],
                [Res(res1, sessionPlanId, line1, canonicalC, null, "g", 20m, 5m, 15m, "Active")],
                [new(line1, 10m, 20m)]
            ),
            // Duplicate affected own line
            new(sessionPlanId, true, [], [], [new(line1, 0m, 10m), new(line1, 0m, 10m)]),
            // Pinned package unit mismatch
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 100m, 100m)],
                [Res(res1, sessionPlanId, line1, canonicalC, pkgA, "ml", 10m, 0m, 10m, "Active")],
                []
            ),
        };

        foreach (var c in cases)
        {
            var r = Project(c);
            Assert.Equal(UsageProjectionStatus.Invalid, r.Status);
            Assert.NotEqual("NotImplemented", r.ErrorCode);
        }
    }

    [Fact]
    public void C1_pinned_reversal_checks_current_package_canonical_pool_not_reservation_canonical()
    {
        // Null historical canonical on own pin; package now in canonicalC with 20g, other unpinned C=20g reserved -> restore 0
        var rNull20 = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 20m, 20m)],
                Reservations:
                [
                    Res(res1, sessionPlanId, line1, null, pkgA, "g", 25m, 25m, 0m, "Fulfilled"),
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        20m,
                        0m,
                        20m,
                        "Active",
                        at: dtDec30
                    ),
                ],
                AffectedOwnLines: [new(line1, 25m, 15m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, rNull20.Status);
        var rev20 = Assert.Single(rNull20.OwnChanges);
        Assert.Equal(15m, rev20.NewFulfilledAmount);
        Assert.Equal(0m, rev20.NewReservedAmount);
        Assert.Equal(10m, rev20.ResultingDeficitAmount);

        // Balance 23g -> restore 3g only
        var rNull23 = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 23m, 23m)],
                Reservations:
                [
                    Res(res1, sessionPlanId, line1, null, pkgA, "g", 25m, 25m, 0m, "Fulfilled"),
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        20m,
                        0m,
                        20m,
                        "Active",
                        at: dtDec30
                    ),
                ],
                AffectedOwnLines: [new(line1, 25m, 15m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, rNull23.Status);
        var rev23 = Assert.Single(rNull23.OwnChanges);
        Assert.Equal(15m, rev23.NewFulfilledAmount);
        Assert.Equal(3m, rev23.NewReservedAmount);

        // Stale different prior canonical (canonicalD) while package is now canonicalC -> still capped by C pool
        var rStale = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 20m, 20m)],
                Reservations:
                [
                    Res(
                        res1,
                        sessionPlanId,
                        line1,
                        canonicalD,
                        pkgA,
                        "g",
                        25m,
                        25m,
                        0m,
                        "Fulfilled"
                    ),
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        20m,
                        0m,
                        20m,
                        "Active",
                        at: dtDec30
                    ),
                ],
                AffectedOwnLines: [new(line1, 25m, 15m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, rStale.Status);
        Assert.Equal(0m, Assert.Single(rStale.OwnChanges).NewReservedAmount);
    }

    [Fact]
    public void C1_strict_validation_rejects_missing_targets_nonpositive_required_bad_unit_overflow_missing_pin_and_terminal_active()
    {
        var cases = new ProjectionInput[]
        {
            // Both identities missing
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 10m, 10m)],
                [Res(res1, sessionPlanId, line1, null, null, "g", 10m, 0m, 10m, "Active")],
                []
            ),
            // Required <= 0
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 10m, 10m)],
                [Res(res1, sessionPlanId, line1, canonicalC, null, "g", 0m, 0m, 0m, "Active")],
                []
            ),
            // Non g/ml/each unit on package
            new(sessionPlanId, true, [new(pkgA, canonicalC, "kg", 10m, 10m)], [], []),
            // Non g/ml/each unit on reservation
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 10m, 10m)],
                [Res(res1, sessionPlanId, line1, canonicalC, null, "oz", 5m, 0m, 5m, "Active")],
                []
            ),
            // Decimal overflow (must return Invalid, not throw OverflowException)
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", decimal.MaxValue, decimal.MaxValue)],
                [
                    Res(
                        res1,
                        sessionPlanId,
                        line1,
                        canonicalC,
                        null,
                        "g",
                        decimal.MaxValue,
                        decimal.MaxValue,
                        1m,
                        "Active"
                    ),
                ],
                []
            ),
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", decimal.MaxValue, 0m)],
                [
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        decimal.MaxValue,
                        0m,
                        decimal.MaxValue,
                        "Active",
                        at: dtDec30
                    ),
                    Res(
                        resP3,
                        plan3Id,
                        lineP3,
                        canonicalC,
                        null,
                        "g",
                        decimal.MaxValue,
                        0m,
                        decimal.MaxValue,
                        "Active",
                        at: dtDec20
                    ),
                ],
                []
            ),
            // Contradictory per-plan ScheduledAt
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 50m, 50m)],
                [
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        10m,
                        0m,
                        10m,
                        "Active",
                        at: dtDec30
                    ),
                    Res(
                        resP2B,
                        plan2Id,
                        lineP2B,
                        canonicalC,
                        null,
                        "g",
                        10m,
                        0m,
                        10m,
                        "Active",
                        at: dtDec20
                    ),
                ],
                []
            ),
            // Contradictory per-plan ScheduledOn
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 50m, 50m)],
                [
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        10m,
                        0m,
                        10m,
                        "Active",
                        on: dDec30
                    ),
                    Res(
                        resP2B,
                        plan2Id,
                        lineP2B,
                        canonicalC,
                        null,
                        "g",
                        10m,
                        0m,
                        10m,
                        "Active",
                        on: dDec20
                    ),
                ],
                []
            ),
            // Missing pinned package in complete inputs
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 50m, 50m)],
                [Res(res1, sessionPlanId, line1, null, pkgB, "g", 25m, 25m, 0m, "Fulfilled")],
                [new(line1, 25m, 15m)]
            ),
            new(
                sessionPlanId,
                true,
                [new(pkgA, canonicalC, "g", 50m, 50m)],
                [
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        pkgB,
                        "g",
                        10m,
                        0m,
                        10m,
                        "Active",
                        at: dtDec30
                    ),
                ],
                []
            ),
            // Terminal session with own active positive reservation
            new(
                sessionPlanId,
                false,
                [new(pkgA, canonicalC, "g", 50m, 30m)],
                [Res(res1, sessionPlanId, line1, canonicalC, null, "g", 40m, 0m, 40m, "Active")],
                []
            ),
        };

        foreach (var c in cases)
        {
            var r = Project(c);
            Assert.Equal(UsageProjectionStatus.Invalid, r.Status);
            Assert.NotEqual("NotImplemented", r.ErrorCode);
        }

        // Released/Cancelled reservations remain untouched and allowed
        var inactive = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: false,
                Packages: [new(pkgA, canonicalC, "g", 50m, 30m)],
                Reservations:
                [
                    Res(res1, sessionPlanId, line1, canonicalC, null, "g", 20m, 0m, 0m, "Released"),
                    Res(
                        res2,
                        sessionPlanId,
                        line2,
                        canonicalC,
                        null,
                        "g",
                        20m,
                        0m,
                        0m,
                        "Cancelled"
                    ),
                ],
                AffectedOwnLines: []
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, inactive.Status);
        Assert.Empty(inactive.AllChanges);
    }

    [Fact]
    public void C1_mixed_precision_does_not_invent_local_date_from_utc_and_cycle_never_returns_empty_candidates()
    {
        // Mixed precision: P2 has Instant only (no ScheduledOn), P3 has ScheduledOn only -> MUST clarify
        var mixed = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 60m, 45m)],
                Reservations:
                [
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        30m,
                        0m,
                        30m,
                        "Active",
                        at: dtDec30
                    ),
                    Res(
                        resP3,
                        plan3Id,
                        lineP3,
                        canonicalC,
                        null,
                        "g",
                        30m,
                        0m,
                        30m,
                        "Active",
                        on: dDec20
                    ),
                ],
                AffectedOwnLines: []
            )
        );
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, mixed.Status);
        Assert.Equal([plan2Id, plan3Id], mixed.Clarification!.CandidatePlanIds);

        // Contradictory ordering cycle: P3(12:00Z) > P2(10:00Z), P4(Day2) > P3(Day1), P2(Day3) > P4(Day2)
        var cycle = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 90m, 75m)],
                Reservations:
                [
                    Res(
                        resP2A,
                        plan2Id,
                        lineP2A,
                        canonicalC,
                        null,
                        "g",
                        30m,
                        0m,
                        30m,
                        "Active",
                        at: new DateTimeOffset(2026, 12, 30, 10, 0, 0, TimeSpan.Zero),
                        on: new DateOnly(2026, 12, 31)
                    ),
                    Res(
                        resP3,
                        plan3Id,
                        lineP3,
                        canonicalC,
                        null,
                        "g",
                        30m,
                        0m,
                        30m,
                        "Active",
                        at: new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero),
                        on: new DateOnly(2026, 12, 29)
                    ),
                    Res(
                        resP4,
                        plan4Id,
                        lineP4,
                        canonicalC,
                        null,
                        "g",
                        30m,
                        0m,
                        30m,
                        "Active",
                        on: new DateOnly(2026, 12, 30)
                    ),
                ],
                AffectedOwnLines: []
            )
        );
        Assert.True(
            cycle.Status == UsageProjectionStatus.Invalid
                || (
                    cycle.Status == UsageProjectionStatus.NeedsTargetPlanClarification
                    && cycle.Clarification is not null
                    && cycle.Clarification.CandidatePlanIds.Count > 0
                )
        );
    }

    [Fact]
    public void Single_own_line_association_to_stock_correction_at_zero_fulfillment_delta_is_not_classified_as_sibling_reduction()
    {
        // Single line C: required 20g, fulfilled 10g, reserved 10g.
        // Correct usage linked to earlier standalone package A (no physical refund of A)
        // to actual deduction of 10g from package B (10 -> 0g) on the same line C.
        var resC = Guid.NewGuid();
        var lineC = Guid.NewGuid();
        var pkgA = Guid.NewGuid();
        var pkgB = Guid.NewGuid();

        var result = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkgA, canonicalC, "g", 0m, 0m), new(pkgB, canonicalC, "g", 10m, 0m)],
                Reservations:
                [
                    Res(resC, sessionPlanId, lineC, canonicalC, null, "g", 20m, 10m, 10m, "Active"),
                ],
                AffectedOwnLines: [new(lineC, EffectiveUsageBefore: 10m, EffectiveUsageAfter: 10m)]
            )
        );

        Assert.Equal(UsageProjectionStatus.Valid, result.Status);
        Assert.Empty(result.OwnChanges);
        Assert.Empty(result.OtherPlanChanges);
        Assert.Empty(result.SiblingChanges);
        Assert.False(result.RequiresOtherPlanConfirmation);
        Assert.False(result.RequiresSiblingConfirmation);
        Assert.True(result.RequiresOwnReservationConfirmation);

        var ownCut = Assert.Single(result.OwnReservationReductions);
        var cut = Assert.Single(result.AllChanges);
        Assert.Equal(ownCut, cut);
        Assert.Equal(UsageReservationChangeKind.OwnReservationReduction, cut.Kind);
        Assert.Equal(UsageReservationPoolScope.CanonicalPool, cut.Scope);
        Assert.Equal("OwnReservationPoolImpact", cut.Reason);
        Assert.Equal(resC, cut.ReservationId);
        Assert.Equal(lineC, cut.PlanIngredientId);
        Assert.Equal(10m, cut.OldFulfilledAmount);
        Assert.Equal(10m, cut.NewFulfilledAmount);
        Assert.Equal(0m, cut.FulfilledDelta);
        Assert.Equal(10m, cut.OldReservedAmount);
        Assert.Equal(0m, cut.NewReservedAmount);
        Assert.Equal(-10m, cut.ReservedDelta);
        Assert.Equal(10m, cut.ResultingDeficitAmount);
        Assert.Equal("Active", cut.OldStatus);
        Assert.Equal("Active", cut.NewStatus);
    }

    [Fact]
    public void Own_reservation_reduction_is_distinct_from_other_plan_true_sibling_and_ordinary_fulfillment_or_reversal()
    {
        // 1. Mixed other-plan + own + true sibling in canonical pool:
        //    Own line C (required 20, fulfilled 10, reserved 10) + true sibling S (required 15, fulfilled 0, reserved 15)
        //    + future plan F (required 5, fulfilled 0, reserved 5).
        //    Stock drops 30 -> 5 (cutNeeded = 25): cuts F (-5), then requires explicit donor choice
        //    for remaining 20g across C (10) and S (15); choosing C first yields C (-10) and S (-10).
        var resC = Guid.NewGuid();
        var resS = Guid.NewGuid();
        var resF = Guid.NewGuid();
        var lineC = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var lineS = Guid.Parse("20000000-0000-0000-0000-000000000002");
        var lineF = Guid.NewGuid();
        var pkg = Guid.NewGuid();
        var poolC = new ReservationPoolKey(
            UsageReservationPoolScope.CanonicalPool,
            canonicalC,
            "g"
        );

        var mixedInput = new ProjectionInput(
            sessionPlanId,
            SessionIsActive: true,
            Packages: [new(pkg, canonicalC, "g", 30m, 5m)],
            Reservations:
            [
                Res(resC, sessionPlanId, lineC, canonicalC, null, "g", 20m, 10m, 10m, "Active"),
                Res(resS, sessionPlanId, lineS, canonicalC, null, "g", 15m, 0m, 15m, "Active"),
                Res(
                    resF,
                    plan2Id,
                    lineF,
                    canonicalC,
                    null,
                    "g",
                    5m,
                    0m,
                    5m,
                    "Active",
                    at: new DateTimeOffset(2026, 12, 30, 12, 0, 0, TimeSpan.Zero)
                ),
            ],
            AffectedOwnLines: [new(lineC, EffectiveUsageBefore: 10m, EffectiveUsageAfter: 10m)]
        );
        var mixedAmbiguous = Project(mixedInput);
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, mixedAmbiguous.Status);
        Assert.True(mixedAmbiguous.Clarification!.IsSiblingPool);

        var mixed = Project(mixedInput with { ExplicitSiblingLineChoices = [new(poolC, lineC)] });

        Assert.Equal(UsageProjectionStatus.Valid, mixed.Status);
        Assert.Empty(mixed.OwnChanges);
        Assert.True(mixed.RequiresOtherPlanConfirmation);
        Assert.True(mixed.RequiresSiblingConfirmation);
        Assert.True(mixed.RequiresOwnReservationConfirmation);

        var otherCut = Assert.Single(mixed.OtherPlanChanges);
        Assert.Equal(UsageReservationChangeKind.OtherPlanReduction, otherCut.Kind);
        Assert.Equal(resF, otherCut.ReservationId);
        Assert.Equal(-5m, otherCut.ReservedDelta);

        var sibCut = Assert.Single(mixed.SiblingChanges);
        Assert.Equal(UsageReservationChangeKind.SiblingReduction, sibCut.Kind);
        Assert.Equal("SiblingReservationPoolImpact", sibCut.Reason);
        Assert.Equal(resS, sibCut.ReservationId);
        Assert.Equal(-10m, sibCut.ReservedDelta);
        Assert.Equal(10m, sibCut.ResultingDeficitAmount);

        var ownCut = Assert.Single(mixed.OwnReservationReductions);
        Assert.Equal(UsageReservationChangeKind.OwnReservationReduction, ownCut.Kind);
        Assert.Equal("OwnReservationPoolImpact", ownCut.Reason);
        Assert.Equal(resC, ownCut.ReservationId);
        Assert.Equal(-10m, ownCut.ReservedDelta);
        Assert.Equal(10m, ownCut.ResultingDeficitAmount);
        Assert.Equal(3, mixed.AllChanges.Count);

        // 2. Pinned-package own reduction uses Package scope.
        var pinned = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonicalC, "g", 10m, 0m)],
                Reservations:
                [
                    Res(resC, sessionPlanId, lineC, canonicalC, pkg, "g", 20m, 10m, 10m, "Active"),
                ],
                AffectedOwnLines: [new(lineC, EffectiveUsageBefore: 10m, EffectiveUsageAfter: 10m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, pinned.Status);
        Assert.True(pinned.RequiresOwnReservationConfirmation);
        Assert.False(pinned.RequiresSiblingConfirmation);
        var pinnedCut = Assert.Single(pinned.OwnReservationReductions);
        Assert.Equal(UsageReservationPoolScope.Package, pinnedCut.Scope);
        Assert.Equal(-10m, pinnedCut.ReservedDelta);

        // 3. Ordinary fulfillment control: no false own reservation confirmation.
        var fulfill = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonicalC, "g", 20m, 10m)],
                Reservations:
                [
                    Res(resC, sessionPlanId, lineC, canonicalC, null, "g", 20m, 0m, 20m, "Active"),
                ],
                AffectedOwnLines: [new(lineC, EffectiveUsageBefore: 0m, EffectiveUsageAfter: 10m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, fulfill.Status);
        Assert.Single(fulfill.OwnChanges);
        Assert.Empty(fulfill.OwnReservationReductions);
        Assert.Empty(fulfill.SiblingChanges);
        Assert.False(fulfill.RequiresOwnReservationConfirmation);
        Assert.False(fulfill.RequiresSiblingConfirmation);

        // 4. Ordinary reversal control: no false own reservation confirmation.
        var reversal = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonicalC, "g", 10m, 20m)],
                Reservations:
                [
                    Res(resC, sessionPlanId, lineC, canonicalC, null, "g", 20m, 10m, 10m, "Active"),
                ],
                AffectedOwnLines: [new(lineC, EffectiveUsageBefore: 10m, EffectiveUsageAfter: 0m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, reversal.Status);
        var revChange = Assert.Single(reversal.OwnChanges);
        Assert.Equal(UsageReservationChangeKind.OwnFulfillmentReversal, revChange.Kind);
        Assert.Empty(reversal.OwnReservationReductions);
        Assert.Empty(reversal.SiblingChanges);
        Assert.False(reversal.RequiresOwnReservationConfirmation);
        Assert.False(reversal.RequiresSiblingConfirmation);
    }

    [Fact]
    public void Sibling_donor_ambiguity_100g_25_15_requires_choice_and_produces_15_15_or_25_5()
    {
        var sessionPlanId = Guid.NewGuid();
        var futurePlanId = Guid.NewGuid();
        var canonical = Guid.NewGuid();
        var pkg = Guid.NewGuid();
        var selectedLine = Guid.NewGuid();
        var siblingA = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var siblingB = Guid.Parse("20000000-0000-0000-0000-000000000002");
        var futureLine = Guid.NewGuid();
        var resSelected = Guid.NewGuid();
        var resSibA = Guid.NewGuid();
        var resSibB = Guid.NewGuid();
        var resFuture = Guid.NewGuid();
        var pool = new ReservationPoolKey(UsageReservationPoolScope.CanonicalPool, canonical, "g");

        ReservationSnapshot[] reservations =
        [
            Res(
                resSelected,
                sessionPlanId,
                selectedLine,
                canonical,
                null,
                "g",
                20m,
                0m,
                20m,
                "Active"
            ),
            Res(resSibA, sessionPlanId, siblingA, canonical, null, "g", 25m, 0m, 25m, "Active"),
            Res(resSibB, sessionPlanId, siblingB, canonical, null, "g", 15m, 0m, 15m, "Active"),
            Res(
                resFuture,
                futurePlanId,
                futureLine,
                canonical,
                null,
                "g",
                40m,
                0m,
                40m,
                "Active",
                on: new DateOnly(2027, 1, 10)
            ),
        ];

        // 1. 30g consumed -> future -10g only, no sibling ambiguity
        var at30 = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonical, "g", 100m, 70m)],
                Reservations: reservations,
                AffectedOwnLines: [new(selectedLine, 0m, 30m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, at30.Status);
        Assert.True(at30.RequiresOtherPlanConfirmation);
        Assert.False(at30.RequiresSiblingConfirmation);
        Assert.Equal(-10m, Assert.Single(at30.OtherPlanChanges).ReservedDelta);

        // 2. 70g consumed without sibling donor choice -> NeedsTargetPlanClarification (IsSiblingPool=true)
        var at70Ambiguous = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonical, "g", 100m, 30m)],
                Reservations: reservations,
                AffectedOwnLines: [new(selectedLine, 0m, 70m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, at70Ambiguous.Status);
        var clar = at70Ambiguous.Clarification!;
        Assert.True(clar.IsSiblingPool);
        Assert.Equal(pool, clar.PoolKey);
        Assert.Equal(10m, clar.RemainingShortageAmount);
        Assert.Empty(clar.CandidatePlanIds);
        Assert.Single(clar.ResolvedChoicePrefix, c => c.BrewPlanId == futurePlanId);
        Assert.Equal(
            [
                new SiblingDonorCandidate(siblingA, resSibA, 25m, false),
                new SiblingDonorCandidate(siblingB, resSibB, 15m, false),
            ],
            clar.CandidateSiblingLines
        );

        // 3. Choosing siblingA (25g) -> 15g / 15g remaining
        var chooseA = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonical, "g", 100m, 30m)],
                Reservations: reservations,
                AffectedOwnLines: [new(selectedLine, 0m, 70m)],
                ExplicitSiblingLineChoices: [new(pool, siblingA)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, chooseA.Status);
        Assert.True(chooseA.RequiresOtherPlanConfirmation);
        Assert.True(chooseA.RequiresSiblingConfirmation);
        var cutA = Assert.Single(chooseA.SiblingChanges);
        Assert.Equal(siblingA, cutA.PlanIngredientId);
        Assert.Equal(-10m, cutA.ReservedDelta);
        Assert.Equal(15m, cutA.NewReservedAmount);

        // 4. Choosing siblingB (15g) -> 25g / 5g remaining
        var chooseB = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonical, "g", 100m, 30m)],
                Reservations: reservations,
                AffectedOwnLines: [new(selectedLine, 0m, 70m)],
                ExplicitSiblingLineChoices: [new(pool, siblingB)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, chooseB.Status);
        var cutB = Assert.Single(chooseB.SiblingChanges);
        Assert.Equal(siblingB, cutB.PlanIngredientId);
        Assert.Equal(-10m, cutB.ReservedDelta);
        Assert.Equal(5m, cutB.NewReservedAmount);

        // 5. 90g consumed (30g sibling shortage across 25/15): selecting 15 first takes 15 then 15 from 25
        var chooseB30 = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonical, "g", 100m, 10m)],
                Reservations: reservations,
                AffectedOwnLines: [new(selectedLine, 0m, 90m)],
                ExplicitSiblingLineChoices: [new(pool, siblingB)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, chooseB30.Status);
        Assert.Equal(2, chooseB30.SiblingChanges.Count);
        Assert.Contains(
            chooseB30.SiblingChanges,
            c =>
                c.PlanIngredientId == siblingB
                && c.ReservedDelta == -15m
                && c.NewReservedAmount == 0m
        );
        Assert.Contains(
            chooseB30.SiblingChanges,
            c =>
                c.PlanIngredientId == siblingA
                && c.ReservedDelta == -15m
                && c.NewReservedAmount == 10m
        );

        // 6. 100g consumed (40g sibling shortage == 25+15): all donors exhausted -> unambiguous without choice
        var allExhausted = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonical, "g", 100m, 0m)],
                Reservations: reservations,
                AffectedOwnLines: [new(selectedLine, 0m, 100m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, allExhausted.Status);
        Assert.Equal(2, allExhausted.SiblingChanges.Count);
        Assert.All(allExhausted.SiblingChanges, c => Assert.Equal(0m, c.NewReservedAmount));
    }

    [Fact]
    public void Sibling_donor_includes_own_residual_and_rejects_invalid_excess_duplicate_and_out_of_order_choices()
    {
        var sessionPlanId = Guid.NewGuid();
        var canonical = Guid.NewGuid();
        var pkg = Guid.NewGuid();
        var ownLine = Guid.Parse("10000000-0000-0000-0000-000000000010");
        var sibLine = Guid.Parse("20000000-0000-0000-0000-000000000020");
        var resOwn = Guid.NewGuid();
        var resSib = Guid.NewGuid();
        var pool = new ReservationPoolKey(UsageReservationPoolScope.CanonicalPool, canonical, "g");

        ReservationSnapshot[] reservations =
        [
            Res(resOwn, sessionPlanId, ownLine, canonical, null, "g", 20m, 10m, 10m, "Active"),
            Res(resSib, sessionPlanId, sibLine, canonical, null, "g", 15m, 0m, 15m, "Active"),
        ];

        // 10g shortage across own(10) and sib(15) -> ambiguous, own labeled IsOwnLine=true
        var clarRes = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonical, "g", 25m, 15m)],
                Reservations: reservations,
                AffectedOwnLines: [new(ownLine, 10m, 10m)]
            )
        );
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, clarRes.Status);
        Assert.True(clarRes.Clarification!.IsSiblingPool);
        Assert.Contains(
            clarRes.Clarification.CandidateSiblingLines,
            c => c.PlanIngredientId == ownLine && c.AvailableReservedAmount == 10m && c.IsOwnLine
        );
        Assert.Contains(
            clarRes.Clarification.CandidateSiblingLines,
            c => c.PlanIngredientId == sibLine && c.AvailableReservedAmount == 15m && !c.IsOwnLine
        );

        // Selecting own line -> RequiresOwnReservationConfirmation=true, RequiresSiblingConfirmation=false
        var pickOwn = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonical, "g", 25m, 15m)],
                Reservations: reservations,
                AffectedOwnLines: [new(ownLine, 10m, 10m)],
                ExplicitSiblingLineChoices: [new(pool, ownLine)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, pickOwn.Status);
        Assert.True(pickOwn.RequiresOwnReservationConfirmation);
        Assert.False(pickOwn.RequiresSiblingConfirmation);

        // Reject foreign/unknown line, duplicate, wrong pool, excess
        var foreign = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonical, "g", 25m, 15m)],
                Reservations: reservations,
                AffectedOwnLines: [new(ownLine, 10m, 10m)],
                ExplicitSiblingLineChoices: [new(pool, Guid.NewGuid())]
            )
        );
        Assert.Equal(UsageProjectionStatus.Invalid, foreign.Status);
        Assert.Equal(nameof(ProjectionInput.ExplicitSiblingLineChoices), foreign.ErrorField);

        var dup = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonical, "g", 25m, 15m)],
                Reservations: reservations,
                AffectedOwnLines: [new(ownLine, 10m, 10m)],
                ExplicitSiblingLineChoices: [new(pool, sibLine), new(pool, sibLine)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Invalid, dup.Status);
        Assert.Equal(nameof(ProjectionInput.ExplicitSiblingLineChoices), dup.ErrorField);

        var excess = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonical, "g", 25m, 15m)],
                Reservations: reservations,
                AffectedOwnLines: [new(ownLine, 10m, 10m)],
                ExplicitSiblingLineChoices: [new(pool, sibLine), new(pool, ownLine)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Invalid, excess.Status);
        Assert.Equal(nameof(ProjectionInput.ExplicitSiblingLineChoices), excess.ErrorField);

        var wrongPool = new ReservationPoolKey(UsageReservationPoolScope.Package, pkg, "g");
        var outOfOrder = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: [new(pkg, canonical, "g", 25m, 15m)],
                Reservations: reservations,
                AffectedOwnLines: [new(ownLine, 10m, 10m)],
                ExplicitSiblingLineChoices: [new(wrongPool, sibLine)]
            )
        );
        Assert.Equal(UsageProjectionStatus.Invalid, outOfOrder.Status);
        Assert.Equal(nameof(ProjectionInput.ExplicitSiblingLineChoices), outOfOrder.ErrorField);
    }

    [Fact]
    public void Two_ambiguous_sibling_canonical_pools_preserve_prefix_reject_reversed_order_and_apply_exact_cuts()
    {
        var sessionPlanId = Guid.NewGuid();
        var canonical1 = Guid.Parse("10000000-0000-0000-0000-000000000101");
        var canonical2 = Guid.Parse("20000000-0000-0000-0000-000000000202");
        var pkg1 = Guid.NewGuid();
        var pkg2 = Guid.NewGuid();
        var pool1 = new ReservationPoolKey(
            UsageReservationPoolScope.CanonicalPool,
            canonical1,
            "g"
        );
        var pool2 = new ReservationPoolKey(
            UsageReservationPoolScope.CanonicalPool,
            canonical2,
            "g"
        );

        var sib1A = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var sib1B = Guid.Parse("10000000-0000-0000-0000-000000000002");
        var sib2A = Guid.Parse("20000000-0000-0000-0000-000000000001");
        var sib2B = Guid.Parse("20000000-0000-0000-0000-000000000002");
        var res1A = Guid.NewGuid();
        var res1B = Guid.NewGuid();
        var res2A = Guid.NewGuid();
        var res2B = Guid.NewGuid();

        PackageBalanceSnapshot[] packages =
        [
            new(pkg1, canonical1, "g", 40m, 30m), // shortage 10g across sib1A(25) and sib1B(15)
            new(pkg2, canonical2, "g", 50m, 38m), // shortage 12g across sib2A(30) and sib2B(20)
        ];
        ReservationSnapshot[] reservations =
        [
            Res(res1A, sessionPlanId, sib1A, canonical1, null, "g", 25m, 0m, 25m, "Active"),
            Res(res1B, sessionPlanId, sib1B, canonical1, null, "g", 15m, 0m, 15m, "Active"),
            Res(res2A, sessionPlanId, sib2A, canonical2, null, "g", 30m, 0m, 30m, "Active"),
            Res(res2B, sessionPlanId, sib2B, canonical2, null, "g", 20m, 0m, 20m, "Active"),
        ];

        // 1. First clarification asks for pool1
        var step1 = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: packages,
                Reservations: reservations,
                AffectedOwnLines: []
            )
        );
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, step1.Status);
        var clar1 = step1.Clarification!;
        Assert.True(clar1.IsSiblingPool);
        Assert.Equal(pool1, clar1.PoolKey);
        Assert.Equal(10m, clar1.RemainingShortageAmount);
        Assert.Empty(clar1.CandidatePlanIds);
        Assert.Empty(clar1.ResolvedSiblingChoicePrefix);
        Assert.Equal(
            [
                new SiblingDonorCandidate(sib1A, res1A, 25m, false),
                new SiblingDonorCandidate(sib1B, res1B, 15m, false),
            ],
            clar1.CandidateSiblingLines
        );

        // 2. Resume with pool1 choice (sib1B) -> second clarification asks for pool2 with exact pool1 prefix
        var firstChoice = new ScopedSiblingLineChoice(pool1, sib1B);
        var step2 = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: packages,
                Reservations: reservations,
                AffectedOwnLines: [],
                ExplicitSiblingLineChoices: [firstChoice]
            )
        );
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, step2.Status);
        var clar2 = step2.Clarification!;
        Assert.True(clar2.IsSiblingPool);
        Assert.Equal(pool2, clar2.PoolKey);
        Assert.Equal(12m, clar2.RemainingShortageAmount);
        Assert.Empty(clar2.CandidatePlanIds);
        Assert.Equal([firstChoice], clar2.ResolvedSiblingChoicePrefix);
        Assert.Equal(
            [
                new SiblingDonorCandidate(sib2A, res2A, 30m, false),
                new SiblingDonorCandidate(sib2B, res2B, 20m, false),
            ],
            clar2.CandidateSiblingLines
        );

        // 3. Submit prefix + pool2 choice (sib2A) -> exact cuts by line
        var secondChoice = new ScopedSiblingLineChoice(pool2, sib2A);
        var step3 = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: packages,
                Reservations: reservations,
                AffectedOwnLines: [],
                ExplicitSiblingLineChoices: [.. clar2.ResolvedSiblingChoicePrefix, secondChoice]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, step3.Status);
        Assert.True(step3.RequiresSiblingConfirmation);
        Assert.False(step3.RequiresOtherPlanConfirmation);
        Assert.False(step3.RequiresOwnReservationConfirmation);
        Assert.Equal(2, step3.SiblingChanges.Count);
        Assert.Contains(
            step3.SiblingChanges,
            c =>
                c.PlanIngredientId == sib1B
                && c.ReservationId == res1B
                && c.ReservedDelta == -10m
                && c.NewReservedAmount == 5m
        );
        Assert.Contains(
            step3.SiblingChanges,
            c =>
                c.PlanIngredientId == sib2A
                && c.ReservationId == res2A
                && c.ReservedDelta == -12m
                && c.NewReservedAmount == 18m
        );

        // 4. Reversed order [pool2, pool1] must fail with OutOfOrderExplicitSiblingChoice
        var reversed = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: packages,
                Reservations: reservations,
                AffectedOwnLines: [],
                ExplicitSiblingLineChoices: [secondChoice, firstChoice]
            )
        );
        Assert.Equal(UsageProjectionStatus.Invalid, reversed.Status);
        Assert.Equal("OutOfOrderExplicitSiblingChoice", reversed.ErrorCode);
        Assert.Equal(nameof(ProjectionInput.ExplicitSiblingLineChoices), reversed.ErrorField);
    }

    [Fact]
    public void Three_donor_sibling_pool_asks_again_excluding_exhausted_first_donor_and_commits_with_prefix()
    {
        var sessionPlanId = Guid.NewGuid();
        var canonical = Guid.NewGuid();
        var pkg = Guid.NewGuid();
        var pool = new ReservationPoolKey(UsageReservationPoolScope.CanonicalPool, canonical, "g");

        var donor1 = Guid.Parse("10000000-0000-0000-0000-000000000001");
        var donor2 = Guid.Parse("20000000-0000-0000-0000-000000000002");
        var donor3 = Guid.Parse("30000000-0000-0000-0000-000000000003");
        var res1 = Guid.NewGuid();
        var res2 = Guid.NewGuid();
        var res3 = Guid.NewGuid();

        // Total reserved = 45g (10 + 20 + 15), shortage = 25g
        ReservationSnapshot[] reservations =
        [
            Res(res1, sessionPlanId, donor1, canonical, null, "g", 10m, 0m, 10m, "Active"),
            Res(res2, sessionPlanId, donor2, canonical, null, "g", 20m, 0m, 20m, "Active"),
            Res(res3, sessionPlanId, donor3, canonical, null, "g", 15m, 0m, 15m, "Active"),
        ];
        PackageBalanceSnapshot[] packages = [new(pkg, canonical, "g", 45m, 20m)];

        // 1. Initial clarification offers all 3 donors for 25g shortage
        var step1 = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: packages,
                Reservations: reservations,
                AffectedOwnLines: []
            )
        );
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, step1.Status);
        var clar1 = step1.Clarification!;
        Assert.True(clar1.IsSiblingPool);
        Assert.Equal(25m, clar1.RemainingShortageAmount);
        Assert.Equal(3, clar1.CandidateSiblingLines.Count);

        // 2. Selecting donor1 (10g) exhausts it, leaving 15g across donor2 (20g) and donor3 (15g) -> asks again excluding donor1
        var pick1 = new ScopedSiblingLineChoice(pool, donor1);
        var step2 = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: packages,
                Reservations: reservations,
                AffectedOwnLines: [],
                ExplicitSiblingLineChoices: [pick1]
            )
        );
        Assert.Equal(UsageProjectionStatus.NeedsTargetPlanClarification, step2.Status);
        var clar2 = step2.Clarification!;
        Assert.True(clar2.IsSiblingPool);
        Assert.Equal(15m, clar2.RemainingShortageAmount);
        Assert.Equal([pick1], clar2.ResolvedSiblingChoicePrefix);
        Assert.Equal(
            [
                new SiblingDonorCandidate(donor2, res2, 20m, false),
                new SiblingDonorCandidate(donor3, res3, 15m, false),
            ],
            clar2.CandidateSiblingLines
        );
        Assert.DoesNotContain(clar2.CandidateSiblingLines, c => c.PlanIngredientId == donor1);

        // 3. Submit prefix + donor3 -> donor1 (-10 -> 0), donor3 (-15 -> 0), donor2 untouched
        var pick3 = new ScopedSiblingLineChoice(pool, donor3);
        var step3 = Project(
            new ProjectionInput(
                sessionPlanId,
                SessionIsActive: true,
                Packages: packages,
                Reservations: reservations,
                AffectedOwnLines: [],
                ExplicitSiblingLineChoices: [.. clar2.ResolvedSiblingChoicePrefix, pick3]
            )
        );
        Assert.Equal(UsageProjectionStatus.Valid, step3.Status);
        Assert.Equal(2, step3.SiblingChanges.Count);
        Assert.Contains(
            step3.SiblingChanges,
            c =>
                c.PlanIngredientId == donor1 && c.ReservedDelta == -10m && c.NewReservedAmount == 0m
        );
        Assert.Contains(
            step3.SiblingChanges,
            c =>
                c.PlanIngredientId == donor3 && c.ReservedDelta == -15m && c.NewReservedAmount == 0m
        );
    }

    private static ReservationSnapshot Res(
        Guid id,
        Guid planId,
        Guid lineId,
        Guid? canonicalId,
        Guid? pinnedPkgId,
        string unit,
        decimal required,
        decimal fulfilled,
        decimal reserved,
        string status,
        DateTimeOffset? at = null,
        DateOnly? on = null
    ) =>
        new(
            id,
            planId,
            lineId,
            $"Plan-{planId.ToString("N")[..4]}",
            at,
            on,
            canonicalId,
            pinnedPkgId,
            unit,
            required,
            fulfilled,
            reserved,
            status
        );
}
