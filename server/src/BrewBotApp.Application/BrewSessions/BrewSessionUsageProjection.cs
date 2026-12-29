namespace BrewBotApp.Application.BrewSessions;

public static class BrewSessionUsageProjection
{
    private const string statusActive = "Active";
    private const string statusFulfilled = "Fulfilled";
    private const string statusReleased = "Released";
    private const string statusCancelled = "Cancelled";

    private static readonly HashSet<string> allowedUnits = new(StringComparer.Ordinal)
    {
        "g",
        "ml",
        "each",
    };

    public enum UsageProjectionStatus
    {
        Valid = 0,
        NeedsTargetPlanClarification = 1,
        Invalid = 2,
    }

    public enum UsageReservationChangeKind
    {
        OwnFulfillment = 0,
        OwnFulfillmentReversal = 1,
        OtherPlanReduction = 2,
        SiblingReduction = 3,
        OwnReservationReduction = 4,
    }

    public enum UsageReservationPoolScope
    {
        Package = 0,
        CanonicalPool = 1,
    }

    public sealed record ReservationPoolKey(
        UsageReservationPoolScope Scope,
        Guid TargetId,
        string Unit
    );

    public sealed record ScopedPlanChoice(ReservationPoolKey PoolKey, Guid BrewPlanId);

    public sealed record ScopedSiblingLineChoice(ReservationPoolKey PoolKey, Guid PlanIngredientId);

    public sealed record SiblingDonorCandidate(
        Guid PlanIngredientId,
        Guid ReservationId,
        decimal AvailableReservedAmount,
        bool IsOwnLine
    );

    public sealed record PackageBalanceSnapshot(
        Guid PackageId,
        Guid? CanonicalIngredientId,
        string Unit,
        decimal AmountBefore,
        decimal AmountAfter
    );

    public sealed record ReservationSnapshot(
        Guid ReservationId,
        Guid BrewPlanId,
        Guid PlanIngredientId,
        string? PlanName,
        DateTimeOffset? ScheduledAt,
        DateOnly? ScheduledOn,
        Guid? CanonicalIngredientId,
        Guid? PinnedPackageId,
        string Unit,
        decimal RequiredAmount,
        decimal FulfilledAmount,
        decimal ReservedAmount,
        string Status
    );

    public sealed record AffectedOwnLineInput(
        Guid PlanIngredientId,
        decimal EffectiveUsageBefore,
        decimal EffectiveUsageAfter
    );

    public sealed record ProjectionInput(
        Guid SessionPlanId,
        bool SessionIsActive,
        IReadOnlyList<PackageBalanceSnapshot> Packages,
        IReadOnlyList<ReservationSnapshot> Reservations,
        IReadOnlyList<AffectedOwnLineInput> AffectedOwnLines,
        IReadOnlyList<ScopedPlanChoice>? ExplicitAffectedPlanChoices = null,
        IReadOnlyList<ScopedSiblingLineChoice>? ExplicitSiblingLineChoices = null
    );

    public sealed record ReservationChange(
        Guid ReservationId,
        Guid BrewPlanId,
        Guid PlanIngredientId,
        string? PlanName,
        DateTimeOffset? ScheduledAt,
        DateOnly? ScheduledOn,
        UsageReservationChangeKind Kind,
        UsageReservationPoolScope? Scope,
        decimal OldFulfilledAmount,
        decimal NewFulfilledAmount,
        decimal FulfilledDelta,
        decimal OldReservedAmount,
        decimal NewReservedAmount,
        decimal ReservedDelta,
        decimal ResultingDeficitAmount,
        string OldStatus,
        string NewStatus,
        string Reason
    );

    public sealed record TargetPlanClarification(
        ReservationPoolKey PoolKey,
        decimal RemainingShortageAmount,
        IReadOnlyList<Guid> CandidatePlanIds,
        IReadOnlyList<ScopedPlanChoice> ResolvedChoicePrefix,
        bool IsSiblingPool,
        IReadOnlyList<SiblingDonorCandidate>? CandidateSiblingLines = null,
        IReadOnlyList<ScopedSiblingLineChoice>? ResolvedSiblingChoicePrefix = null
    )
    {
        public IReadOnlyList<SiblingDonorCandidate> CandidateSiblingLines { get; init; } =
            CandidateSiblingLines ?? [];

        public IReadOnlyList<ScopedSiblingLineChoice> ResolvedSiblingChoicePrefix { get; init; } =
            ResolvedSiblingChoicePrefix ?? [];
    }

    public sealed record UsageProjectionResult(
        UsageProjectionStatus Status,
        string? ErrorCode,
        string? ErrorField,
        IReadOnlyList<ReservationChange> OwnChanges,
        IReadOnlyList<ReservationChange> OtherPlanChanges,
        IReadOnlyList<ReservationChange> SiblingChanges,
        IReadOnlyList<ReservationChange> AllChanges,
        TargetPlanClarification? Clarification,
        bool RequiresOtherPlanConfirmation,
        bool RequiresSiblingConfirmation,
        IReadOnlyList<ReservationChange>? OwnReservationReductions = null,
        bool RequiresOwnReservationConfirmation = false
    )
    {
        public IReadOnlyList<ReservationChange> OwnReservationReductions { get; init; } =
            OwnReservationReductions ?? [];
    }

    public static UsageProjectionResult Project(ProjectionInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(input.Packages);
        ArgumentNullException.ThrowIfNull(input.Reservations);
        ArgumentNullException.ThrowIfNull(input.AffectedOwnLines);

        try
        {
            return ProjectCore(input);
        }
        catch (OverflowException)
        {
            return Invalid("ArithmeticOverflow", null);
        }
    }

