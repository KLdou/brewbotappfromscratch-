using BrewBotApp.Application.BrewSessions.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed partial class BrewSessionUsageWriteRepository
{
    private async Task<(
        Guid? ResolvedPlanIngredientId,
        IReadOnlyList<BrewUsagePlanLineChoice>? Choices,
        CommandError? Error
    )> ResolveTrackedPlanIngredientAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid planRevisionId,
        Guid? explicitPlanIngredientId,
        bool outsidePlan,
        InventoryItemRow package,
        CancellationToken cancellationToken
    )
    {
        if (outsidePlan && explicitPlanIngredientId.HasValue)
        {
            return (null, null, new CommandError(CommandFailureKind.InvalidRequest, "OutsidePlan"));
        }

        if (outsidePlan)
        {
            return (null, null, null);
        }

        if (explicitPlanIngredientId.HasValue)
        {
            var exists = await this.PlanIngredientExistsAsync(
                ownerId,
                brewPlanId,
                planRevisionId,
                explicitPlanIngredientId.Value,
                cancellationToken
            );
            return exists
                ? (explicitPlanIngredientId.Value, null, null)
                : (null, null, new CommandError(CommandFailureKind.NotFound, "PlanIngredientId"));
        }

        var packageId = package.Id;
        var canonicalId = package.CanonicalIngredientId;
        var unit = package.InitialUnit;

        var matches = await this
            .unitOfWork.GetTable<BrewPlanIngredientRow>()
            .AsNoTracking()
            .Where(pi =>
                pi.UserId == ownerId
                && pi.BrewPlanId == brewPlanId
                && pi.PlanRevisionId == planRevisionId
                && pi.StockMode == stockModeTracked
                && pi.Unit == unit
                && (
                    pi.UnmappedPackageId == packageId
                    || (
                        pi.UnmappedPackageId == null
                        && canonicalId != null
                        && pi.CanonicalIngredientId == canonicalId
                    )
                )
            )
            .OrderBy(pi => pi.Position)
            .ThenBy(pi => pi.Id)
            .Select(pi => new BrewUsagePlanLineChoice(
                pi.Id,
                pi.OriginalName,
                pi.Position,
                pi.Stage,
                pi.Amount,
                pi.Unit
            ))
            .ToListAsync(cancellationToken);

        if (matches.Count == 0)
        {
            return (null, null, null);
        }

        if (matches.Count == 1)
        {
            return (matches[0].PlanIngredientId, null, null);
        }

        return (null, matches, null);
    }

    private static BrewIngredientUsageOperationResult CreatePlanLineChoiceResult(
        BrewSessionRow session,
        InventoryItemRow package,
        IReadOnlyList<BrewUsagePlanLineChoice> choices,
        StandaloneTransactionAssociationPreview? associationPreview = null,
        IReadOnlyList<BrewSessionUsageWarning>? warnings = null
    ) =>
        new(
            BrewIngredientUsageOperationStatus.PlanIngredientChoiceRequired,
            OperationId: null,
            BrewSessionId: session.Id,
            SessionStatus: session.Status,
            SessionConcurrencyVersion: session.ConcurrencyVersion,
            Usage: null,
            VoidedUsageId: null,
            InventoryItemId: package.Id,
            PackageConcurrencyVersion: package.ConcurrencyVersion,
            RemainingPackageAmount: package.CurrentAmount,
            StockDeltaAmount: null,
            Unit: package.InitialUnit,
            MissingPhysicalAmount: null,
            AvailablePhysicalAmount: null,
            RequiresTerminalSessionConfirmation: false,
            RequiresCrossPlanConfirmation: false,
            RequiresAssociationConfirmation: false,
            RequiresTargetPlanClarification: false,
            ProposedAffectedPlanId: null,
            AffectedPlans: [],
            AssociationPreview: associationPreview,
            Warnings: warnings ?? [],
            CommittedAt: null,
            WasReplayed: false,
            PlanIngredientChoices: choices
        );
}
