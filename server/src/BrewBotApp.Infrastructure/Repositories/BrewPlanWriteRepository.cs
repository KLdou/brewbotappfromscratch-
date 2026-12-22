using System.Text.Json;
using BrewBotApp.Application.BrewPlans;
using BrewBotApp.Application.BrewPlans.Models.Commands;
using BrewBotApp.Application.BrewPlans.Models.Results;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Persistence;
using BrewBotApp.BrewingCalculations.Volumes;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class BrewPlanWriteRepository : IBrewPlanWriteRepository
{
    private const string createOperationKind = "CreateBrewPlanDraft";
    private const string updateOperationKind = "UpdateBrewPlanDraft";
    private const string setEquipmentOperationKind = "SetBrewPlanEquipment";
    private const string setWaterOperationKind = "SetBrewPlanWater";
    private const string applySubOperationKind = "ApplyBrewPlanSubstitution";

    private const string auditEntityKind = "BrewPlan";
    private const string createAuditAction = "BrewPlanDraftCreated";
    private const string updateAuditAction = "BrewPlanDraftUpdated";
    private const string setEquipmentAuditAction = "BrewPlanEquipmentSet";
    private const string setWaterAuditAction = "BrewPlanWaterSet";
    private const string applySubAuditAction = "BrewPlanSubstitutionApplied";

    private const string idempotencyUniqueConstraint = "uq_domain_operation_idempotency";
    private const string revisionUniqueConstraint = "uq_brew_plan_revision_revision";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly IBrewVolumeAndEquipmentCalculator volumeCalculator;
    private readonly TimeProvider timeProvider;

    public BrewPlanWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        IBrewVolumeAndEquipmentCalculator volumeCalculator,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.volumeCalculator =
            volumeCalculator ?? throw new ArgumentNullException(nameof(volumeCalculator));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<CommandResult<CreateBrewPlanDraftResult>> CreateDraftPlanAsync(
        Guid ownerId,
        PreparedCreateBrewPlanDraft command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                createOperationKind,
                command.RequestHash,
                1L
            );
            if (replayError is not null)
            {
                return CommandResult<CreateBrewPlanDraftResult>.Failure(replayError);
            }

            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<BrewPlanAuditSnapshots.DraftCreatedAuditPayload>(
                    ownerId,
                    existingOperation.Id,
                    entityId: null,
                    createAuditAction,
                    BrewPlanAuditSnapshots.TryParseDraftCreatedAudit,
                    cancellationToken
                );
            if (!ok || payload is null)
            {
                return CommandResult<CreateBrewPlanDraftResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<CreateBrewPlanDraftResult>.Success(
                new CreateBrewPlanDraftResult(
                    existingOperation.Id,
                    payload.PlanDetails,
                    payload.Resources,
                    payload.EquipmentWarnings,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var sourceVersion = await this
            .unitOfWork.GetTable<RecipeVersionRow>()
            .AsNoTracking()
            .Where(v => v.UserId == ownerId && v.Id == command.SourceRecipeVersionId)
            .Select(v => new
            {
                v.Id,
                v.AcceptedAt,
                RecipeName = v.Recipe.Name,
                IsRecipeArchived = v.Recipe.ArchivedAt != null,
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (sourceVersion is null || !sourceVersion.AcceptedAt.HasValue)
        {
            return CommandResult<CreateBrewPlanDraftResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "SourceRecipeVersionId")
            );
        }

        if (sourceVersion.IsRecipeArchived)
        {
            return CommandResult<CreateBrewPlanDraftResult>.Failure(
                new CommandError(CommandFailureKind.Conflict, "SourceRecipeVersionId")
            );
        }

        var styleInfo = await this.ValidateAndLoadStyleAsync(
            command.BeerStyleId,
            cancellationToken
        );
        if (command.BeerStyleId.HasValue && styleInfo is null)
        {
            return CommandResult<CreateBrewPlanDraftResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "BeerStyleId")
            );
        }

        if (
            command.CalculationPolicyId.HasValue
            && !await this.CalculationPolicyExistsAsync(
                command.CalculationPolicyId.Value,
                cancellationToken
            )
        )
        {
            return CommandResult<CreateBrewPlanDraftResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "CalculationPolicyId")
            );
        }

        var allIngredientsToValidate = new List<PreparedBrewPlanIngredient>(command.Ingredients);
        foreach (var wg in command.WaterGroups)
        {
            foreach (var add in wg.Additions)
            {
                if (add.InlineIngredient is not null)
                {
                    allIngredientsToValidate.Add(add.InlineIngredient);
                }
            }
        }

        var (ingError, canonicalInfoMap) = await this.ValidateIngredientReferencesAsync(
            ownerId,
            command.SourceRecipeVersionId,
            allIngredientsToValidate,
            cancellationToken
        );
        if (ingError is not null)
        {
            return CommandResult<CreateBrewPlanDraftResult>.Failure(ingError);
        }

        var stepSourceError = await this.ValidateStepSourceReferencesAsync(
            ownerId,
            command.SourceRecipeVersionId,
            command.Steps,
            cancellationToken
        );
        if (stepSourceError is not null)
        {
            return CommandResult<CreateBrewPlanDraftResult>.Failure(stepSourceError);
        }

        var (equipError, equipCandidates) = await this.ValidateAndLoadEquipmentAsync(
            ownerId,
            command.Equipment,
            cancellationToken
        );
        if (equipError is not null)
        {
            return CommandResult<CreateBrewPlanDraftResult>.Failure(equipError);
        }

        var (waterError, waterProfiles) = await this.ValidateAndLoadWaterProfilesAsync(
            ownerId,
            command.WaterGroups,
            cancellationToken
        );
        if (waterError is not null)
        {
            return CommandResult<CreateBrewPlanDraftResult>.Failure(waterError);
        }

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var operationId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var revisionId = Guid.NewGuid();
        var revisionName = command.RevisionName ?? $"{command.Name} v1";

        // Phase 1: DomainOperation (Prepared) so BrewPlanRevision FK is valid before BrewPlan commit
        var operationRow = new DomainOperationRow
        {
            Id = operationId,
            UserId = ownerId,
            Kind = createOperationKind,
            IdempotencyKey = command.IdempotencyKey,
            RequestHash = command.RequestHash,
            Status = "Prepared",
            TargetPlanId = null,
            CommittedAt = null,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
        };
        this.unitOfWork.Add(operationRow);
        var saveErr = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<CreateBrewPlanDraftResult>.Failure(saveErr);
        }

        // Phase 2: BrewPlan (Draft, ConcurrencyVersion = 1L; CurrentRevisionId FK is DEFERRABLE INITIALLY DEFERRED)
        var planRow = new BrewPlanRow
        {
            Id = planId,
            UserId = ownerId,
            SourceRecipeVersionId = command.SourceRecipeVersionId,
            SourceRecipeName = sourceVersion.RecipeName,
            Name = command.Name,
            Status = "Draft",
            SchedulePrecision = "Unscheduled",
            ScheduledOn = null,
            ScheduledAt = null,
            ScheduleTimeZone = null,
            FrozenAt = null,
            CurrentCalculationId = null,
            Notes = command.Notes,
            CreatedAt = now,
            UpdatedAt = now,
            ConcurrencyVersion = 1L,
            ArchivedAt = null,
            CurrentRevisionId = revisionId,
            FrozenRevisionId = null,
        };
        this.unitOfWork.Add(planRow);
        saveErr = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<CreateBrewPlanDraftResult>.Failure(saveErr);
        }

        // Phase 3: BrewPlanRevision + Ingredients + Equipment + WaterGroups + WaterAdditions
        var revisionRow = new BrewPlanRevisionRow
        {
            Id = revisionId,
            UserId = ownerId,
            BrewPlanId = planId,
            SourceRecipeVersionId = command.SourceRecipeVersionId,
            RevisionNumber = 1,
            NameSnapshot = revisionName,
            TargetVolumeMl = command.Targets.TargetVolumeMl,
            TargetVolumeBasis = command.Targets.TargetVolumeBasis,
            TargetOgBrix = command.Targets.TargetOgBrix,
            TargetFgBrix = command.Targets.TargetFgBrix,
            TargetAbvPercent = command.Targets.TargetAbvPercent,
            TargetIbu = command.Targets.TargetIbu,
            TargetColorEbc = command.Targets.TargetColorEbc,
            EfficiencyPercent = command.Targets.EfficiencyPercent,
            EfficiencyBasis = command.Targets.EfficiencyBasis,
            BeerStyleId = command.BeerStyleId,
            CalculationPolicyId = command.CalculationPolicyId,
            OperationId = operationId,
            CreatedAt = now,
        };
        this.unitOfWork.Add(revisionRow);

        var (ingredientRows, ingredientIds) = BuildIngredientRows(
            ownerId,
            planId,
            revisionId,
            command.SourceRecipeVersionId,
            command.Ingredients,
            now
        );
        foreach (var ingRow in ingredientRows)
        {
            this.unitOfWork.Add(ingRow);
        }

        var (equipmentRows, equipmentSnapshots, equipmentWarnings) = BuildEquipmentRowsAndWarnings(
            ownerId,
            planId,
            revisionId,
            command.Equipment,
            equipCandidates,
            command.Targets.TargetVolumeMl,
            command.Targets.TargetVolumeBasis,
            now
        );
        foreach (var eqRow in equipmentRows)
        {
            this.unitOfWork.Add(eqRow);
        }

        var (waterRows, inlineWaterIngredients, waterAdditionRows) = BuildWaterRows(
            ownerId,
            planId,
            revisionId,
            command.SourceRecipeVersionId,
            command.WaterGroups,
            waterProfiles,
            ingredientIds,
            nextInlinePosition: ingredientRows.Count == 0
                ? 0
                : ingredientRows.Max(i => i.Position) + 1,
            now
        );
        if (inlineWaterIngredients.Count > 0)
        {
            foreach (var inlineIng in inlineWaterIngredients)
            {
                this.unitOfWork.Add(inlineIng);
            }

            ingredientRows.AddRange(inlineWaterIngredients);
        }

        foreach (var waterRow in waterRows)
        {
            this.unitOfWork.Add(waterRow);
        }

        foreach (var additionRow in waterAdditionRows)
        {
            this.unitOfWork.Add(additionRow);
        }

        saveErr = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<CreateBrewPlanDraftResult>.Failure(saveErr);
        }

        // Phase 4: Topological depth-ordered BrewPlanSteps
        var (stepRows, stepSaveError) = await this.SaveStepsInWavesAsync(
            ownerId,
            planId,
            revisionId,
            command.SourceRecipeVersionId,
            command.Steps,
            ingredientIds,
            now,
            cancellationToken
        );
        if (stepSaveError is not null)
        {
            return CommandResult<CreateBrewPlanDraftResult>.Failure(stepSaveError);
        }

        var planDetails = BuildDetailsDto(
            planRow,
            planRow.ConcurrencyVersion,
            revisionRow,
            styleInfo,
            ingredientRows,
            canonicalInfoMap,
            stepRows
        );
        var waterGroupDtos = BuildWaterGroupDtos(
            waterRows,
            waterAdditionRows,
            ingredientRows,
            canonicalInfoMap
        );
        var resources = new BrewPlanResources(
            new BrewPlanResourceContext(
                planId,
                revisionId,
                1,
                command.SourceRecipeVersionId,
                command.SourceRecipeVersionId,
                IsCurrent: true,
                IsFrozen: false
            ),
            equipmentSnapshots,
            waterGroupDtos
        );

        // Phase 5: Finalize DomainOperation (Committed) + Audit under SuppressConcurrencyVersionAdvance
        using var auditDoc = BrewPlanAuditSnapshots.CreateDraftCreatedAudit(
            planDetails,
            resources,
            equipmentWarnings
        );
        using (this.dbContext.SuppressConcurrencyVersionAdvance())
        {
            operationRow.TargetPlanId = planId;
            operationRow.Status = InventoryOperationPersistence.OperationStatusCommitted;
            operationRow.CommittedAt = now;
            operationRow.UpdatedAt = now;

            this.unitOfWork.Add(
                new DomainAuditRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    OperationId = operationId,
                    EntityKind = auditEntityKind,
                    EntityId = planId,
                    Action = createAuditAction,
                    Details = auditDoc,
                    CreatedAt = now,
                }
            );

            saveErr = await this.CommitWithExceptionMappingAsync(transaction, cancellationToken);
            if (saveErr is not null)
            {
                return CommandResult<CreateBrewPlanDraftResult>.Failure(saveErr);
            }
        }

        return CommandResult<CreateBrewPlanDraftResult>.Success(
            new CreateBrewPlanDraftResult(
                operationId,
                planDetails,
                resources,
                equipmentWarnings,
                now,
                WasReplayed: false
            )
        );
    }

    public async Task<CommandResult<UpdateBrewPlanDraftResult>> UpdateDraftPlanAsync(
        Guid ownerId,
        PreparedUpdateBrewPlanDraft command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                updateOperationKind,
                command.RequestHash,
                command.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<UpdateBrewPlanDraftResult>.Failure(replayError);
            }

            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<BrewPlanAuditSnapshots.DraftUpdatedAuditPayload>(
                    ownerId,
                    existingOperation.Id,
                    command.BrewPlanId,
                    updateAuditAction,
                    BrewPlanAuditSnapshots.TryParseDraftUpdatedAudit,
                    cancellationToken
                );
            if (!ok || payload is null)
            {
                return CommandResult<UpdateBrewPlanDraftResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<UpdateBrewPlanDraftResult>.Success(
                new UpdateBrewPlanDraftResult(
                    existingOperation.Id,
                    payload.PlanDetails,
                    payload.CreatedNewRevision,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (plan, guardError) = await this.LoadDraftPlanForWriteAsync(
            ownerId,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            cancellationToken
        );
        if (guardError is not null)
        {
            return CommandResult<UpdateBrewPlanDraftResult>.Failure(guardError);
        }

        var planRow = plan!;
        var priorRevision = await this
            .unitOfWork.GetTable<BrewPlanRevisionRow>()
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.BrewPlanId == planRow.Id
                && r.Id == planRow.CurrentRevisionId
            )
            .FirstOrDefaultAsync(cancellationToken);
        if (priorRevision is null)
        {
            return CommandResult<UpdateBrewPlanDraftResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId")
            );
        }

        var needsNewRevision =
            command.RevisionName.IsSpecified
            || command.Targets.IsSpecified
            || command.BeerStyleId.IsSpecified
            || command.CalculationPolicyId.IsSpecified
            || command.Ingredients is not null
            || command.Steps is not null;

        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());
        var operationId = Guid.NewGuid();

        if (!needsNewRevision)
        {
            var priorIngredients = await this.LoadIngredientsAsNoTrackingAsync(
                ownerId,
                planRow.Id,
                priorRevision.Id,
                cancellationToken
            );
            var priorSteps = await this.LoadStepsAsNoTrackingAsync(
                ownerId,
                planRow.Id,
                priorRevision.Id,
                cancellationToken
            );
            var styleInfo = await this.ValidateAndLoadStyleAsync(
                priorRevision.BeerStyleId,
                cancellationToken,
                includeInactive: true
            );
            var canonicalMap = await this.LoadCanonicalInfoMapAsync(
                priorIngredients
                    .Where(i => i.CanonicalIngredientId.HasValue)
                    .Select(i => i.CanonicalIngredientId!.Value),
                cancellationToken
            );

            var opRowRoot = InventoryOperationPersistence.CreateOperationRow(
                operationId,
                ownerId,
                updateOperationKind,
                command.IdempotencyKey,
                command.RequestHash,
                now
            );
            opRowRoot.TargetPlanId = planRow.Id;
            this.unitOfWork.Add(opRowRoot);

            if (command.Name.IsSpecified)
            {
                planRow.Name = command.Name.Value!;
            }

            if (command.Notes.IsSpecified)
            {
                planRow.Notes = command.Notes.Value;
            }

            planRow.UpdatedAt = now;
            var nextRootVersion = this.AdvanceRowVersion(
                planRow,
                command.ExpectedConcurrencyVersion
            );

            var updatedDetails = BuildDetailsDto(
                planRow,
                nextRootVersion,
                priorRevision,
                styleInfo,
                priorIngredients,
                canonicalMap,
                priorSteps
            );

            using var auditDoc = BrewPlanAuditSnapshots.CreateDraftUpdatedAudit(
                updatedDetails,
                createdNewRevision: false
            );
            this.unitOfWork.Add(
                new DomainAuditRow
                {
                    Id = Guid.NewGuid(),
                    UserId = ownerId,
                    OperationId = operationId,
                    EntityKind = auditEntityKind,
                    EntityId = planRow.Id,
                    Action = updateAuditAction,
                    Details = auditDoc,
                    CreatedAt = now,
                }
            );

            var saveErr = await this.CommitWithExceptionMappingAsync(
                transaction,
                cancellationToken
            );
            if (saveErr is not null)
            {
                return CommandResult<UpdateBrewPlanDraftResult>.Failure(saveErr);
            }

            return CommandResult<UpdateBrewPlanDraftResult>.Success(
                new UpdateBrewPlanDraftResult(
                    operationId,
                    updatedDetails,
                    CreatedNewRevision: false,
                    now,
                    WasReplayed: false
                )
            );
        }

        // Creating a new BrewPlanRevision
        var targetStyleId = command.BeerStyleId.IsSpecified
            ? command.BeerStyleId.Value
            : priorRevision.BeerStyleId;
        var resolvedStyle = await this.ValidateAndLoadStyleAsync(
            targetStyleId,
            cancellationToken,
            includeInactive: !command.BeerStyleId.IsSpecified
        );
        if (targetStyleId.HasValue && resolvedStyle is null)
        {
            return CommandResult<UpdateBrewPlanDraftResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "BeerStyleId")
            );
        }

        var targetPolicyId = command.CalculationPolicyId.IsSpecified
            ? command.CalculationPolicyId.Value
            : priorRevision.CalculationPolicyId;
        if (
            command.CalculationPolicyId.IsSpecified
            && targetPolicyId.HasValue
            && !await this.CalculationPolicyExistsAsync(targetPolicyId.Value, cancellationToken)
        )
        {
            return CommandResult<UpdateBrewPlanDraftResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "CalculationPolicyId")
            );
        }

        var maxRevisionNumber = await this.GetMaxRevisionNumberAsync(
            ownerId,
            planRow.Id,
            cancellationToken
        );
        var nextRevisionNumber = maxRevisionNumber + 1;
        var newRevisionId = Guid.NewGuid();
        var newRevisionName = command.RevisionName.IsSpecified
            ? command.RevisionName.Value!
            : priorRevision.NameSnapshot;
        var effectiveTargets = command.Targets.IsSpecified
            ? command.Targets.Value!
            : new PreparedBrewPlanTargets(
                priorRevision.TargetVolumeMl,
                priorRevision.TargetVolumeBasis,
                priorRevision.TargetOgBrix,
                priorRevision.TargetFgBrix,
                priorRevision.TargetAbvPercent,
                priorRevision.TargetIbu,
                priorRevision.TargetColorEbc,
                priorRevision.EfficiencyPercent,
                priorRevision.EfficiencyBasis
            );

        var oldIngredients = await this.LoadIngredientsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var oldSteps = await this.LoadStepsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var oldEquipment = await this.LoadEquipmentAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var oldWaterGroups = await this.LoadWaterGroupsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var oldWaterAdditions = await this.LoadWaterAdditionsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );

        IReadOnlyDictionary<Guid, CanonicalInfo> canonicalInfoMap;
        List<BrewPlanIngredientRow> newIngredientRows;
        List<Guid> newIngredientIds;
        var oldToNewIngredientId = new Dictionary<Guid, Guid>();

        if (command.Ingredients is not null)
        {
            var (ingErr, loadedMap) = await this.ValidateIngredientReferencesAsync(
                ownerId,
                planRow.SourceRecipeVersionId,
                command.Ingredients,
                cancellationToken
            );
            if (ingErr is not null)
            {
                return CommandResult<UpdateBrewPlanDraftResult>.Failure(ingErr);
            }

            canonicalInfoMap = loadedMap;
            (newIngredientRows, newIngredientIds) = BuildIngredientRows(
                ownerId,
                planRow.Id,
                newRevisionId,
                planRow.SourceRecipeVersionId,
                command.Ingredients,
                now
            );
        }
        else
        {
            canonicalInfoMap = await this.LoadCanonicalInfoMapAsync(
                oldIngredients
                    .Where(i => i.CanonicalIngredientId.HasValue)
                    .Select(i => i.CanonicalIngredientId!.Value),
                cancellationToken
            );
            (newIngredientRows, newIngredientIds) = CloneIngredients(
                oldIngredients,
                newRevisionId,
                now,
                oldToNewIngredientId
            );
        }

        if (command.Steps is not null)
        {
            var stepErr = await this.ValidateStepSourceReferencesAsync(
                ownerId,
                planRow.SourceRecipeVersionId,
                command.Steps,
                cancellationToken
            );
            if (stepErr is not null)
            {
                return CommandResult<UpdateBrewPlanDraftResult>.Failure(stepErr);
            }
        }

        // Insert Operation + New Revision + Child rows WITHOUT modifying planRow yet
        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            updateOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = planRow.Id;
        this.unitOfWork.Add(opRow);

        var newRevisionRow = new BrewPlanRevisionRow
        {
            Id = newRevisionId,
            UserId = ownerId,
            BrewPlanId = planRow.Id,
            SourceRecipeVersionId = priorRevision.SourceRecipeVersionId,
            RevisionNumber = nextRevisionNumber,
            NameSnapshot = newRevisionName,
            TargetVolumeMl = effectiveTargets.TargetVolumeMl,
            TargetVolumeBasis = effectiveTargets.TargetVolumeBasis,
            TargetOgBrix = effectiveTargets.TargetOgBrix,
            TargetFgBrix = effectiveTargets.TargetFgBrix,
            TargetAbvPercent = effectiveTargets.TargetAbvPercent,
            TargetIbu = effectiveTargets.TargetIbu,
            TargetColorEbc = effectiveTargets.TargetColorEbc,
            EfficiencyPercent = effectiveTargets.EfficiencyPercent,
            EfficiencyBasis = effectiveTargets.EfficiencyBasis,
            BeerStyleId = targetStyleId,
            CalculationPolicyId = targetPolicyId,
            OperationId = operationId,
            CreatedAt = now,
        };
        this.unitOfWork.Add(newRevisionRow);

        foreach (var ingRow in newIngredientRows)
        {
            this.unitOfWork.Add(ingRow);
        }

        var clonedEquipment = CloneEquipment(oldEquipment, newRevisionId, now);
        foreach (var eqRow in clonedEquipment)
        {
            this.unitOfWork.Add(eqRow);
        }

        // Carry forward water groups; only carry forward water additions if ingredients weren't wholesale replaced
        var (clonedWater, clonedWaterAdditions) = CloneWater(
            oldWaterGroups,
            command.Ingredients is null ? oldWaterAdditions : [],
            oldToNewIngredientId,
            newRevisionId,
            now
        );
        foreach (var waterRow in clonedWater)
        {
            this.unitOfWork.Add(waterRow);
        }

        foreach (var additionRow in clonedWaterAdditions)
        {
            this.unitOfWork.Add(additionRow);
        }

        var phaseSaveErr = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (phaseSaveErr is not null)
        {
            return CommandResult<UpdateBrewPlanDraftResult>.Failure(phaseSaveErr);
        }

        List<BrewPlanStepRow> newStepRows;
        if (command.Steps is not null)
        {
            var (savedSteps, stepWaveErr) = await this.SaveStepsInWavesAsync(
                ownerId,
                planRow.Id,
                newRevisionId,
                planRow.SourceRecipeVersionId,
                command.Steps,
                newIngredientIds,
                now,
                cancellationToken
            );
            if (stepWaveErr is not null)
            {
                return CommandResult<UpdateBrewPlanDraftResult>.Failure(stepWaveErr);
            }

            newStepRows = savedSteps;
        }
        else
        {
            var (clonedSteps, stepWaveErr) = await this.SaveClonedStepsInWavesAsync(
                oldSteps,
                newRevisionId,
                oldToNewIngredientId,
                now,
                cancellationToken
            );
            if (stepWaveErr is not null)
            {
                return CommandResult<UpdateBrewPlanDraftResult>.Failure(stepWaveErr);
            }

            newStepRows = clonedSteps;
        }

        // Single final update to BrewPlanRow + DomainAuditRow so ConcurrencyVersion advances strictly by +1
        planRow.CurrentRevisionId = newRevisionId;
        if (command.Name.IsSpecified)
        {
            planRow.Name = command.Name.Value!;
        }

        if (command.Notes.IsSpecified)
        {
            planRow.Notes = command.Notes.Value;
        }

        planRow.UpdatedAt = now;
        var nextVersion = this.AdvanceRowVersion(planRow, command.ExpectedConcurrencyVersion);

        var resultDetails = BuildDetailsDto(
            planRow,
            nextVersion,
            newRevisionRow,
            resolvedStyle,
            newIngredientRows,
            canonicalInfoMap,
            newStepRows
        );

        using var revAuditDoc = BrewPlanAuditSnapshots.CreateDraftUpdatedAudit(
            resultDetails,
            createdNewRevision: true
        );
        this.unitOfWork.Add(
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = operationId,
                EntityKind = auditEntityKind,
                EntityId = planRow.Id,
                Action = updateAuditAction,
                Details = revAuditDoc,
                CreatedAt = now,
            }
        );

        phaseSaveErr = await this.CommitWithExceptionMappingAsync(transaction, cancellationToken);
        if (phaseSaveErr is not null)
        {
            return CommandResult<UpdateBrewPlanDraftResult>.Failure(phaseSaveErr);
        }

        return CommandResult<UpdateBrewPlanDraftResult>.Success(
            new UpdateBrewPlanDraftResult(
                operationId,
                resultDetails,
                CreatedNewRevision: true,
                now,
                WasReplayed: false
            )
        );
    }

    public async Task<CommandResult<SetBrewPlanEquipmentResult>> SetDraftEquipmentAsync(
        Guid ownerId,
        PreparedSetBrewPlanEquipment command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                setEquipmentOperationKind,
                command.RequestHash,
                command.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<SetBrewPlanEquipmentResult>.Failure(replayError);
            }

            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<BrewPlanAuditSnapshots.EquipmentSetAuditPayload>(
                    ownerId,
                    existingOperation.Id,
                    command.BrewPlanId,
                    setEquipmentAuditAction,
                    BrewPlanAuditSnapshots.TryParseEquipmentSetAudit,
                    cancellationToken
                );
            if (!ok || payload is null)
            {
                return CommandResult<SetBrewPlanEquipmentResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<SetBrewPlanEquipmentResult>.Success(
                new SetBrewPlanEquipmentResult(
                    existingOperation.Id,
                    payload.BrewPlanId,
                    payload.RevisionId,
                    payload.RevisionNumber,
                    payload.ConcurrencyVersion,
                    payload.Equipment,
                    payload.EquipmentWarnings,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (plan, guardError) = await this.LoadDraftPlanForWriteAsync(
            ownerId,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            cancellationToken
        );
        if (guardError is not null)
        {
            return CommandResult<SetBrewPlanEquipmentResult>.Failure(guardError);
        }

        var planRow = plan!;
        var (equipError, equipCandidates) = await this.ValidateAndLoadEquipmentAsync(
            ownerId,
            command.Equipment,
            cancellationToken
        );
        if (equipError is not null)
        {
            return CommandResult<SetBrewPlanEquipmentResult>.Failure(equipError);
        }

        var priorRevision = await this
            .unitOfWork.GetTable<BrewPlanRevisionRow>()
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.BrewPlanId == planRow.Id
                && r.Id == planRow.CurrentRevisionId
            )
            .FirstOrDefaultAsync(cancellationToken);
        if (priorRevision is null)
        {
            return CommandResult<SetBrewPlanEquipmentResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId")
            );
        }

        var oldIngredients = await this.LoadIngredientsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var oldSteps = await this.LoadStepsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var oldWaterGroups = await this.LoadWaterGroupsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var oldWaterAdditions = await this.LoadWaterAdditionsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );

        var maxRev = await this.GetMaxRevisionNumberAsync(ownerId, planRow.Id, cancellationToken);
        var nextRevNum = maxRev + 1;
        var newRevisionId = Guid.NewGuid();
        var operationId = Guid.NewGuid();
        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());

        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            setEquipmentOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = planRow.Id;
        this.unitOfWork.Add(opRow);

        var newRevisionRow = CloneRevisionHeader(
            priorRevision,
            newRevisionId,
            nextRevNum,
            command.RevisionName ?? priorRevision.NameSnapshot,
            operationId,
            now
        );
        this.unitOfWork.Add(newRevisionRow);

        var oldToNewIngredientId = new Dictionary<Guid, Guid>();
        var (clonedIngredients, _) = CloneIngredients(
            oldIngredients,
            newRevisionId,
            now,
            oldToNewIngredientId
        );
        foreach (var ingRow in clonedIngredients)
        {
            this.unitOfWork.Add(ingRow);
        }

        var (equipmentRows, equipmentSnapshots, equipmentWarnings) = BuildEquipmentRowsAndWarnings(
            ownerId,
            planRow.Id,
            newRevisionId,
            command.Equipment,
            equipCandidates,
            priorRevision.TargetVolumeMl,
            priorRevision.TargetVolumeBasis,
            now
        );
        foreach (var eqRow in equipmentRows)
        {
            this.unitOfWork.Add(eqRow);
        }

        var (clonedWater, clonedAdditions) = CloneWater(
            oldWaterGroups,
            oldWaterAdditions,
            oldToNewIngredientId,
            newRevisionId,
            now
        );
        foreach (var waterRow in clonedWater)
        {
            this.unitOfWork.Add(waterRow);
        }

        foreach (var additionRow in clonedAdditions)
        {
            this.unitOfWork.Add(additionRow);
        }

        var saveErr = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<SetBrewPlanEquipmentResult>.Failure(saveErr);
        }

        var (_, stepErr) = await this.SaveClonedStepsInWavesAsync(
            oldSteps,
            newRevisionId,
            oldToNewIngredientId,
            now,
            cancellationToken
        );
        if (stepErr is not null)
        {
            return CommandResult<SetBrewPlanEquipmentResult>.Failure(stepErr);
        }

        planRow.CurrentRevisionId = newRevisionId;
        planRow.UpdatedAt = now;
        var nextVersion = this.AdvanceRowVersion(planRow, command.ExpectedConcurrencyVersion);

        using var auditDoc = BrewPlanAuditSnapshots.CreateEquipmentSetAudit(
            planRow.Id,
            newRevisionId,
            nextRevNum,
            nextVersion,
            equipmentSnapshots,
            equipmentWarnings
        );
        this.unitOfWork.Add(
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = operationId,
                EntityKind = auditEntityKind,
                EntityId = planRow.Id,
                Action = setEquipmentAuditAction,
                Details = auditDoc,
                CreatedAt = now,
            }
        );

        saveErr = await this.CommitWithExceptionMappingAsync(transaction, cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<SetBrewPlanEquipmentResult>.Failure(saveErr);
        }

        return CommandResult<SetBrewPlanEquipmentResult>.Success(
            new SetBrewPlanEquipmentResult(
                operationId,
                planRow.Id,
                newRevisionId,
                nextRevNum,
                nextVersion,
                equipmentSnapshots,
                equipmentWarnings,
                now,
                WasReplayed: false
            )
        );
    }

    public async Task<CommandResult<SetBrewPlanWaterResult>> SetDraftWaterAsync(
        Guid ownerId,
        PreparedSetBrewPlanWater command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                setWaterOperationKind,
                command.RequestHash,
                command.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<SetBrewPlanWaterResult>.Failure(replayError);
            }

            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<BrewPlanAuditSnapshots.WaterSetAuditPayload>(
                    ownerId,
                    existingOperation.Id,
                    command.BrewPlanId,
                    setWaterAuditAction,
                    BrewPlanAuditSnapshots.TryParseWaterSetAudit,
                    cancellationToken
                );
            if (!ok || payload is null)
            {
                return CommandResult<SetBrewPlanWaterResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<SetBrewPlanWaterResult>.Success(
                new SetBrewPlanWaterResult(
                    existingOperation.Id,
                    payload.BrewPlanId,
                    payload.RevisionId,
                    payload.RevisionNumber,
                    payload.ConcurrencyVersion,
                    payload.WaterGroups,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (plan, guardError) = await this.LoadDraftPlanForWriteAsync(
            ownerId,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            cancellationToken
        );
        if (guardError is not null)
        {
            return CommandResult<SetBrewPlanWaterResult>.Failure(guardError);
        }

        var planRow = plan!;
        var priorRevision = await this
            .unitOfWork.GetTable<BrewPlanRevisionRow>()
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.BrewPlanId == planRow.Id
                && r.Id == planRow.CurrentRevisionId
            )
            .FirstOrDefaultAsync(cancellationToken);
        if (priorRevision is null)
        {
            return CommandResult<SetBrewPlanWaterResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId")
            );
        }

        var inlineIngredients = command
            .WaterGroups.SelectMany(g => g.Additions)
            .Where(a => a.InlineIngredient is not null)
            .Select(a => a.InlineIngredient!)
            .ToList();

        var (ingErr, inlineCanonicalMap) = await this.ValidateIngredientReferencesAsync(
            ownerId,
            planRow.SourceRecipeVersionId,
            inlineIngredients,
            cancellationToken
        );
        if (ingErr is not null)
        {
            return CommandResult<SetBrewPlanWaterResult>.Failure(ingErr);
        }

        var (waterErr, waterProfiles) = await this.ValidateAndLoadWaterProfilesAsync(
            ownerId,
            command.WaterGroups,
            cancellationToken
        );
        if (waterErr is not null)
        {
            return CommandResult<SetBrewPlanWaterResult>.Failure(waterErr);
        }

        var oldIngredients = await this.LoadIngredientsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var oldSteps = await this.LoadStepsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var oldEquipment = await this.LoadEquipmentAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var oldWaterAdditions = await this.LoadWaterAdditionsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );

        var priorWaterAdditionIngredientIds = oldWaterAdditions
            .Select(a => a.IngredientId)
            .ToHashSet();
        var retainedOldIngredients = oldIngredients
            .Where(i => !priorWaterAdditionIngredientIds.Contains(i.Id))
            .ToList();

        var maxRev = await this.GetMaxRevisionNumberAsync(ownerId, planRow.Id, cancellationToken);
        var nextRevNum = maxRev + 1;
        var newRevisionId = Guid.NewGuid();
        var operationId = Guid.NewGuid();
        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());

        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            setWaterOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = planRow.Id;
        this.unitOfWork.Add(opRow);

        var newRevisionRow = CloneRevisionHeader(
            priorRevision,
            newRevisionId,
            nextRevNum,
            command.RevisionName ?? priorRevision.NameSnapshot,
            operationId,
            now
        );
        this.unitOfWork.Add(newRevisionRow);

        var oldToNewIngredientId = new Dictionary<Guid, Guid>();
        var (clonedIngredients, _) = CloneIngredients(
            retainedOldIngredients,
            newRevisionId,
            now,
            oldToNewIngredientId
        );
        foreach (var ingRow in clonedIngredients)
        {
            this.unitOfWork.Add(ingRow);
        }

        var clonedEquipment = CloneEquipment(oldEquipment, newRevisionId, now);
        foreach (var eqRow in clonedEquipment)
        {
            this.unitOfWork.Add(eqRow);
        }

        var nextPos = clonedIngredients.Count == 0 ? 0 : clonedIngredients.Max(i => i.Position) + 1;
        var (waterRows, inlineWaterIngRows, waterAdditionRows) = BuildWaterRows(
            ownerId,
            planRow.Id,
            newRevisionId,
            planRow.SourceRecipeVersionId,
            command.WaterGroups,
            waterProfiles,
            [],
            nextPos,
            now
        );
        foreach (var inlineIng in inlineWaterIngRows)
        {
            this.unitOfWork.Add(inlineIng);
        }

        foreach (var waterRow in waterRows)
        {
            this.unitOfWork.Add(waterRow);
        }

        foreach (var additionRow in waterAdditionRows)
        {
            this.unitOfWork.Add(additionRow);
        }

        var saveErr = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<SetBrewPlanWaterResult>.Failure(saveErr);
        }

        var (_, stepErr) = await this.SaveClonedStepsInWavesAsync(
            oldSteps,
            newRevisionId,
            oldToNewIngredientId,
            now,
            cancellationToken
        );
        if (stepErr is not null)
        {
            return CommandResult<SetBrewPlanWaterResult>.Failure(stepErr);
        }

        planRow.CurrentRevisionId = newRevisionId;
        planRow.UpdatedAt = now;
        var nextVersion = this.AdvanceRowVersion(planRow, command.ExpectedConcurrencyVersion);

        var waterGroupDtos = BuildWaterGroupDtos(
            waterRows,
            waterAdditionRows,
            inlineWaterIngRows,
            inlineCanonicalMap
        );

        using var auditDoc = BrewPlanAuditSnapshots.CreateWaterSetAudit(
            planRow.Id,
            newRevisionId,
            nextRevNum,
            nextVersion,
            waterGroupDtos
        );
        this.unitOfWork.Add(
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = operationId,
                EntityKind = auditEntityKind,
                EntityId = planRow.Id,
                Action = setWaterAuditAction,
                Details = auditDoc,
                CreatedAt = now,
            }
        );

        saveErr = await this.CommitWithExceptionMappingAsync(transaction, cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<SetBrewPlanWaterResult>.Failure(saveErr);
        }

        return CommandResult<SetBrewPlanWaterResult>.Success(
            new SetBrewPlanWaterResult(
                operationId,
                planRow.Id,
                newRevisionId,
                nextRevNum,
                nextVersion,
                waterGroupDtos,
                now,
                WasReplayed: false
            )
        );
    }

    public async Task<CommandResult<ApplyBrewPlanSubstitutionResult>> ApplyDraftSubstitutionAsync(
        Guid ownerId,
        PreparedApplyBrewPlanSubstitution command,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        ValidateOwner(ownerId);
        ArgumentNullException.ThrowIfNull(command);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            command.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                applySubOperationKind,
                command.RequestHash,
                command.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(replayError);
            }

            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<BrewPlanAuditSnapshots.SubstitutionAppliedAuditPayload>(
                    ownerId,
                    existingOperation.Id,
                    command.BrewPlanId,
                    applySubAuditAction,
                    BrewPlanAuditSnapshots.TryParseSubstitutionAppliedAudit,
                    cancellationToken
                );
            if (!ok || payload is null)
            {
                return CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ApplyBrewPlanSubstitutionResult>.Success(
                new ApplyBrewPlanSubstitutionResult(
                    existingOperation.Id,
                    payload.BrewPlanId,
                    payload.RevisionId,
                    payload.RevisionNumber,
                    payload.ConcurrencyVersion,
                    payload.ReplacedPlanIngredientId,
                    payload.AppliedIngredient,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await BrewPlanWriteLocks.AcquireOwnerPlanLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var (plan, guardError) = await this.LoadDraftPlanForWriteAsync(
            ownerId,
            command.BrewPlanId,
            command.ExpectedConcurrencyVersion,
            cancellationToken
        );
        if (guardError is not null)
        {
            return CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(guardError);
        }

        var planRow = plan!;
        var priorRevision = await this
            .unitOfWork.GetTable<BrewPlanRevisionRow>()
            .AsNoTracking()
            .Where(r =>
                r.UserId == ownerId
                && r.BrewPlanId == planRow.Id
                && r.Id == planRow.CurrentRevisionId
            )
            .FirstOrDefaultAsync(cancellationToken);
        if (priorRevision is null)
        {
            return CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "CurrentRevisionId")
            );
        }

        var oldIngredients = await this.LoadIngredientsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var targetRow = oldIngredients.FirstOrDefault(i => i.Id == command.TargetPlanIngredientId);
        if (targetRow is null)
        {
            return CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(
                new CommandError(CommandFailureKind.NotFound, "TargetPlanIngredientId")
            );
        }

        var effectiveStage = command.Stage ?? targetRow.Stage;
        var syntheticPrepared = new PreparedBrewPlanIngredient(
            null,
            targetRow.SourceIngredientId,
            command.CanonicalIngredientId,
            command.UnmappedPackageId,
            command.IngredientReferenceId,
            command.OriginalName,
            command.Amount,
            command.Unit,
            command.IngredientKind,
            command.ManufacturerName,
            command.CountryOfOrigin,
            command.Form,
            command.CropYear,
            command.AlphaAcidPercent,
            command.ColorEbc,
            command.ExtractPercent,
            command.ExtractBasis,
            command.MoisturePercent,
            command.ConcentrationPercent,
            command.ConcentrationBasis,
            command.DensityGPerMl,
            command.GrainState,
            command.PropertyBasis,
            command.StockMode,
            targetRow.Position,
            effectiveStage
        );

        var (ingErr, canonicalMap) = await this.ValidateIngredientReferencesAsync(
            ownerId,
            planRow.SourceRecipeVersionId,
            [syntheticPrepared],
            cancellationToken
        );
        if (ingErr is not null)
        {
            return CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(ingErr);
        }

        var oldSteps = await this.LoadStepsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var oldEquipment = await this.LoadEquipmentAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var oldWaterGroups = await this.LoadWaterGroupsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );
        var oldWaterAdditions = await this.LoadWaterAdditionsAsNoTrackingAsync(
            ownerId,
            planRow.Id,
            priorRevision.Id,
            cancellationToken
        );

        var maxRev = await this.GetMaxRevisionNumberAsync(ownerId, planRow.Id, cancellationToken);
        var nextRevNum = maxRev + 1;
        var newRevisionId = Guid.NewGuid();
        var operationId = Guid.NewGuid();
        var now = InventoryAuditJson.TruncateToUtcMicroseconds(this.timeProvider.GetUtcNow());

        var opRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            applySubOperationKind,
            command.IdempotencyKey,
            command.RequestHash,
            now
        );
        opRow.TargetPlanId = planRow.Id;
        this.unitOfWork.Add(opRow);

        var newRevisionRow = CloneRevisionHeader(
            priorRevision,
            newRevisionId,
            nextRevNum,
            command.RevisionName ?? priorRevision.NameSnapshot,
            operationId,
            now
        );
        this.unitOfWork.Add(newRevisionRow);

        var oldToNewIngredientId = new Dictionary<Guid, Guid>();
        var newIngredientRows = new List<BrewPlanIngredientRow>(oldIngredients.Count);
        BrewPlanIngredientRow? appliedRow = null;

        foreach (var old in oldIngredients)
        {
            var newId = Guid.NewGuid();
            oldToNewIngredientId[old.Id] = newId;

            if (old.Id == targetRow.Id)
            {
                appliedRow = new BrewPlanIngredientRow
                {
                    Id = newId,
                    UserId = ownerId,
                    BrewPlanId = planRow.Id,
                    PlanRevisionId = newRevisionId,
                    SourceRecipeVersionId = old.SourceRecipeVersionId,
                    SourceIngredientId = old.SourceIngredientId,
                    CanonicalIngredientId = command.CanonicalIngredientId,
                    UnmappedPackageId = command.UnmappedPackageId,
                    IngredientReferenceId = command.IngredientReferenceId,
                    OriginalName = command.OriginalName,
                    Amount = command.Amount,
                    Unit = command.Unit,
                    IngredientKind = command.IngredientKind,
                    ManufacturerName = command.ManufacturerName,
                    CountryOfOrigin = command.CountryOfOrigin,
                    Form = command.Form,
                    CropYear = command.CropYear,
                    AlphaAcidPercent = command.AlphaAcidPercent,
                    ColorEbc = command.ColorEbc,
                    ExtractPercent = command.ExtractPercent,
                    ExtractBasis = command.ExtractBasis,
                    MoisturePercent = command.MoisturePercent,
                    ConcentrationPercent = command.ConcentrationPercent,
                    ConcentrationBasis = command.ConcentrationBasis,
                    DensityGPerMl = command.DensityGPerMl,
                    GrainState = command.GrainState,
                    PropertyBasis = command.PropertyBasis,
                    StockMode = command.StockMode,
                    Position = old.Position,
                    Stage = effectiveStage,
                    CreatedAt = now,
                };
                newIngredientRows.Add(appliedRow);
            }
            else
            {
                newIngredientRows.Add(CloneSingleIngredient(old, newId, newRevisionId, now));
            }
        }

        foreach (var ingRow in newIngredientRows)
        {
            this.unitOfWork.Add(ingRow);
        }

        var clonedEquipment = CloneEquipment(oldEquipment, newRevisionId, now);
        foreach (var eqRow in clonedEquipment)
        {
            this.unitOfWork.Add(eqRow);
        }

        var (clonedWater, clonedAdditions) = CloneWater(
            oldWaterGroups,
            oldWaterAdditions,
            oldToNewIngredientId,
            newRevisionId,
            now
        );
        foreach (var waterRow in clonedWater)
        {
            this.unitOfWork.Add(waterRow);
        }

        foreach (var additionRow in clonedAdditions)
        {
            this.unitOfWork.Add(additionRow);
        }

        var saveErr = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(saveErr);
        }

        var (_, stepErr) = await this.SaveClonedStepsInWavesAsync(
            oldSteps,
            newRevisionId,
            oldToNewIngredientId,
            now,
            cancellationToken
        );
        if (stepErr is not null)
        {
            return CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(stepErr);
        }

        planRow.CurrentRevisionId = newRevisionId;
        planRow.UpdatedAt = now;
        var nextVersion = this.AdvanceRowVersion(planRow, command.ExpectedConcurrencyVersion);

        CanonicalInfo? canInfo = null;
        if (appliedRow!.CanonicalIngredientId.HasValue)
        {
            canonicalMap.TryGetValue(appliedRow.CanonicalIngredientId.Value, out canInfo);
        }

        var appliedDto = MapIngredientDto(appliedRow, canInfo);

        using var auditDoc = BrewPlanAuditSnapshots.CreateSubstitutionAppliedAudit(
            planRow.Id,
            newRevisionId,
            nextRevNum,
            nextVersion,
            command.TargetPlanIngredientId,
            appliedDto
        );
        this.unitOfWork.Add(
            new DomainAuditRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                OperationId = operationId,
                EntityKind = auditEntityKind,
                EntityId = planRow.Id,
                Action = applySubAuditAction,
                Details = auditDoc,
                CreatedAt = now,
            }
        );

        saveErr = await this.CommitWithExceptionMappingAsync(transaction, cancellationToken);
        if (saveErr is not null)
        {
            return CommandResult<ApplyBrewPlanSubstitutionResult>.Failure(saveErr);
        }

        return CommandResult<ApplyBrewPlanSubstitutionResult>.Success(
            new ApplyBrewPlanSubstitutionResult(
                operationId,
                planRow.Id,
                newRevisionId,
                nextRevNum,
                nextVersion,
                command.TargetPlanIngredientId,
                appliedDto,
                now,
                WasReplayed: false
            )
        );
    }

    private async Task<(BrewPlanRow? Plan, CommandError? Error)> LoadDraftPlanForWriteAsync(
        Guid ownerId,
        Guid brewPlanId,
        long expectedConcurrencyVersion,
        CancellationToken cancellationToken
    )
    {
        var plan = await this
            .unitOfWork.GetTable<BrewPlanRow>()
            .SingleOrDefaultAsync(
                p => p.UserId == ownerId && p.Id == brewPlanId,
                cancellationToken
            );

        if (plan is null)
        {
            return (null, new CommandError(CommandFailureKind.NotFound, "BrewPlanId"));
        }

        if (plan.ArchivedAt is not null)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "ArchivedAt"));
        }

        if (
            !string.Equals(plan.Status, "Draft", StringComparison.Ordinal)
            || plan.FrozenRevisionId.HasValue
        )
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "Status"));
        }

        if (
            plan.ConcurrencyVersion == long.MaxValue
            || plan.ConcurrencyVersion != expectedConcurrencyVersion
        )
        {
            return (
                null,
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            );
        }

        return (plan, null);
    }

    private async Task<BrewPlanBeerStyle?> ValidateAndLoadStyleAsync(
        Guid? beerStyleId,
        CancellationToken cancellationToken,
        bool includeInactive = false
    )
    {
        if (!beerStyleId.HasValue)
        {
            return null;
        }

        return await this
            .unitOfWork.GetTable<BeerStyleRow>()
            .AsNoTracking()
            .Where(s => s.Id == beerStyleId.Value && (includeInactive || s.IsActive))
            .Select(s => new BrewPlanBeerStyle(
                s.Id,
                s.Standard,
                s.StandardVersion,
                s.DatasetRevision,
                s.Code,
                s.Name
            ))
            .FirstOrDefaultAsync(cancellationToken);
    }

    private Task<bool> CalculationPolicyExistsAsync(
        Guid policyId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<CalculationPolicyRow>()
            .AsNoTracking()
            .AnyAsync(p => p.Id == policyId, cancellationToken);

    private async Task<(
        CommandError? Error,
        IReadOnlyDictionary<Guid, CanonicalInfo> CanonicalMap
    )> ValidateIngredientReferencesAsync(
        Guid ownerId,
        Guid sourceRecipeVersionId,
        IReadOnlyList<PreparedBrewPlanIngredient> ingredients,
        CancellationToken cancellationToken
    )
    {
        var canonicalIds = ingredients
            .Where(i => i.CanonicalIngredientId.HasValue)
            .Select(i => i.CanonicalIngredientId!.Value)
            .Distinct()
            .ToArray();

        var canonicalMap = await this.LoadCanonicalInfoMapAsync(canonicalIds, cancellationToken);
        foreach (var cid in canonicalIds)
        {
            if (!canonicalMap.TryGetValue(cid, out var info) || !info.IsActive)
            {
                return (
                    new CommandError(CommandFailureKind.NotFound, "CanonicalIngredientId"),
                    canonicalMap
                );
            }
        }

        var packageIds = ingredients
            .Where(i => i.UnmappedPackageId.HasValue)
            .Select(i => i.UnmappedPackageId!.Value)
            .Distinct()
            .ToArray();

        if (packageIds.Length > 0)
        {
            var validPackageIds = await this
                .unitOfWork.GetTable<InventoryItemRow>()
                .AsNoTracking()
                .Where(p =>
                    p.UserId == ownerId && p.ArchivedAt == null && packageIds.Contains(p.Id)
                )
                .Select(p => p.Id)
                .ToListAsync(cancellationToken);
            if (validPackageIds.Count != packageIds.Length)
            {
                return (
                    new CommandError(CommandFailureKind.NotFound, "UnmappedPackageId"),
                    canonicalMap
                );
            }
        }

        var referenceIds = ingredients
            .Where(i => i.IngredientReferenceId.HasValue)
            .Select(i => i.IngredientReferenceId!.Value)
            .Distinct()
            .ToArray();

        if (referenceIds.Length > 0)
        {
            var validRefCount = await this
                .unitOfWork.GetTable<IngredientReferenceRow>()
                .AsNoTracking()
                .Where(r => referenceIds.Contains(r.Id))
                .CountAsync(cancellationToken);
            if (validRefCount != referenceIds.Length)
            {
                return (
                    new CommandError(CommandFailureKind.NotFound, "IngredientReferenceId"),
                    canonicalMap
                );
            }
        }

        var sourceIngredientIds = ingredients
            .Where(i => i.SourceIngredientId.HasValue)
            .Select(i => i.SourceIngredientId!.Value)
            .Distinct()
            .ToArray();

        if (sourceIngredientIds.Length > 0)
        {
            var validSourceCount = await this
                .unitOfWork.GetTable<RecipeIngredientRow>()
                .AsNoTracking()
                .Where(si =>
                    si.UserId == ownerId
                    && si.RecipeVersionId == sourceRecipeVersionId
                    && sourceIngredientIds.Contains(si.Id)
                )
                .CountAsync(cancellationToken);
            if (validSourceCount != sourceIngredientIds.Length)
            {
                return (
                    new CommandError(CommandFailureKind.NotFound, "SourceIngredientId"),
                    canonicalMap
                );
            }
        }

        return (null, canonicalMap);
    }

    private async Task<CommandError?> ValidateStepSourceReferencesAsync(
        Guid ownerId,
        Guid sourceRecipeVersionId,
        IReadOnlyList<PreparedBrewPlanStep> steps,
        CancellationToken cancellationToken
    )
    {
        var sourceStepIds = steps
            .Where(s => s.SourceStepId.HasValue)
            .Select(s => s.SourceStepId!.Value)
            .Distinct()
            .ToArray();

        if (sourceStepIds.Length == 0)
        {
            return null;
        }

        var validCount = await this
            .unitOfWork.GetTable<RecipeStepRow>()
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId
                && s.RecipeVersionId == sourceRecipeVersionId
                && sourceStepIds.Contains(s.Id)
            )
            .CountAsync(cancellationToken);

        return validCount == sourceStepIds.Length
            ? null
            : new CommandError(CommandFailureKind.NotFound, "SourceStepId");
    }

    private async Task<(
        CommandError? Error,
        Dictionary<Guid, BrewPlanEquipmentCandidateRead> Candidates
    )> ValidateAndLoadEquipmentAsync(
        Guid ownerId,
        IReadOnlyList<PreparedBrewPlanEquipmentSelection> selections,
        CancellationToken cancellationToken
    )
    {
        var candidates = new Dictionary<Guid, BrewPlanEquipmentCandidateRead>();
        if (selections.Count == 0)
        {
            return (null, candidates);
        }

        var eqIds = selections.Select(e => e.EquipmentId).Distinct().ToArray();
        var eqRows = await BrewPlanAdaptationReadRepository
            .BuildEquipmentCandidatesQueryable(
                this.unitOfWork.GetTable<EquipmentRow>(),
                ownerId,
                eqIds
            )
            .ToListAsync(cancellationToken);

        var openUses = await BrewPlanAdaptationReadRepository
            .BuildOpenEquipmentOccupanciesQueryable(
                this.unitOfWork.GetTable<BrewEquipmentUseRow>(),
                this.unitOfWork.GetTable<BrewSessionRow>(),
                ownerId,
                eqIds
            )
            .ToListAsync(cancellationToken);

        var occMap = openUses
            .GroupBy(u => u.EquipmentId)
            .ToDictionary(
                g => g.Key,
                g =>
                    (IReadOnlyList<BrewPlanEquipmentOccupancyRead>)
                        g.Select(u => new BrewPlanEquipmentOccupancyRead(
                                u.BrewSessionId,
                                u.BrewSessionName,
                                u.BrewPlanId
                            ))
                            .ToList()
            );

        foreach (var eq in eqRows)
        {
            occMap.TryGetValue(eq.EquipmentId, out var occs);
            candidates[eq.EquipmentId] = new BrewPlanEquipmentCandidateRead(
                eq.EquipmentId,
                eq.Kind,
                eq.Name,
                eq.OperationalStatus,
                eq.StatusNote,
                eq.CapacityMl,
                eq.WorkingMinMl,
                eq.WorkingRecommendedMl,
                eq.WorkingMaxMl,
                eq.FermentationMaxMl,
                eq.BoilOffMlPerHour,
                eq.IsArchived,
                eq.Powers,
                occs ?? []
            );
        }

        foreach (var sel in selections)
        {
            if (!candidates.TryGetValue(sel.EquipmentId, out var cand) || cand.IsArchived)
            {
                return (new CommandError(CommandFailureKind.NotFound, "EquipmentId"), candidates);
            }

            if (sel.PowerId.HasValue && !cand.Powers.Any(p => p.PowerId == sel.PowerId.Value))
            {
                return (new CommandError(CommandFailureKind.NotFound, "PowerId"), candidates);
            }
        }

        return (null, candidates);
    }

    private async Task<(
        CommandError? Error,
        Dictionary<Guid, BrewPlanWaterProfileSummaryRead> Profiles
    )> ValidateAndLoadWaterProfilesAsync(
        Guid ownerId,
        IReadOnlyList<PreparedBrewPlanWaterGroup> groups,
        CancellationToken cancellationToken
    )
    {
        var profileIds = groups
            .Where(g => g.WaterProfileId.HasValue)
            .Select(g => g.WaterProfileId!.Value)
            .Distinct()
            .ToArray();

        if (profileIds.Length == 0)
        {
            return (null, new Dictionary<Guid, BrewPlanWaterProfileSummaryRead>());
        }

        var rows = await BrewPlanAdaptationReadRepository
            .BuildWaterProfilesQueryable(
                this.unitOfWork.GetTable<WaterProfileRow>(),
                ownerId,
                profileIds
            )
            .ToListAsync(cancellationToken);

        var dict = rows.ToDictionary(r => r.WaterProfileId);
        foreach (var pid in profileIds)
        {
            if (!dict.TryGetValue(pid, out var wp) || wp.IsArchived)
            {
                return (new CommandError(CommandFailureKind.NotFound, "WaterProfileId"), dict);
            }
        }

        return (null, dict);
    }

    private async Task<Dictionary<Guid, CanonicalInfo>> LoadCanonicalInfoMapAsync(
        IEnumerable<Guid> canonicalIds,
        CancellationToken cancellationToken
    )
    {
        var distinct = canonicalIds.Distinct().ToArray();
        if (distinct.Length == 0)
        {
            return new Dictionary<Guid, CanonicalInfo>();
        }

        var rows = await this
            .unitOfWork.GetTable<CanonicalIngredientRow>()
            .AsNoTracking()
            .Where(c => distinct.Contains(c.Id))
            .Select(c => new CanonicalInfo(c.Id, c.Kind, c.Name, c.IsActive))
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(c => c.Id);
    }

    private async Task<int> GetMaxRevisionNumberAsync(
        Guid ownerId,
        Guid brewPlanId,
        CancellationToken cancellationToken
    ) =>
        await this
            .unitOfWork.GetTable<BrewPlanRevisionRow>()
            .AsNoTracking()
            .Where(r => r.UserId == ownerId && r.BrewPlanId == brewPlanId)
            .Select(r => r.RevisionNumber)
            .MaxAsync(cancellationToken);

    private Task<List<BrewPlanIngredientRow>> LoadIngredientsAsNoTrackingAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewPlanIngredientRow>()
            .AsNoTracking()
            .Where(i =>
                i.UserId == ownerId && i.BrewPlanId == brewPlanId && i.PlanRevisionId == revisionId
            )
            .OrderBy(i => i.Position)
            .ThenBy(i => i.Id)
            .ToListAsync(cancellationToken);

    private Task<List<BrewPlanStepRow>> LoadStepsAsNoTrackingAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewPlanStepRow>()
            .AsNoTracking()
            .Where(s =>
                s.UserId == ownerId && s.BrewPlanId == brewPlanId && s.PlanRevisionId == revisionId
            )
            .OrderBy(s => s.Position)
            .ThenBy(s => s.Id)
            .ToListAsync(cancellationToken);

    private Task<List<BrewPlanEquipmentRow>> LoadEquipmentAsNoTrackingAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewPlanEquipmentRow>()
            .AsNoTracking()
            .Where(e =>
                e.UserId == ownerId && e.BrewPlanId == brewPlanId && e.PlanRevisionId == revisionId
            )
            .OrderBy(e => e.Role)
            .ThenBy(e => e.Id)
            .ToListAsync(cancellationToken);

    private Task<List<BrewPlanWaterRow>> LoadWaterGroupsAsNoTrackingAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewPlanWaterRow>()
            .AsNoTracking()
            .Where(w =>
                w.UserId == ownerId && w.BrewPlanId == brewPlanId && w.PlanRevisionId == revisionId
            )
            .OrderBy(w => w.Id)
            .ToListAsync(cancellationToken);

    private Task<List<BrewPlanWaterAdditionRow>> LoadWaterAdditionsAsNoTrackingAsync(
        Guid ownerId,
        Guid brewPlanId,
        Guid revisionId,
        CancellationToken cancellationToken
    ) =>
        this
            .unitOfWork.GetTable<BrewPlanWaterAdditionRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId && a.BrewPlanId == brewPlanId && a.PlanRevisionId == revisionId
            )
            .OrderBy(a => a.Id)
            .ToListAsync(cancellationToken);

    private static (List<BrewPlanIngredientRow> Rows, List<Guid> Ids) BuildIngredientRows(
        Guid ownerId,
        Guid planId,
        Guid revisionId,
        Guid sourceRecipeVersionId,
        IReadOnlyList<PreparedBrewPlanIngredient> inputs,
        DateTimeOffset now
    )
    {
        var rows = new List<BrewPlanIngredientRow>(inputs.Count);
        var ids = new List<Guid>(inputs.Count);

        foreach (var item in inputs)
        {
            var id = Guid.NewGuid();
            ids.Add(id);
            rows.Add(
                new BrewPlanIngredientRow
                {
                    Id = id,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revisionId,
                    SourceRecipeVersionId = sourceRecipeVersionId,
                    SourceIngredientId = item.SourceIngredientId,
                    CanonicalIngredientId = item.CanonicalIngredientId,
                    UnmappedPackageId = item.UnmappedPackageId,
                    IngredientReferenceId = item.IngredientReferenceId,
                    OriginalName = item.OriginalName,
                    Amount = item.Amount,
                    Unit = item.Unit,
                    IngredientKind = item.IngredientKind,
                    ManufacturerName = item.ManufacturerName,
                    CountryOfOrigin = item.CountryOfOrigin,
                    Form = item.Form,
                    CropYear = item.CropYear,
                    AlphaAcidPercent = item.AlphaAcidPercent,
                    ColorEbc = item.ColorEbc,
                    ExtractPercent = item.ExtractPercent,
                    ExtractBasis = item.ExtractBasis,
                    MoisturePercent = item.MoisturePercent,
                    ConcentrationPercent = item.ConcentrationPercent,
                    ConcentrationBasis = item.ConcentrationBasis,
                    DensityGPerMl = item.DensityGPerMl,
                    GrainState = item.GrainState,
                    PropertyBasis = item.PropertyBasis,
                    StockMode = item.StockMode,
                    Position = item.Position,
                    Stage = item.Stage,
                    CreatedAt = now,
                }
            );
        }

        return (rows, ids);
    }

    private (
        List<BrewPlanEquipmentRow> Rows,
        IReadOnlyList<BrewPlanEquipmentSnapshot> Snapshots,
        IReadOnlyList<BrewPlanEquipmentWarning> Warnings
    ) BuildEquipmentRowsAndWarnings(
        Guid ownerId,
        Guid planId,
        Guid revisionId,
        IReadOnlyList<PreparedBrewPlanEquipmentSelection> selections,
        IReadOnlyDictionary<Guid, BrewPlanEquipmentCandidateRead> candidates,
        decimal? plannedVolumeMl,
        string? plannedVolumeBasis,
        DateTimeOffset now
    )
    {
        var rows = new List<BrewPlanEquipmentRow>(selections.Count);
        var snapshots = new List<BrewPlanEquipmentSnapshot>(selections.Count);
        var evalPairs = new List<(
            Guid EquipmentId,
            string Role,
            BrewPlanEquipmentCandidateRead Candidate
        )>(selections.Count);

        foreach (var sel in selections)
        {
            var cand = candidates[sel.EquipmentId];
            var power = sel.PowerId.HasValue
                ? cand.Powers.First(p => p.PowerId == sel.PowerId.Value)
                : null;
            var linkId = Guid.NewGuid();

            rows.Add(
                new BrewPlanEquipmentRow
                {
                    Id = linkId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revisionId,
                    EquipmentId = sel.EquipmentId,
                    PowerId = sel.PowerId,
                    Role = sel.Role,
                    NameSnapshot = cand.Name,
                    CapacityMl = cand.CapacityMl,
                    WorkingMinMl = cand.WorkingMinMl,
                    WorkingMaxMl = cand.WorkingMaxMl,
                    FermentationMaxMl = cand.FermentationMaxMl,
                    Watts = power?.Watts,
                    HeatingCPerSecond = power?.HeatingCPerSecond,
                    BoilOffMlPerHour = cand.BoilOffMlPerHour,
                    CreatedAt = now,
                }
            );

            snapshots.Add(
                new BrewPlanEquipmentSnapshot(
                    linkId,
                    sel.EquipmentId,
                    sel.PowerId,
                    sel.Role,
                    cand.Name,
                    cand.CapacityMl,
                    cand.WorkingMinMl,
                    cand.WorkingMaxMl,
                    cand.FermentationMaxMl,
                    power?.Watts,
                    power?.HeatingCPerSecond,
                    cand.BoilOffMlPerHour,
                    now
                )
            );

            evalPairs.Add((sel.EquipmentId, sel.Role, cand));
        }

        var warnings = BrewPlanEquipmentWarningsEvaluator.Evaluate(
            evalPairs,
            plannedVolumeMl,
            plannedVolumeBasis,
            this.volumeCalculator
        );

        return (rows, snapshots, warnings);
    }

    private static (
        List<BrewPlanWaterRow> WaterRows,
        List<BrewPlanIngredientRow> InlineIngredients,
        List<BrewPlanWaterAdditionRow> AdditionRows
    ) BuildWaterRows(
        Guid ownerId,
        Guid planId,
        Guid revisionId,
        Guid sourceRecipeVersionId,
        IReadOnlyList<PreparedBrewPlanWaterGroup> groups,
        IReadOnlyDictionary<Guid, BrewPlanWaterProfileSummaryRead> profiles,
        IReadOnlyList<Guid> mainIngredientIds,
        int nextInlinePosition,
        DateTimeOffset now
    )
    {
        var waterRows = new List<BrewPlanWaterRow>(groups.Count);
        var inlineIngredients = new List<BrewPlanIngredientRow>();
        var additionRows = new List<BrewPlanWaterAdditionRow>();
        var inlinePos = nextInlinePosition;

        foreach (var g in groups)
        {
            BrewPlanWaterProfileSummaryRead? profile = null;
            if (g.WaterProfileId.HasValue)
            {
                profiles.TryGetValue(g.WaterProfileId.Value, out profile);
            }

            var waterGroupId = Guid.NewGuid();
            waterRows.Add(
                new BrewPlanWaterRow
                {
                    Id = waterGroupId,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revisionId,
                    Kind = g.Kind,
                    WaterProfileId = g.WaterProfileId,
                    SourceName = g.SourceName ?? profile?.Name,
                    VolumeMl = g.VolumeMl,
                    SourceCaPpm = g.SourceCaPpm ?? profile?.CaPpm,
                    SourceMgPpm = g.SourceMgPpm ?? profile?.MgPpm,
                    SourceNaPpm = g.SourceNaPpm ?? profile?.NaPpm,
                    SourceClPpm = g.SourceClPpm ?? profile?.ClPpm,
                    SourceSo4Ppm = g.SourceSo4Ppm ?? profile?.So4Ppm,
                    SourceHco3Ppm = g.SourceHco3Ppm ?? profile?.Hco3Ppm,
                    SourcePh = g.SourcePh ?? profile?.Ph,
                    TargetCaMinPpm = g.TargetCaMinPpm,
                    TargetCaMaxPpm = g.TargetCaMaxPpm,
                    TargetMgMinPpm = g.TargetMgMinPpm,
                    TargetMgMaxPpm = g.TargetMgMaxPpm,
                    TargetNaMinPpm = g.TargetNaMinPpm,
                    TargetNaMaxPpm = g.TargetNaMaxPpm,
                    TargetClMinPpm = g.TargetClMinPpm,
                    TargetClMaxPpm = g.TargetClMaxPpm,
                    TargetSo4MinPpm = g.TargetSo4MinPpm,
                    TargetSo4MaxPpm = g.TargetSo4MaxPpm,
                    TargetHco3MinPpm = g.TargetHco3MinPpm,
                    TargetHco3MaxPpm = g.TargetHco3MaxPpm,
                    PredictedCaPpm = g.PredictedCaPpm,
                    PredictedMgPpm = g.PredictedMgPpm,
                    PredictedNaPpm = g.PredictedNaPpm,
                    PredictedClPpm = g.PredictedClPpm,
                    PredictedSo4Ppm = g.PredictedSo4Ppm,
                    PredictedHco3Ppm = g.PredictedHco3Ppm,
                    TreatmentState = g.TreatmentState,
                    CalculationMethod = g.CalculationMethod,
                    Notes = g.Notes,
                    CreatedAt = now,
                }
            );

            foreach (var add in g.Additions)
            {
                Guid ingredientId;
                if (add.LinkedIngredientIndex.HasValue)
                {
                    ingredientId = mainIngredientIds[add.LinkedIngredientIndex.Value];
                }
                else
                {
                    var item = add.InlineIngredient!;
                    ingredientId = Guid.NewGuid();
                    inlineIngredients.Add(
                        new BrewPlanIngredientRow
                        {
                            Id = ingredientId,
                            UserId = ownerId,
                            BrewPlanId = planId,
                            PlanRevisionId = revisionId,
                            SourceRecipeVersionId = sourceRecipeVersionId,
                            SourceIngredientId = item.SourceIngredientId,
                            CanonicalIngredientId = item.CanonicalIngredientId,
                            UnmappedPackageId = item.UnmappedPackageId,
                            IngredientReferenceId = item.IngredientReferenceId,
                            OriginalName = item.OriginalName,
                            Amount = item.Amount,
                            Unit = item.Unit,
                            IngredientKind = item.IngredientKind,
                            ManufacturerName = item.ManufacturerName,
                            CountryOfOrigin = item.CountryOfOrigin,
                            Form = item.Form,
                            CropYear = item.CropYear,
                            AlphaAcidPercent = item.AlphaAcidPercent,
                            ColorEbc = item.ColorEbc,
                            ExtractPercent = item.ExtractPercent,
                            ExtractBasis = item.ExtractBasis,
                            MoisturePercent = item.MoisturePercent,
                            ConcentrationPercent = item.ConcentrationPercent,
                            ConcentrationBasis = item.ConcentrationBasis,
                            DensityGPerMl = item.DensityGPerMl,
                            GrainState = item.GrainState,
                            PropertyBasis = item.PropertyBasis,
                            StockMode = item.StockMode,
                            Position = inlinePos++,
                            Stage = item.Stage,
                            CreatedAt = now,
                        }
                    );
                }

                additionRows.Add(
                    new BrewPlanWaterAdditionRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = ownerId,
                        BrewPlanId = planId,
                        PlanRevisionId = revisionId,
                        WaterGroupId = waterGroupId,
                        IngredientId = ingredientId,
                        CreatedAt = now,
                    }
                );
            }
        }

        return (waterRows, inlineIngredients, additionRows);
    }

    private async Task<(List<BrewPlanStepRow> Rows, CommandError? Error)> SaveStepsInWavesAsync(
        Guid ownerId,
        Guid planId,
        Guid revisionId,
        Guid sourceRecipeVersionId,
        IReadOnlyList<PreparedBrewPlanStep> inputs,
        IReadOnlyList<Guid> ingredientIds,
        DateTimeOffset now,
        CancellationToken cancellationToken
    )
    {
        if (inputs.Count == 0)
        {
            return ([], null);
        }

        var stepIds = Enumerable.Range(0, inputs.Count).Select(_ => Guid.NewGuid()).ToArray();
        var depths = ComputeDepths(inputs);
        var rows = new List<BrewPlanStepRow>(inputs.Count);

        foreach (
            var wave in Enumerable
                .Range(0, inputs.Count)
                .GroupBy(i => depths[i])
                .OrderBy(g => g.Key)
        )
        {
            var waveRows = new List<BrewPlanStepRow>();
            foreach (var i in wave)
            {
                var s = inputs[i];
                var row = new BrewPlanStepRow
                {
                    Id = stepIds[i],
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = revisionId,
                    SourceRecipeVersionId = sourceRecipeVersionId,
                    SourceStepId = s.SourceStepId,
                    ParentStepId = s.ParentStepIndex.HasValue
                        ? stepIds[s.ParentStepIndex.Value]
                        : null,
                    IngredientId = s.IngredientIndex.HasValue
                        ? ingredientIds[s.IngredientIndex.Value]
                        : null,
                    Kind = s.Kind,
                    Position = s.Position,
                    Name = s.Name,
                    Description = s.Description,
                    DurationSeconds = s.DurationSeconds,
                    RelativeOffsetSeconds = s.RelativeOffsetSeconds,
                    TemperatureMinC = s.TemperatureMinC,
                    TemperatureMaxC = s.TemperatureMaxC,
                    PhMin = s.PhMin,
                    PhMax = s.PhMax,
                    ExpectedMeasurement = s.ExpectedMeasurement,
                    CreatedAt = now,
                };
                waveRows.Add(row);
                rows.Add(row);
            }

            foreach (var waveRow in waveRows)
            {
                this.unitOfWork.Add(waveRow);
            }

            var err = await this.SaveWithExceptionMappingAsync(cancellationToken);
            if (err is not null)
            {
                return (rows, err);
            }
        }

        return (rows, null);
    }

    private Task<(List<BrewPlanStepRow> Rows, CommandError? Error)> SaveClonedStepsInWavesAsync(
        IReadOnlyList<BrewPlanStepRow> oldSteps,
        Guid newRevisionId,
        IReadOnlyDictionary<Guid, Guid> oldToNewIngredientId,
        DateTimeOffset now,
        CancellationToken cancellationToken
    ) =>
        SaveClonedStepsInWavesCoreAsync(
            this.unitOfWork,
            this.SaveWithExceptionMappingAsync,
            oldSteps,
            newRevisionId,
            oldToNewIngredientId,
            now,
            cancellationToken
        );

    internal static async Task<(
        List<BrewPlanStepRow> Rows,
        CommandError? Error
    )> SaveClonedStepsInWavesCoreAsync(
        IUnitOfWork unitOfWork,
        Func<CancellationToken, Task<CommandError?>> saveAsync,
        IReadOnlyList<BrewPlanStepRow> oldSteps,
        Guid newRevisionId,
        IReadOnlyDictionary<Guid, Guid> oldToNewIngredientId,
        DateTimeOffset now,
        CancellationToken cancellationToken,
        Guid? overrideBrewPlanId = null
    )
    {
        if (oldSteps.Count == 0)
        {
            return ([], null);
        }

        var indexById = new Dictionary<Guid, int>(oldSteps.Count);
        var newIds = new Guid[oldSteps.Count];
        for (var i = 0; i < oldSteps.Count; i++)
        {
            indexById[oldSteps[i].Id] = i;
            newIds[i] = Guid.NewGuid();
        }

        var depths = new int[oldSteps.Count];
        for (var i = 0; i < oldSteps.Count; i++)
        {
            var depth = 0;
            var parentId = oldSteps[i].ParentStepId;
            while (parentId.HasValue && indexById.TryGetValue(parentId.Value, out var pIdx))
            {
                depth++;
                parentId = oldSteps[pIdx].ParentStepId;
            }

            depths[i] = depth;
        }

        var rows = new List<BrewPlanStepRow>(oldSteps.Count);
        foreach (
            var wave in Enumerable
                .Range(0, oldSteps.Count)
                .GroupBy(i => depths[i])
                .OrderBy(g => g.Key)
        )
        {
            var waveRows = new List<BrewPlanStepRow>();
            foreach (var i in wave)
            {
                var old = oldSteps[i];
                Guid? newParentId =
                    old.ParentStepId.HasValue
                    && indexById.TryGetValue(old.ParentStepId.Value, out var pIdx)
                        ? newIds[pIdx]
                        : null;
                Guid? newIngId =
                    old.IngredientId.HasValue
                    && oldToNewIngredientId.TryGetValue(old.IngredientId.Value, out var mappedIng)
                        ? mappedIng
                        : null;

                var cloned = new BrewPlanStepRow
                {
                    Id = newIds[i],
                    UserId = old.UserId,
                    BrewPlanId = overrideBrewPlanId ?? old.BrewPlanId,
                    PlanRevisionId = newRevisionId,
                    SourceRecipeVersionId = old.SourceRecipeVersionId,
                    SourceStepId = old.SourceStepId,
                    ParentStepId = newParentId,
                    IngredientId = newIngId,
                    Kind = old.Kind,
                    Position = old.Position,
                    Name = old.Name,
                    Description = old.Description,
                    DurationSeconds = old.DurationSeconds,
                    RelativeOffsetSeconds = old.RelativeOffsetSeconds,
                    TemperatureMinC = old.TemperatureMinC,
                    TemperatureMaxC = old.TemperatureMaxC,
                    PhMin = old.PhMin,
                    PhMax = old.PhMax,
                    ExpectedMeasurement = old.ExpectedMeasurement,
                    CreatedAt = now,
                };
                waveRows.Add(cloned);
                rows.Add(cloned);
            }

            foreach (var waveRow in waveRows)
            {
                unitOfWork.Add(waveRow);
            }

            var err = await saveAsync(cancellationToken);
            if (err is not null)
            {
                return (rows, err);
            }
        }

        return (rows, null);
    }

    private static int[] ComputeDepths(IReadOnlyList<PreparedBrewPlanStep> steps)
    {
        var depths = new int[steps.Count];
        for (var i = 0; i < steps.Count; i++)
        {
            var depth = 0;
            var parent = steps[i].ParentStepIndex;
            while (parent.HasValue)
            {
                depth++;
                parent = steps[parent.Value].ParentStepIndex;
            }

            depths[i] = depth;
        }

        return depths;
    }

    internal static BrewPlanRevisionRow CloneRevisionHeader(
        BrewPlanRevisionRow prior,
        Guid newRevisionId,
        int revisionNumber,
        string nameSnapshot,
        Guid operationId,
        DateTimeOffset now,
        Guid? overrideBrewPlanId = null
    ) =>
        new()
        {
            Id = newRevisionId,
            UserId = prior.UserId,
            BrewPlanId = overrideBrewPlanId ?? prior.BrewPlanId,
            SourceRecipeVersionId = prior.SourceRecipeVersionId,
            RevisionNumber = revisionNumber,
            NameSnapshot = nameSnapshot,
            TargetVolumeMl = prior.TargetVolumeMl,
            TargetVolumeBasis = prior.TargetVolumeBasis,
            TargetOgBrix = prior.TargetOgBrix,
            TargetFgBrix = prior.TargetFgBrix,
            TargetAbvPercent = prior.TargetAbvPercent,
            TargetIbu = prior.TargetIbu,
            TargetColorEbc = prior.TargetColorEbc,
            EfficiencyPercent = prior.EfficiencyPercent,
            EfficiencyBasis = prior.EfficiencyBasis,
            BeerStyleId = prior.BeerStyleId,
            CalculationPolicyId = prior.CalculationPolicyId,
            OperationId = operationId,
            CreatedAt = now,
        };

    internal static (List<BrewPlanIngredientRow> Rows, List<Guid> Ids) CloneIngredients(
        IReadOnlyList<BrewPlanIngredientRow> oldIngredients,
        Guid newRevisionId,
        DateTimeOffset now,
        Dictionary<Guid, Guid> oldToNewMap,
        Guid? overrideBrewPlanId = null
    )
    {
        var rows = new List<BrewPlanIngredientRow>(oldIngredients.Count);
        var ids = new List<Guid>(oldIngredients.Count);
        foreach (var old in oldIngredients)
        {
            var newId = Guid.NewGuid();
            oldToNewMap[old.Id] = newId;
            ids.Add(newId);
            rows.Add(CloneSingleIngredient(old, newId, newRevisionId, now, overrideBrewPlanId));
        }

        return (rows, ids);
    }

    internal static BrewPlanIngredientRow CloneSingleIngredient(
        BrewPlanIngredientRow old,
        Guid newId,
        Guid newRevisionId,
        DateTimeOffset now,
        Guid? overrideBrewPlanId = null
    ) =>
        new()
        {
            Id = newId,
            UserId = old.UserId,
            BrewPlanId = overrideBrewPlanId ?? old.BrewPlanId,
            PlanRevisionId = newRevisionId,
            SourceRecipeVersionId = old.SourceRecipeVersionId,
            SourceIngredientId = old.SourceIngredientId,
            CanonicalIngredientId = old.CanonicalIngredientId,
            UnmappedPackageId = old.UnmappedPackageId,
            IngredientReferenceId = old.IngredientReferenceId,
            OriginalName = old.OriginalName,
            Amount = old.Amount,
            Unit = old.Unit,
            IngredientKind = old.IngredientKind,
            ManufacturerName = old.ManufacturerName,
            CountryOfOrigin = old.CountryOfOrigin,
            Form = old.Form,
            CropYear = old.CropYear,
            AlphaAcidPercent = old.AlphaAcidPercent,
            ColorEbc = old.ColorEbc,
            ExtractPercent = old.ExtractPercent,
            ExtractBasis = old.ExtractBasis,
            MoisturePercent = old.MoisturePercent,
            ConcentrationPercent = old.ConcentrationPercent,
            ConcentrationBasis = old.ConcentrationBasis,
            DensityGPerMl = old.DensityGPerMl,
            GrainState = old.GrainState,
            PropertyBasis = old.PropertyBasis,
            StockMode = old.StockMode,
            Position = old.Position,
            Stage = old.Stage,
            CreatedAt = now,
        };

    internal static List<BrewPlanEquipmentRow> CloneEquipment(
        IReadOnlyList<BrewPlanEquipmentRow> oldEquipment,
        Guid newRevisionId,
        DateTimeOffset now,
        Guid? overrideBrewPlanId = null
    ) =>
        oldEquipment
            .Select(old => new BrewPlanEquipmentRow
            {
                Id = Guid.NewGuid(),
                UserId = old.UserId,
                BrewPlanId = overrideBrewPlanId ?? old.BrewPlanId,
                PlanRevisionId = newRevisionId,
                EquipmentId = old.EquipmentId,
                PowerId = old.PowerId,
                Role = old.Role,
                NameSnapshot = old.NameSnapshot,
                CapacityMl = old.CapacityMl,
                WorkingMinMl = old.WorkingMinMl,
                WorkingMaxMl = old.WorkingMaxMl,
                FermentationMaxMl = old.FermentationMaxMl,
                Watts = old.Watts,
                HeatingCPerSecond = old.HeatingCPerSecond,
                BoilOffMlPerHour = old.BoilOffMlPerHour,
                CreatedAt = now,
            })
            .ToList();

    internal static (
        List<BrewPlanWaterRow> WaterRows,
        List<BrewPlanWaterAdditionRow> AdditionRows
    ) CloneWater(
        IReadOnlyList<BrewPlanWaterRow> oldWaterGroups,
        IReadOnlyList<BrewPlanWaterAdditionRow> oldWaterAdditions,
        IReadOnlyDictionary<Guid, Guid> oldToNewIngredientId,
        Guid newRevisionId,
        DateTimeOffset now,
        Guid? overrideBrewPlanId = null
    )
    {
        var waterRows = new List<BrewPlanWaterRow>(oldWaterGroups.Count);
        var oldToNewWaterGroup = new Dictionary<Guid, Guid>(oldWaterGroups.Count);

        foreach (var old in oldWaterGroups)
        {
            var newGroupId = Guid.NewGuid();
            oldToNewWaterGroup[old.Id] = newGroupId;
            waterRows.Add(
                new BrewPlanWaterRow
                {
                    Id = newGroupId,
                    UserId = old.UserId,
                    BrewPlanId = overrideBrewPlanId ?? old.BrewPlanId,
                    PlanRevisionId = newRevisionId,
                    Kind = old.Kind,
                    WaterProfileId = old.WaterProfileId,
                    SourceName = old.SourceName,
                    VolumeMl = old.VolumeMl,
                    SourceCaPpm = old.SourceCaPpm,
                    SourceMgPpm = old.SourceMgPpm,
                    SourceNaPpm = old.SourceNaPpm,
                    SourceClPpm = old.SourceClPpm,
                    SourceSo4Ppm = old.SourceSo4Ppm,
                    SourceHco3Ppm = old.SourceHco3Ppm,
                    SourcePh = old.SourcePh,
                    TargetCaMinPpm = old.TargetCaMinPpm,
                    TargetCaMaxPpm = old.TargetCaMaxPpm,
                    TargetMgMinPpm = old.TargetMgMinPpm,
                    TargetMgMaxPpm = old.TargetMgMaxPpm,
                    TargetNaMinPpm = old.TargetNaMinPpm,
                    TargetNaMaxPpm = old.TargetNaMaxPpm,
                    TargetClMinPpm = old.TargetClMinPpm,
                    TargetClMaxPpm = old.TargetClMaxPpm,
                    TargetSo4MinPpm = old.TargetSo4MinPpm,
                    TargetSo4MaxPpm = old.TargetSo4MaxPpm,
                    TargetHco3MinPpm = old.TargetHco3MinPpm,
                    TargetHco3MaxPpm = old.TargetHco3MaxPpm,
                    PredictedCaPpm = old.PredictedCaPpm,
                    PredictedMgPpm = old.PredictedMgPpm,
                    PredictedNaPpm = old.PredictedNaPpm,
                    PredictedClPpm = old.PredictedClPpm,
                    PredictedSo4Ppm = old.PredictedSo4Ppm,
                    PredictedHco3Ppm = old.PredictedHco3Ppm,
                    TreatmentState = old.TreatmentState,
                    CalculationMethod = old.CalculationMethod,
                    Notes = old.Notes,
                    CreatedAt = now,
                }
            );
        }

        var additionRows = new List<BrewPlanWaterAdditionRow>(oldWaterAdditions.Count);
        foreach (var oldAdd in oldWaterAdditions)
        {
            if (
                oldToNewWaterGroup.TryGetValue(oldAdd.WaterGroupId, out var newGroupId)
                && oldToNewIngredientId.TryGetValue(oldAdd.IngredientId, out var newIngId)
            )
            {
                additionRows.Add(
                    new BrewPlanWaterAdditionRow
                    {
                        Id = Guid.NewGuid(),
                        UserId = oldAdd.UserId,
                        BrewPlanId = overrideBrewPlanId ?? oldAdd.BrewPlanId,
                        PlanRevisionId = newRevisionId,
                        WaterGroupId = newGroupId,
                        IngredientId = newIngId,
                        CreatedAt = now,
                    }
                );
            }
        }

        return (waterRows, additionRows);
    }

    private long AdvanceRowVersion(BrewPlanRow row, long expectedConcurrencyVersion)
    {
        var nextVersion = checked(expectedConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(row);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(BrewPlanRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            row.ConcurrencyVersion = nextVersion;
        }

        return nextVersion;
    }

    internal static BrewPlanDetails BuildDetailsDto(
        BrewPlanRow plan,
        long concurrencyVersion,
        BrewPlanRevisionRow revision,
        BrewPlanBeerStyle? style,
        IReadOnlyList<BrewPlanIngredientRow> ingredients,
        IReadOnlyDictionary<Guid, CanonicalInfo> canonicalMap,
        IReadOnlyList<BrewPlanStepRow> steps,
        BrewPlanSessionReference? sessionReference = null
    ) =>
        new(
            new BrewPlanMetadata(
                plan.Id,
                plan.Name,
                plan.Status,
                plan.SourceRecipeVersionId,
                plan.SourceRecipeName,
                new BrewPlanSchedule(
                    plan.SchedulePrecision,
                    plan.ScheduledOn,
                    plan.ScheduledAt,
                    plan.ScheduleTimeZone
                ),
                plan.CurrentRevisionId,
                plan.FrozenRevisionId,
                plan.FrozenAt,
                plan.Notes,
                concurrencyVersion,
                plan.CurrentCalculationId,
                plan.CreatedAt,
                plan.UpdatedAt,
                plan.ArchivedAt
            ),
            new BrewPlanRevisionSummary(
                revision.Id,
                revision.RevisionNumber,
                revision.NameSnapshot,
                revision.SourceRecipeVersionId,
                revision.CreatedAt,
                revision.CalculationPolicyId,
                new BrewPlanTargets(
                    revision.TargetVolumeMl,
                    revision.TargetVolumeBasis,
                    revision.TargetOgBrix,
                    revision.TargetFgBrix,
                    revision.TargetAbvPercent,
                    revision.TargetIbu,
                    revision.TargetColorEbc,
                    revision.EfficiencyPercent,
                    revision.EfficiencyBasis
                ),
                style
            ),
            IsCurrent: plan.CurrentRevisionId == revision.Id,
            IsFrozen: plan.FrozenRevisionId == revision.Id,
            ingredients
                .OrderBy(i => i.Position)
                .ThenBy(i => i.Id)
                .Select(i =>
                {
                    CanonicalInfo? info = null;
                    if (i.CanonicalIngredientId.HasValue)
                    {
                        canonicalMap.TryGetValue(i.CanonicalIngredientId.Value, out info);
                    }

                    return MapIngredientDto(i, info);
                })
                .ToList(),
            steps
                .OrderBy(s => s.Position)
                .ThenBy(s => s.Id)
                .Select(s => new BrewPlanStep(
                    s.Id,
                    s.ParentStepId,
                    s.IngredientId,
                    s.SourceRecipeVersionId,
                    s.SourceStepId,
                    s.Kind,
                    s.Position,
                    s.Name,
                    s.Description,
                    s.DurationSeconds,
                    s.RelativeOffsetSeconds,
                    s.TemperatureMinC,
                    s.TemperatureMaxC,
                    s.PhMin,
                    s.PhMax,
                    s.ExpectedMeasurement
                ))
                .ToList(),
            SessionReference: sessionReference
        );

    internal static BrewPlanIngredient MapIngredientDto(
        BrewPlanIngredientRow row,
        CanonicalInfo? canonical
    ) =>
        new(
            row.Id,
            new IngredientIdentity(
                canonical?.Kind ?? row.IngredientKind,
                row.CanonicalIngredientId
            ),
            row.IngredientKind,
            canonical?.Name,
            row.SourceRecipeVersionId,
            row.SourceIngredientId,
            row.UnmappedPackageId,
            row.IngredientReferenceId,
            row.OriginalName,
            row.Amount,
            row.Unit,
            row.Position,
            row.Stage,
            row.PropertyBasis,
            row.StockMode,
            row.ManufacturerName,
            row.CountryOfOrigin,
            row.Form,
            row.CropYear,
            row.AlphaAcidPercent,
            row.ColorEbc,
            row.ExtractPercent,
            row.ExtractBasis,
            row.MoisturePercent,
            row.ConcentrationPercent,
            row.ConcentrationBasis,
            row.DensityGPerMl,
            row.GrainState
        );

    internal static IReadOnlyList<BrewPlanWaterGroup> BuildWaterGroupDtos(
        IReadOnlyList<BrewPlanWaterRow> waterRows,
        IReadOnlyList<BrewPlanWaterAdditionRow> additionRows,
        IReadOnlyList<BrewPlanIngredientRow> ingredientRows,
        IReadOnlyDictionary<Guid, CanonicalInfo> canonicalMap
    )
    {
        var ingMap = ingredientRows.ToDictionary(i => i.Id);
        var additionsByGroup = additionRows
            .GroupBy(a => a.WaterGroupId)
            .ToDictionary(g => g.Key, g => g.ToList());

        return waterRows
            .OrderBy(w => BrewPlanResourcesReadGuard.GetWaterKindOrder(w.Kind))
            .ThenBy(w => w.Id)
            .Select(w =>
            {
                additionsByGroup.TryGetValue(w.Id, out var adds);
                var addDtos = (adds ?? [])
                    .Select(a =>
                    {
                        var ing = ingMap[a.IngredientId];
                        CanonicalInfo? can = null;
                        if (ing.CanonicalIngredientId.HasValue)
                        {
                            canonicalMap.TryGetValue(ing.CanonicalIngredientId.Value, out can);
                        }

                        return new BrewPlanWaterAddition(
                            a.Id,
                            a.CreatedAt,
                            MapIngredientDto(ing, can)
                        );
                    })
                    .ToList();

                return new BrewPlanWaterGroup(
                    w.Id,
                    w.Kind,
                    w.WaterProfileId,
                    w.SourceName,
                    w.VolumeMl,
                    new BrewPlanWaterSource(
                        new BrewPlanWaterIons(
                            w.SourceCaPpm,
                            w.SourceMgPpm,
                            w.SourceNaPpm,
                            w.SourceClPpm,
                            w.SourceSo4Ppm,
                            w.SourceHco3Ppm
                        ),
                        w.SourcePh
                    ),
                    new BrewPlanWaterTarget(
                        new BrewPlanWaterIonRange(w.TargetCaMinPpm, w.TargetCaMaxPpm),
                        new BrewPlanWaterIonRange(w.TargetMgMinPpm, w.TargetMgMaxPpm),
                        new BrewPlanWaterIonRange(w.TargetNaMinPpm, w.TargetNaMaxPpm),
                        new BrewPlanWaterIonRange(w.TargetClMinPpm, w.TargetClMaxPpm),
                        new BrewPlanWaterIonRange(w.TargetSo4MinPpm, w.TargetSo4MaxPpm),
                        new BrewPlanWaterIonRange(w.TargetHco3MinPpm, w.TargetHco3MaxPpm)
                    ),
                    new BrewPlanWaterIons(
                        w.PredictedCaPpm,
                        w.PredictedMgPpm,
                        w.PredictedNaPpm,
                        w.PredictedClPpm,
                        w.PredictedSo4Ppm,
                        w.PredictedHco3Ppm
                    ),
                    w.TreatmentState,
                    w.CalculationMethod,
                    w.Notes,
                    w.CreatedAt,
                    addDtos
                );
            })
            .ToList();
    }

    private async Task<(bool Ok, T? Parsed)> LoadAndParseSingleAuditAsync<T>(
        Guid ownerId,
        Guid operationId,
        Guid? entityId,
        string action,
        InventoryOperationPersistence.AuditDocumentParser<T> parser,
        CancellationToken cancellationToken
    )
    {
        var query = this
            .unitOfWork.GetTable<DomainAuditRow>()
            .AsNoTracking()
            .Where(a =>
                a.UserId == ownerId
                && a.OperationId == operationId
                && a.EntityKind == auditEntityKind
                && a.Action == action
            );

        if (entityId.HasValue)
        {
            query = query.Where(a => a.EntityId == entityId.Value);
        }

        var auditDocs = await query.Select(a => a.Details).ToListAsync(cancellationToken);

        try
        {
            if (auditDocs.Count != 1 || !parser(auditDocs[0], out var parsed))
            {
                return (false, default);
            }

            return (true, parsed);
        }
        finally
        {
            foreach (var doc in auditDocs)
            {
                doc?.Dispose();
            }
        }
    }

    private Task<CommandError?> SaveWithExceptionMappingAsync(
        CancellationToken cancellationToken
    ) =>
        this.ExecuteWithExceptionMappingAsync(() =>
            this.unitOfWork.SaveChangesAsync(cancellationToken)
        );

    private Task<CommandError?> CommitWithExceptionMappingAsync(
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    ) => this.ExecuteWithExceptionMappingAsync(() => transaction.CommitAsync(cancellationToken));

    private async Task<CommandError?> ExecuteWithExceptionMappingAsync(Func<Task> action)
    {
        try
        {
            await action();
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion");
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: idempotencyUniqueConstraint
                    }
            )
        {
            return new CommandError(CommandFailureKind.Conflict, "IdempotencyKey");
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException
                    {
                        SqlState: PostgresErrorCodes.UniqueViolation,
                        ConstraintName: revisionUniqueConstraint
                    }
            )
        {
            return new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion");
        }
        catch (DbUpdateException exception)
            when (exception.GetBaseException()
                    is PostgresException { SqlState: PostgresErrorCodes.ForeignKeyViolation } pgEx
            )
        {
            var field = pgEx.ConstraintName switch
            {
                "fk_brew_plan_user_id_source_recipe_version_id" => "SourceRecipeVersionId",
                "fk_brew_plan_revision_beer_style_id" => "BeerStyleId",
                "fk_brew_plan_revision_calculation_policy_id" => "CalculationPolicyId",
                "fk_brew_plan_ingredient_canonical_ingredient_id" => "CanonicalIngredientId",
                "fk_brew_plan_ingredient_user_id_unmapped_package_id" => "UnmappedPackageId",
                "fk_brew_plan_ingredient_ingredient_reference_id" => "IngredientReferenceId",
                "fk_brew_plan_equipment_user_id_equipment_id" => "EquipmentId",
                "fk_brew_plan_equipment_user_id_equipment_id_power_id" => "PowerId",
                "fk_brew_plan_water_user_id_water_profile_id" => "WaterProfileId",
                _ => "BrewPlanId",
            };
            return new CommandError(CommandFailureKind.NotFound, field);
        }
    }

    private static void ValidateOwner(Guid ownerId)
    {
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }
    }

    internal sealed record CanonicalInfo(Guid Id, string Kind, string Name, bool IsActive);
}