    private static UsageProjectionResult ProjectCore(ProjectionInput input)
    {
        if (input.SessionPlanId == Guid.Empty)
        {
            return Invalid("EmptySessionPlanId", nameof(ProjectionInput.SessionPlanId));
        }

        if (!ValidateAndIndexPackages(input.Packages, out var packagesById, out var pkgError))
        {
            return pkgError!;
        }

        if (
            !ValidateAndIndexReservations(
                input.SessionPlanId,
                input.SessionIsActive,
                input.Reservations,
                packagesById,
                out var reservationsById,
                out var planSchedules,
                out var resError
            )
        )
        {
            return resError!;
        }

        if (
            !ValidateAffectedOwnLines(
                input.SessionPlanId,
                input.SessionIsActive,
                input.AffectedOwnLines,
                reservationsById,
                out var affectedByReservationId,
                out var lineError
            )
        )
        {
            return lineError!;
        }

        if (
            !ValidateExplicitChoices(
                input.SessionPlanId,
                input.ExplicitAffectedPlanChoices,
                out var explicitChoices,
                out var choiceError
            )
        )
        {
            return choiceError!;
        }

        if (
            !ValidateExplicitSiblingChoices(
                input.ExplicitSiblingLineChoices,
                out var explicitSiblingChoices,
                out var siblingChoiceError
            )
        )
        {
            return siblingChoiceError!;
        }

        // Step 1: Working state & provisional active own-line adjustments
        var workingFulfilled = new Dictionary<Guid, decimal>(reservationsById.Count);
        var workingReserved = new Dictionary<Guid, decimal>(reservationsById.Count);
        var ownFulfilledDelta = new Dictionary<Guid, decimal>();
        var ownReservedDelta = new Dictionary<Guid, decimal>();
        var pendingRestoration = new Dictionary<Guid, decimal>();

        foreach (var r in reservationsById.Values)
        {
            workingFulfilled[r.ReservationId] = r.FulfilledAmount;
            workingReserved[r.ReservationId] = r.ReservedAmount;
        }

        if (input.SessionIsActive)
        {
            foreach (var (resId, line) in affectedByReservationId)
            {
                var r = reservationsById[resId];
                var newFulfilled = Math.Min(r.RequiredAmount, line.EffectiveUsageAfter);
                var delta = newFulfilled - r.FulfilledAmount;

                if (delta > 0m)
                {
                    var release = Math.Min(r.ReservedAmount, delta);
                    workingFulfilled[resId] = newFulfilled;
                    workingReserved[resId] = r.ReservedAmount - release;
                    ownFulfilledDelta[resId] = delta;
                    ownReservedDelta[resId] = -release;
                }
                else if (delta < 0m)
                {
                    var lost = -delta;
                    workingFulfilled[resId] = newFulfilled;
                    ownFulfilledDelta[resId] = delta;
                    ownReservedDelta[resId] = 0m;
                    var maxRestore = Math.Min(
                        lost,
                        Math.Max(0m, r.RequiredAmount - newFulfilled - r.ReservedAmount)
                    );
                    if (maxRestore > 0m)
                    {
                        pendingRestoration[resId] = maxRestore;
                    }
                }
            }
        }

        // Step 2: Mandatory capacity accounting (pinned packages first, then canonical pools)
        var orderedPackages = packagesById.Values.OrderBy(p => p.PackageId).ToList();
        var origPinnedByPkg = new Dictionary<Guid, decimal>();
        var workingPinnedByPkg = new Dictionary<Guid, decimal>();
        foreach (var r in reservationsById.Values)
        {
            if (r.PinnedPackageId is not Guid pid || !packagesById.ContainsKey(pid))
            {
                continue;
            }

            if (IsActivePositive(r.Status, r.ReservedAmount))
            {
                origPinnedByPkg[pid] = checked(
                    origPinnedByPkg.GetValueOrDefault(pid) + r.ReservedAmount
                );
            }

            var wRes = workingReserved[r.ReservationId];
            if (IsActivePositive(r.Status, wRes))
            {
                workingPinnedByPkg[pid] = checked(workingPinnedByPkg.GetValueOrDefault(pid) + wRes);
            }
        }

        var otherCuts = new List<ReservationChange>();
        var siblingCutByResId =
            new Dictionary<Guid, (decimal Cut, UsageReservationPoolScope Scope)>();
        var resolvedPrefix = new List<ScopedPlanChoice>();
        var choiceCursor = 0;
        var resolvedSiblingPrefix = new List<ScopedSiblingLineChoice>();
        var siblingChoiceCursor = 0;

        foreach (var pkg in orderedPackages)
        {
            var origDemand = origPinnedByPkg.GetValueOrDefault(pkg.PackageId);
            var workingDemand = workingPinnedByPkg.GetValueOrDefault(pkg.PackageId);
            var oldShortage = Math.Max(0m, origDemand - pkg.AmountBefore);
            var newShortage = Math.Max(0m, workingDemand - pkg.AmountAfter);
            var cutNeeded = Math.Max(0m, newShortage - oldShortage);
            if (cutNeeded <= 0m)
            {
                continue;
            }

            var eligible = reservationsById
                .Values.Where(r =>
                    r.PinnedPackageId == pkg.PackageId
                    && string.Equals(r.Unit, pkg.Unit, StringComparison.Ordinal)
                    && IsActivePositive(r.Status, workingReserved[r.ReservationId])
                )
                .ToList();

            var poolKey = new ReservationPoolKey(
                UsageReservationPoolScope.Package,
                pkg.PackageId,
                pkg.Unit
            );
            var stopResult = ApplyScopeCuts(
                input.SessionPlanId,
                poolKey,
                cutNeeded,
                eligible,
                affectedByReservationId,
                planSchedules,
                workingFulfilled,
                workingReserved,
                explicitChoices,
                resolvedPrefix,
                ref choiceCursor,
                explicitSiblingChoices,
                resolvedSiblingPrefix,
                ref siblingChoiceCursor,
                otherCuts,
                siblingCutByResId
            );
            if (stopResult is not null)
            {
                return stopResult;
            }
        }

        // Recompute pinned demand after mandatory pinned cuts before evaluating canonical pools
        var afterPinnedByPkg = new Dictionary<Guid, decimal>();
        foreach (var r in reservationsById.Values)
        {
            if (r.PinnedPackageId is not Guid pid || !packagesById.ContainsKey(pid))
            {
                continue;
            }

            var wRes = workingReserved[r.ReservationId];
            if (IsActivePositive(r.Status, wRes))
            {
                afterPinnedByPkg[pid] = checked(afterPinnedByPkg.GetValueOrDefault(pid) + wRes);
            }
        }

        var canonicalPools = orderedPackages
            .Where(p => p.CanonicalIngredientId.HasValue)
            .GroupBy(p => (CanonicalId: p.CanonicalIngredientId!.Value, p.Unit))
            .OrderBy(g => g.Key.CanonicalId)
            .ThenBy(g => g.Key.Unit, StringComparer.Ordinal)
            .ToList();

        foreach (var pool in canonicalPools)
        {
            var cid = pool.Key.CanonicalId;
            var unit = pool.Key.Unit;
            var poolFreeBefore = 0m;
            var poolFreeAfter = 0m;
            foreach (var pkg in pool)
            {
                poolFreeBefore = checked(
                    poolFreeBefore
                    + Math.Max(
                        0m,
                        pkg.AmountBefore - origPinnedByPkg.GetValueOrDefault(pkg.PackageId)
                    )
                );
                poolFreeAfter = checked(
                    poolFreeAfter
                    + Math.Max(
                        0m,
                        pkg.AmountAfter - afterPinnedByPkg.GetValueOrDefault(pkg.PackageId)
                    )
                );
            }

            var origPoolDemand = 0m;
            var workingPoolDemand = 0m;
            var eligible = new List<ReservationSnapshot>();
            foreach (var r in reservationsById.Values)
            {
                if (
                    r.PinnedPackageId.HasValue
                    || r.CanonicalIngredientId != cid
                    || !string.Equals(r.Unit, unit, StringComparison.Ordinal)
                )
                {
                    continue;
                }

                if (IsActivePositive(r.Status, r.ReservedAmount))
                {
                    origPoolDemand = checked(origPoolDemand + r.ReservedAmount);
                }

                var wRes = workingReserved[r.ReservationId];
                if (IsActivePositive(r.Status, wRes))
                {
                    workingPoolDemand = checked(workingPoolDemand + wRes);
                    eligible.Add(r);
                }
            }

            var oldShortage = Math.Max(0m, origPoolDemand - poolFreeBefore);
            var newShortage = Math.Max(0m, workingPoolDemand - poolFreeAfter);
            var cutNeeded = Math.Max(0m, newShortage - oldShortage);
            if (cutNeeded <= 0m)
            {
                continue;
            }

            var poolKey = new ReservationPoolKey(
                UsageReservationPoolScope.CanonicalPool,
                cid,
                unit
            );
            var stopResult = ApplyScopeCuts(
                input.SessionPlanId,
                poolKey,
                cutNeeded,
                eligible,
                affectedByReservationId,
                planSchedules,
                workingFulfilled,
                workingReserved,
                explicitChoices,
                resolvedPrefix,
                ref choiceCursor,
                explicitSiblingChoices,
                resolvedSiblingPrefix,
                ref siblingChoiceCursor,
                otherCuts,
                siblingCutByResId
            );
            if (stopResult is not null)
            {
                return stopResult;
            }
        }

        if (choiceCursor < explicitChoices.Count)
        {
            return Invalid(
                "UnusedExplicitChoice",
                nameof(ProjectionInput.ExplicitAffectedPlanChoices)
            );
        }

        if (siblingChoiceCursor < explicitSiblingChoices.Count)
        {
            return Invalid(
                "UnusedExplicitSiblingChoice",
                nameof(ProjectionInput.ExplicitSiblingLineChoices)
            );
        }

        // Step 3: Apply provisional restorations from remaining free physical capacity ONLY.
        // Pinned restorations check the CURRENT package's canonical+unit pool (not historical reservation canonical).
        if (pendingRestoration.Count > 0)
        {
            var pkgFreeAfter = new Dictionary<Guid, decimal>();
            foreach (var pkg in orderedPackages)
            {
                var curPinned = afterPinnedByPkg.GetValueOrDefault(pkg.PackageId);
                pkgFreeAfter[pkg.PackageId] = Math.Max(0m, pkg.AmountAfter - curPinned);
            }

            var poolFreeRemaining = new Dictionary<(Guid CanonicalId, string Unit), decimal>();
            foreach (var pool in canonicalPools)
            {
                var cid = pool.Key.CanonicalId;
                var unit = pool.Key.Unit;
                var supply = 0m;
                foreach (var p in pool)
                {
                    supply = checked(supply + pkgFreeAfter[p.PackageId]);
                }

                var demand = 0m;
                foreach (var r in reservationsById.Values)
                {
                    if (
                        !r.PinnedPackageId.HasValue
                        && r.CanonicalIngredientId == cid
                        && string.Equals(r.Unit, unit, StringComparison.Ordinal)
                        && IsActivePositive(r.Status, workingReserved[r.ReservationId])
                    )
                    {
                        demand = checked(demand + workingReserved[r.ReservationId]);
                    }
                }

                poolFreeRemaining[(cid, unit)] = Math.Max(0m, supply - demand);
            }

            var orderedRestorations = pendingRestoration
                .Select(kv => (Reservation: reservationsById[kv.Key], Pending: kv.Value))
                .OrderBy(x => x.Reservation.PlanIngredientId)
                .ThenBy(x => x.Reservation.ReservationId);

            foreach (var (r, pending) in orderedRestorations)
            {
                var grant = 0m;
                if (r.PinnedPackageId is Guid pid)
                {
                    if (pkgFreeAfter.TryGetValue(pid, out var pFree))
                    {
                        var currentPkg = packagesById[pid];
                        if (
                            currentPkg.CanonicalIngredientId is Guid currentCid
                            && poolFreeRemaining.TryGetValue(
                                (currentCid, currentPkg.Unit),
                                out var cFree
                            )
                        )
                        {
                            grant = Math.Min(pending, Math.Min(pFree, cFree));
                            if (grant > 0m)
                            {
                                pkgFreeAfter[pid] = pFree - grant;
                                poolFreeRemaining[(currentCid, currentPkg.Unit)] = cFree - grant;
                            }
                        }
                        else
                        {
                            grant = Math.Min(pending, pFree);
                            if (grant > 0m)
                            {
                                pkgFreeAfter[pid] = pFree - grant;
                            }
                        }
                    }
                }
                else if (
                    r.CanonicalIngredientId is Guid cid
                    && poolFreeRemaining.TryGetValue((cid, r.Unit), out var cFree)
                )
                {
                    grant = Math.Min(pending, cFree);
                    if (grant > 0m)
                    {
                        poolFreeRemaining[(cid, r.Unit)] = cFree - grant;
                    }
                }

                if (grant > 0m)
                {
                    workingReserved[r.ReservationId] += grant;
                    ownReservedDelta[r.ReservationId] =
                        ownReservedDelta.GetValueOrDefault(r.ReservationId) + grant;
                }
            }
        }

        // Step 4: Build clean, non-zero, categorized change records
        var ownChanges = new List<ReservationChange>();
        var siblingChanges = new List<ReservationChange>();
        var ownReservationReductions = new List<ReservationChange>();

        var orderedReservations = reservationsById
            .Values.OrderBy(r => r.PlanIngredientId)
            .ThenBy(r => r.ReservationId);

        foreach (var r in orderedReservations)
        {
            var fulDelta = ownFulfilledDelta.GetValueOrDefault(r.ReservationId);
            var resDeltaOwn = ownReservedDelta.GetValueOrDefault(r.ReservationId);
            var hasOwnChange = fulDelta != 0m || resDeltaOwn != 0m;
            var afterOwnFulfilled = r.FulfilledAmount + fulDelta;
            var afterOwnReserved = r.ReservedAmount + resDeltaOwn;
            var afterOwnStatus =
                afterOwnFulfilled >= r.RequiredAmount ? statusFulfilled : statusActive;

            if (hasOwnChange)
            {
                var ownDeficit = Math.Max(
                    0m,
                    r.RequiredAmount - afterOwnFulfilled - afterOwnReserved
                );
                var kind =
                    fulDelta < 0m
                        ? UsageReservationChangeKind.OwnFulfillmentReversal
                        : UsageReservationChangeKind.OwnFulfillment;
                var reason =
                    fulDelta < 0m ? "SessionUsageCorrectionReversal" : "SessionUsageFulfillment";
                ownChanges.Add(
                    new ReservationChange(
                        r.ReservationId,
                        r.BrewPlanId,
                        r.PlanIngredientId,
                        r.PlanName,
                        r.ScheduledAt,
                        r.ScheduledOn,
                        kind,
                        Scope: null,
                        r.FulfilledAmount,
                        afterOwnFulfilled,
                        fulDelta,
                        r.ReservedAmount,
                        afterOwnReserved,
                        resDeltaOwn,
                        ownDeficit,
                        r.Status,
                        afterOwnStatus,
                        reason
                    )
                );
            }

            if (siblingCutByResId.TryGetValue(r.ReservationId, out var sibCut) && sibCut.Cut > 0m)
            {
                var finalReserved = afterOwnReserved - sibCut.Cut;
                var finalDeficit = Math.Max(
                    0m,
                    r.RequiredAmount - afterOwnFulfilled - finalReserved
                );
                var isExplicitlyAffectedOwn = affectedByReservationId.ContainsKey(r.ReservationId);
                var cutChange = new ReservationChange(
                    r.ReservationId,
                    r.BrewPlanId,
                    r.PlanIngredientId,
                    r.PlanName,
                    r.ScheduledAt,
                    r.ScheduledOn,
                    isExplicitlyAffectedOwn
                        ? UsageReservationChangeKind.OwnReservationReduction
                        : UsageReservationChangeKind.SiblingReduction,
                    sibCut.Scope,
                    afterOwnFulfilled,
                    afterOwnFulfilled,
                    0m,
                    afterOwnReserved,
                    finalReserved,
                    -sibCut.Cut,
                    finalDeficit,
                    hasOwnChange ? afterOwnStatus : r.Status,
                    statusActive,
                    isExplicitlyAffectedOwn
                        ? "OwnReservationPoolImpact"
                        : "SiblingReservationPoolImpact"
                );
                if (isExplicitlyAffectedOwn)
                {
                    ownReservationReductions.Add(cutChange);
                }
                else
                {
                    siblingChanges.Add(cutChange);
                }
            }
        }

        var allChanges = ownChanges
            .Concat(otherCuts)
            .Concat(siblingChanges)
            .Concat(ownReservationReductions)
            .ToArray();
        return new UsageProjectionResult(
            UsageProjectionStatus.Valid,
            ErrorCode: null,
            ErrorField: null,
            ownChanges,
            otherCuts,
            siblingChanges,
            allChanges,
            Clarification: null,
            RequiresOtherPlanConfirmation: otherCuts.Count > 0,
            RequiresSiblingConfirmation: siblingChanges.Count > 0,
            OwnReservationReductions: ownReservationReductions,
            RequiresOwnReservationConfirmation: ownReservationReductions.Count > 0
        );
    }

    private static UsageProjectionResult? ApplyScopeCuts(
        Guid sessionPlanId,
        ReservationPoolKey poolKey,
        decimal cutNeeded,
        List<ReservationSnapshot> eligible,
        Dictionary<Guid, AffectedOwnLineInput> affectedByReservationId,
        Dictionary<Guid, BrewSessionUsageProjectionOrdering.PlanSchedule> planSchedules,
        Dictionary<Guid, decimal> workingFulfilled,
        Dictionary<Guid, decimal> workingReserved,
        IReadOnlyList<ScopedPlanChoice> explicitChoices,
        List<ScopedPlanChoice> resolvedPrefix,
        ref int choiceCursor,
        IReadOnlyList<ScopedSiblingLineChoice> explicitSiblingChoices,
        List<ScopedSiblingLineChoice> resolvedSiblingPrefix,
        ref int siblingChoiceCursor,
        List<ReservationChange> otherCuts,
        Dictionary<Guid, (decimal Cut, UsageReservationPoolScope Scope)> siblingCutByResId
    )
    {
        var remainingShortage = cutNeeded;

        var otherByPlan = eligible
            .Where(r => r.BrewPlanId != sessionPlanId)
            .GroupBy(r => r.BrewPlanId)
            .ToDictionary(
                g => g.Key,
                g => g.OrderBy(r => r.PlanIngredientId).ThenBy(r => r.ReservationId).ToList()
            );

        while (remainingShortage > 0m && otherByPlan.Count > 0)
        {
            var remainingPlanIds = otherByPlan.Keys.ToList();
            Guid chosenPlanId;

            if (
                choiceCursor < explicitChoices.Count
                && explicitChoices[choiceCursor].PoolKey == poolKey
            )
            {
                var explicitPlanId = explicitChoices[choiceCursor].BrewPlanId;
                if (!otherByPlan.ContainsKey(explicitPlanId))
                {
                    return Invalid(
                        "InvalidExplicitChoice",
                        nameof(ProjectionInput.ExplicitAffectedPlanChoices)
                    );
                }

                chosenPlanId = explicitPlanId;
                choiceCursor++;
                resolvedPrefix.Add(new ScopedPlanChoice(poolKey, chosenPlanId));
            }
            else if (remainingPlanIds.Count == 1)
            {
                chosenPlanId = remainingPlanIds[0];
                resolvedPrefix.Add(new ScopedPlanChoice(poolKey, chosenPlanId));
            }
            else
            {
                var (uniqueLatest, candidates) =
                    BrewSessionUsageProjectionOrdering.ResolveLatestOrCandidates(
                        remainingPlanIds,
                        planSchedules
                    );
                if (uniqueLatest is Guid latestId)
                {
                    chosenPlanId = latestId;
                    resolvedPrefix.Add(new ScopedPlanChoice(poolKey, chosenPlanId));
                }
                else if (choiceCursor < explicitChoices.Count)
                {
                    return Invalid(
                        "OutOfOrderExplicitChoice",
                        nameof(ProjectionInput.ExplicitAffectedPlanChoices)
                    );
                }
                else
                {
                    return new UsageProjectionResult(
                        UsageProjectionStatus.NeedsTargetPlanClarification,
                        ErrorCode: null,
                        ErrorField: null,
                        OwnChanges: [],
                        OtherPlanChanges: [],
                        SiblingChanges: [],
                        AllChanges: [],
                        Clarification: new TargetPlanClarification(
                            poolKey,
                            remainingShortage,
                            candidates,
                            resolvedPrefix.ToArray(),
                            IsSiblingPool: false,
                            CandidateSiblingLines: [],
                            ResolvedSiblingChoicePrefix: resolvedSiblingPrefix.ToArray()
                        ),
                        RequiresOtherPlanConfirmation: false,
                        RequiresSiblingConfirmation: false,
                        OwnReservationReductions: [],
                        RequiresOwnReservationConfirmation: false
                    );
                }
            }

            foreach (var r in otherByPlan[chosenPlanId])
            {
                if (remainingShortage <= 0m)
                {
                    break;
                }

                var curRes = workingReserved[r.ReservationId];
                if (curRes <= 0m)
                {
                    continue;
                }

                var reduceBy = Math.Min(curRes, remainingShortage);
                var newRes = curRes - reduceBy;
                workingReserved[r.ReservationId] = newRes;
                remainingShortage -= reduceBy;

                var ful = workingFulfilled[r.ReservationId];
                var deficit = Math.Max(0m, r.RequiredAmount - ful - newRes);
                otherCuts.Add(
                    new ReservationChange(
                        r.ReservationId,
                        r.BrewPlanId,
                        r.PlanIngredientId,
                        r.PlanName,
                        r.ScheduledAt,
                        r.ScheduledOn,
                        UsageReservationChangeKind.OtherPlanReduction,
                        poolKey.Scope,
                        ful,
                        ful,
                        0m,
                        curRes,
                        newRes,
                        -reduceBy,
                        deficit,
                        r.Status,
                        statusActive,
                        "CrossPlanSessionUsageImpact"
                    )
                );
            }

            otherByPlan.Remove(chosenPlanId);
        }

        if (remainingShortage > 0m)
        {
            var currentPlanByLine = eligible
                .Where(r => r.BrewPlanId == sessionPlanId && workingReserved[r.ReservationId] > 0m)
                .ToDictionary(r => r.PlanIngredientId);

            while (remainingShortage > 0m && currentPlanByLine.Count > 0)
            {
                var totalAvailable = 0m;
                foreach (var candidate in currentPlanByLine.Values)
                {
                    totalAvailable = checked(
                        totalAvailable + workingReserved[candidate.ReservationId]
                    );
                }

                var hasExplicitForPool =
                    siblingChoiceCursor < explicitSiblingChoices.Count
                    && explicitSiblingChoices[siblingChoiceCursor].PoolKey == poolKey;

                if (hasExplicitForPool)
                {
                    var explicitLineId = explicitSiblingChoices[
                        siblingChoiceCursor
                    ].PlanIngredientId;
                    if (
                        !currentPlanByLine.TryGetValue(explicitLineId, out var chosen)
                        || workingReserved[chosen.ReservationId] <= 0m
                    )
                    {
                        return Invalid(
                            "InvalidExplicitSiblingChoice",
                            nameof(ProjectionInput.ExplicitSiblingLineChoices)
                        );
                    }

                    siblingChoiceCursor++;
                    ApplyCurrentPlanDonorCut(
                        chosen,
                        poolKey,
                        workingReserved,
                        siblingCutByResId,
                        resolvedSiblingPrefix,
                        ref remainingShortage
                    );
                    currentPlanByLine.Remove(explicitLineId);
                }
                else if (currentPlanByLine.Count == 1)
                {
                    var only = currentPlanByLine.Values.First();
                    ApplyCurrentPlanDonorCut(
                        only,
                        poolKey,
                        workingReserved,
                        siblingCutByResId,
                        resolvedSiblingPrefix,
                        ref remainingShortage
                    );
                    currentPlanByLine.Remove(only.PlanIngredientId);
                }
                else if (remainingShortage >= totalAvailable)
                {
                    foreach (
                        var donor in currentPlanByLine
                            .Values.OrderBy(r => r.PlanIngredientId)
                            .ThenBy(r => r.ReservationId)
                    )
                    {
                        ApplyCurrentPlanDonorCut(
                            donor,
                            poolKey,
                            workingReserved,
                            siblingCutByResId,
                            resolvedSiblingPrefix,
                            ref remainingShortage
                        );
                    }

                    currentPlanByLine.Clear();
                }
                else if (siblingChoiceCursor < explicitSiblingChoices.Count)
                {
                    return Invalid(
                        "OutOfOrderExplicitSiblingChoice",
                        nameof(ProjectionInput.ExplicitSiblingLineChoices)
                    );
                }
                else
                {
                    var candidateLines = currentPlanByLine
                        .Values.OrderBy(r => r.PlanIngredientId)
                        .ThenBy(r => r.ReservationId)
                        .Select(r => new SiblingDonorCandidate(
                            r.PlanIngredientId,
                            r.ReservationId,
                            workingReserved[r.ReservationId],
                            affectedByReservationId.ContainsKey(r.ReservationId)
                        ))
                        .ToArray();

                    return new UsageProjectionResult(
                        UsageProjectionStatus.NeedsTargetPlanClarification,
                        ErrorCode: null,
                        ErrorField: null,
                        OwnChanges: [],
                        OtherPlanChanges: [],
                        SiblingChanges: [],
                        AllChanges: [],
                        Clarification: new TargetPlanClarification(
                            poolKey,
                            remainingShortage,
                            CandidatePlanIds: [],
                            ResolvedChoicePrefix: resolvedPrefix.ToArray(),
                            IsSiblingPool: true,
                            CandidateSiblingLines: candidateLines,
                            ResolvedSiblingChoicePrefix: resolvedSiblingPrefix.ToArray()
                        ),
                        RequiresOtherPlanConfirmation: false,
                        RequiresSiblingConfirmation: false,
                        OwnReservationReductions: [],
                        RequiresOwnReservationConfirmation: false
                    );
                }
            }
        }

        return null;
    }

    private static void ApplyCurrentPlanDonorCut(
        ReservationSnapshot donor,
        ReservationPoolKey poolKey,
        Dictionary<Guid, decimal> workingReserved,
        Dictionary<Guid, (decimal Cut, UsageReservationPoolScope Scope)> siblingCutByResId,
        List<ScopedSiblingLineChoice> resolvedSiblingPrefix,
        ref decimal remainingShortage
    )
    {
        var curRes = workingReserved[donor.ReservationId];
        if (curRes <= 0m || remainingShortage <= 0m)
        {
            return;
        }

        var reduceBy = Math.Min(curRes, remainingShortage);
        workingReserved[donor.ReservationId] = curRes - reduceBy;
        remainingShortage -= reduceBy;
        resolvedSiblingPrefix.Add(new ScopedSiblingLineChoice(poolKey, donor.PlanIngredientId));

        if (siblingCutByResId.TryGetValue(donor.ReservationId, out var existing))
        {
            siblingCutByResId[donor.ReservationId] = (existing.Cut + reduceBy, poolKey.Scope);
        }
        else
        {
            siblingCutByResId[donor.ReservationId] = (reduceBy, poolKey.Scope);
        }
    }

    private static bool ValidateAndIndexPackages(
        IReadOnlyList<PackageBalanceSnapshot> packages,
        out Dictionary<Guid, PackageBalanceSnapshot> byId,
        out UsageProjectionResult? error
    )
    {
        byId = new Dictionary<Guid, PackageBalanceSnapshot>(packages.Count);
        error = null;
        foreach (var p in packages)
        {
            if (p is null || p.PackageId == Guid.Empty)
            {
                error = Invalid("InvalidPackageId", nameof(ProjectionInput.Packages));
                return false;
            }

            if (p.CanonicalIngredientId == Guid.Empty)
            {
                error = Invalid("InvalidCanonicalId", nameof(ProjectionInput.Packages));
                return false;
            }

            if (!IsAllowedUnit(p.Unit))
            {
                error = Invalid("InvalidUnit", nameof(ProjectionInput.Packages));
                return false;
            }

            if (p.AmountBefore < 0m || p.AmountAfter < 0m)
            {
                error = Invalid("NegativePackageBalance", nameof(ProjectionInput.Packages));
                return false;
            }

            if (IsEach(p.Unit) && (HasFraction(p.AmountBefore) || HasFraction(p.AmountAfter)))
            {
                error = Invalid("FractionalEachAmount", nameof(ProjectionInput.Packages));
                return false;
            }

            if (!byId.TryAdd(p.PackageId, p))
            {
                error = Invalid("DuplicatePackageId", nameof(ProjectionInput.Packages));
                return false;
            }
        }

        return true;
    }

    private static bool ValidateAndIndexReservations(
        Guid sessionPlanId,
        bool sessionIsActive,
        IReadOnlyList<ReservationSnapshot> reservations,
        Dictionary<Guid, PackageBalanceSnapshot> packagesById,
        out Dictionary<Guid, ReservationSnapshot> byId,
        out Dictionary<Guid, BrewSessionUsageProjectionOrdering.PlanSchedule> planSchedules,
        out UsageProjectionResult? error
    )
    {
        byId = new Dictionary<Guid, ReservationSnapshot>(reservations.Count);
        var seenPlanIngredients = new HashSet<(Guid BrewPlanId, Guid PlanIngredientId)>();
        planSchedules = new Dictionary<Guid, BrewSessionUsageProjectionOrdering.PlanSchedule>();
        error = null;

        foreach (var r in reservations)
        {
            if (
                r is null
                || r.ReservationId == Guid.Empty
                || r.BrewPlanId == Guid.Empty
                || r.PlanIngredientId == Guid.Empty
            )
            {
                error = Invalid("InvalidReservationIdentity", nameof(ProjectionInput.Reservations));
                return false;
            }

            if (r.CanonicalIngredientId == Guid.Empty || r.PinnedPackageId == Guid.Empty)
            {
                error = Invalid("InvalidReservationTarget", nameof(ProjectionInput.Reservations));
                return false;
            }

            if (!r.CanonicalIngredientId.HasValue && !r.PinnedPackageId.HasValue)
            {
                error = Invalid("MissingReservationTarget", nameof(ProjectionInput.Reservations));
                return false;
            }

            if (!IsAllowedUnit(r.Unit))
            {
                error = Invalid("InvalidUnit", nameof(ProjectionInput.Reservations));
                return false;
            }

            if (!IsKnownStatus(r.Status))
            {
                error = Invalid("InvalidReservationStatus", nameof(ProjectionInput.Reservations));
                return false;
            }

            if (r.RequiredAmount <= 0m)
            {
                error = Invalid("NonPositiveRequiredAmount", nameof(ProjectionInput.Reservations));
                return false;
            }

            if (r.FulfilledAmount < 0m || r.ReservedAmount < 0m)
            {
                error = Invalid("NegativeReservationAmount", nameof(ProjectionInput.Reservations));
                return false;
            }

            if (
                r.FulfilledAmount > r.RequiredAmount
                || r.ReservedAmount > r.RequiredAmount - r.FulfilledAmount
            )
            {
                error = Invalid("ReservationExceedsRequired", nameof(ProjectionInput.Reservations));
                return false;
            }

            if (
                !string.Equals(r.Status, statusActive, StringComparison.Ordinal)
                && r.ReservedAmount != 0m
            )
            {
                error = Invalid("NonActivePositiveReserved", nameof(ProjectionInput.Reservations));
                return false;
            }

            if (
                !sessionIsActive
                && r.BrewPlanId == sessionPlanId
                && IsActivePositive(r.Status, r.ReservedAmount)
            )
            {
                error = Invalid(
                    "TerminalOwnActiveReservation",
                    nameof(ProjectionInput.Reservations)
                );
                return false;
            }

            if (
                IsEach(r.Unit)
                && (
                    HasFraction(r.RequiredAmount)
                    || HasFraction(r.FulfilledAmount)
                    || HasFraction(r.ReservedAmount)
                )
            )
            {
                error = Invalid("FractionalEachAmount", nameof(ProjectionInput.Reservations));
                return false;
            }

            if (r.PinnedPackageId is Guid pid)
            {
                if (packagesById.TryGetValue(pid, out var pkg))
                {
                    if (!string.Equals(pkg.Unit, r.Unit, StringComparison.Ordinal))
                    {
                        error = Invalid(
                            "PinnedPackageUnitMismatch",
                            nameof(ProjectionInput.Reservations)
                        );
                        return false;
                    }
                }
                else
                {
                    error = Invalid("MissingPinnedPackage", nameof(ProjectionInput.Reservations));
                    return false;
                }
            }

            if (!byId.TryAdd(r.ReservationId, r))
            {
                error = Invalid("DuplicateReservationId", nameof(ProjectionInput.Reservations));
                return false;
            }

            if (!seenPlanIngredients.Add((r.BrewPlanId, r.PlanIngredientId)))
            {
                error = Invalid(
                    "DuplicatePlanIngredientReservation",
                    nameof(ProjectionInput.Reservations)
                );
                return false;
            }

            var nextAt = r.ScheduledAt?.ToUniversalTime();
            if (!planSchedules.TryGetValue(r.BrewPlanId, out var existing))
            {
                planSchedules[r.BrewPlanId] = new BrewSessionUsageProjectionOrdering.PlanSchedule(
                    nextAt,
                    r.ScheduledOn
                );
            }
            else
            {
                if (
                    existing.ScheduledAtUtc.HasValue
                    && nextAt.HasValue
                    && existing.ScheduledAtUtc.Value != nextAt.Value
                )
                {
                    error = Invalid(
                        "ConflictingPlanSchedule",
                        nameof(ProjectionInput.Reservations)
                    );
                    return false;
                }

                if (
                    existing.ScheduledOn.HasValue
                    && r.ScheduledOn.HasValue
                    && existing.ScheduledOn.Value != r.ScheduledOn.Value
                )
                {
                    error = Invalid(
                        "ConflictingPlanSchedule",
                        nameof(ProjectionInput.Reservations)
                    );
                    return false;
                }

                planSchedules[r.BrewPlanId] = new BrewSessionUsageProjectionOrdering.PlanSchedule(
                    existing.ScheduledAtUtc ?? nextAt,
                    existing.ScheduledOn ?? r.ScheduledOn
                );
            }
        }

        return true;
    }

    private static bool ValidateAffectedOwnLines(
        Guid sessionPlanId,
        bool sessionIsActive,
        IReadOnlyList<AffectedOwnLineInput> lines,
        Dictionary<Guid, ReservationSnapshot> reservationsById,
        out Dictionary<Guid, AffectedOwnLineInput> byReservationId,
        out UsageProjectionResult? error
    )
    {
        byReservationId = new Dictionary<Guid, AffectedOwnLineInput>();
        error = null;
        var seenLines = new HashSet<Guid>();

        foreach (var line in lines)
        {
            if (line is null || line.PlanIngredientId == Guid.Empty)
            {
                error = Invalid(
                    "InvalidPlanIngredientId",
                    nameof(ProjectionInput.AffectedOwnLines)
                );
                return false;
            }

            if (!seenLines.Add(line.PlanIngredientId))
            {
                error = Invalid(
                    "DuplicateAffectedOwnLine",
                    nameof(ProjectionInput.AffectedOwnLines)
                );
                return false;
            }

            if (line.EffectiveUsageBefore < 0m || line.EffectiveUsageAfter < 0m)
            {
                error = Invalid("NegativeEffectiveUsage", nameof(ProjectionInput.AffectedOwnLines));
                return false;
            }

            var matches = reservationsById
                .Values.Where(r =>
                    r.BrewPlanId == sessionPlanId
                    && r.PlanIngredientId == line.PlanIngredientId
                    && IsEligibleOwnStatus(r.Status)
                )
                .ToList();

            if (matches.Count > 1)
            {
                error = Invalid(
                    "DuplicateOwnLineReservation",
                    nameof(ProjectionInput.AffectedOwnLines)
                );
                return false;
            }

            if (matches.Count == 1)
            {
                var r = matches[0];
                if (
                    IsEach(r.Unit)
                    && (
                        HasFraction(line.EffectiveUsageBefore)
                        || HasFraction(line.EffectiveUsageAfter)
                    )
                )
                {
                    error = Invalid(
                        "FractionalEachAmount",
                        nameof(ProjectionInput.AffectedOwnLines)
                    );
                    return false;
                }

                if (sessionIsActive)
                {
                    var expectedBefore = Math.Min(r.RequiredAmount, line.EffectiveUsageBefore);
                    if (r.FulfilledAmount != expectedBefore)
                    {
                        error = Invalid(
                            "InconsistentPriorFulfilled",
                            nameof(ProjectionInput.AffectedOwnLines)
                        );
                        return false;
                    }
                }

                byReservationId[r.ReservationId] = line;
            }
        }

        return true;
    }

    private static bool ValidateExplicitChoices(
        Guid sessionPlanId,
        IReadOnlyList<ScopedPlanChoice>? choices,
        out List<ScopedPlanChoice> validated,
        out UsageProjectionResult? error
    )
    {
        validated = [];
        error = null;
        if (choices is null || choices.Count == 0)
        {
            return true;
        }

        var seen = new HashSet<(UsageReservationPoolScope, Guid, string, Guid)>();
        foreach (var choice in choices)
        {
            if (
                choice is null
                || choice.PoolKey is null
                || choice.PoolKey.TargetId == Guid.Empty
                || !Enum.IsDefined(choice.PoolKey.Scope)
                || !IsAllowedUnit(choice.PoolKey.Unit)
                || choice.BrewPlanId == Guid.Empty
                || choice.BrewPlanId == sessionPlanId
            )
            {
                error = Invalid(
                    "InvalidExplicitChoice",
                    nameof(ProjectionInput.ExplicitAffectedPlanChoices)
                );
                return false;
            }

            var dedupKey = (
                choice.PoolKey.Scope,
                choice.PoolKey.TargetId,
                choice.PoolKey.Unit,
                choice.BrewPlanId
            );
            if (!seen.Add(dedupKey))
            {
                error = Invalid(
                    "DuplicateExplicitChoice",
                    nameof(ProjectionInput.ExplicitAffectedPlanChoices)
                );
                return false;
            }

            validated.Add(choice);
        }

        return true;
    }

    private static bool ValidateExplicitSiblingChoices(
        IReadOnlyList<ScopedSiblingLineChoice>? choices,
        out List<ScopedSiblingLineChoice> validated,
        out UsageProjectionResult? error
    )
    {
        validated = [];
        error = null;
        if (choices is null || choices.Count == 0)
        {
            return true;
        }

        var seen = new HashSet<(UsageReservationPoolScope, Guid, string, Guid)>();
        foreach (var choice in choices)
        {
            if (
                choice is null
                || choice.PoolKey is null
                || choice.PoolKey.TargetId == Guid.Empty
                || !Enum.IsDefined(choice.PoolKey.Scope)
                || !IsAllowedUnit(choice.PoolKey.Unit)
                || choice.PlanIngredientId == Guid.Empty
            )
            {
                error = Invalid(
                    "InvalidExplicitSiblingChoice",
                    nameof(ProjectionInput.ExplicitSiblingLineChoices)
                );
                return false;
            }

            var dedupKey = (
                choice.PoolKey.Scope,
                choice.PoolKey.TargetId,
                choice.PoolKey.Unit,
                choice.PlanIngredientId
            );
            if (!seen.Add(dedupKey))
            {
                error = Invalid(
                    "DuplicateExplicitSiblingChoice",
                    nameof(ProjectionInput.ExplicitSiblingLineChoices)
                );
                return false;
            }

            validated.Add(choice);
        }

        return true;
    }

    private static bool IsActivePositive(string status, decimal reserved) =>
        string.Equals(status, statusActive, StringComparison.Ordinal) && reserved > 0m;

    private static bool IsEligibleOwnStatus(string status) =>
        string.Equals(status, statusActive, StringComparison.Ordinal)
        || string.Equals(status, statusFulfilled, StringComparison.Ordinal);

    private static bool IsKnownStatus(string status) =>
        string.Equals(status, statusActive, StringComparison.Ordinal)
        || string.Equals(status, statusFulfilled, StringComparison.Ordinal)
        || string.Equals(status, statusReleased, StringComparison.Ordinal)
        || string.Equals(status, statusCancelled, StringComparison.Ordinal);

    private static bool IsAllowedUnit(string? unit) =>
        unit is not null && allowedUnits.Contains(unit);

    private static bool IsEach(string unit) =>
        string.Equals(unit, "each", StringComparison.Ordinal);

    private static bool HasFraction(decimal value) => decimal.Truncate(value) != value;

    private static UsageProjectionResult Invalid(string code, string? field) =>
        new(
            UsageProjectionStatus.Invalid,
            code,
            field,
            OwnChanges: [],
            OtherPlanChanges: [],
            SiblingChanges: [],
            AllChanges: [],
            Clarification: null,
            RequiresOtherPlanConfirmation: false,
            RequiresSiblingConfirmation: false,
            OwnReservationReductions: [],
            RequiresOwnReservationConfirmation: false
        );
}
