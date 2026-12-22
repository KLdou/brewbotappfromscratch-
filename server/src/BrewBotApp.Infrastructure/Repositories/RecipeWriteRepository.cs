using System.Text.Json;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Common.Models.Ingredients;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Application.Recipes;
using BrewBotApp.Application.Recipes.Models.Commands;
using BrewBotApp.Application.Recipes.Models.Results;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace BrewBotApp.Infrastructure.Repositories;

public sealed class RecipeWriteRepository : IRecipeWriteRepository
{
    private const string createOperationKind = "CreateRecipe";
    private const string revisionOperationKind = "CreateRecipeRevision";
    private const string updateMetadataOperationKind = "UpdateRecipeMetadata";
    private const string archiveOperationKind = "ArchiveRecipe";

    private const string auditEntityKind = "Recipe";
    private const string createAuditAction = "RecipeCreated";
    private const string revisionAuditAction = "RecipeRevisionCreated";
    private const string updateMetadataAuditAction = "RecipeMetadataUpdated";
    private const string archiveAuditAction = "RecipeArchived";

    private const string idempotencyUniqueConstraint = "uq_domain_operation_idempotency";
    private const string revisionUniqueConstraint = "uq_recipe_version_revision";
    private const string beerStyleFkConstraint = "fk_recipe_version_beer_style_id";
    private const string calcPolicyFkConstraint = "fk_recipe_version_calculation_policy_id";
    private const string canonicalFkConstraint = "fk_recipe_ingredient_canonical_ingredient_id";

    private readonly IUnitOfWork unitOfWork;
    private readonly BrewBotDbContext dbContext;
    private readonly TimeProvider timeProvider;

    public RecipeWriteRepository(
        IUnitOfWork unitOfWork,
        BrewBotDbContext dbContext,
        TimeProvider timeProvider
    )
    {
        this.unitOfWork = unitOfWork ?? throw new ArgumentNullException(nameof(unitOfWork));
        this.dbContext = dbContext ?? throw new ArgumentNullException(nameof(dbContext));
        this.timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    public async Task<CommandResult<CreateRecipeResult>> CreateRecipeAsync(
        Guid ownerId,
        PreparedCreateRecipe create,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(create);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            create.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            create.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                createOperationKind,
                create.RequestHash,
                1L
            );
            if (replayError is not null)
            {
                return CommandResult<CreateRecipeResult>.Failure(replayError);
            }

            var (ok, snapshot) = await this.LoadAndParseSingleAuditAsync<RecipeDetails>(
                ownerId,
                existingOperation.Id,
                entityId: null,
                createAuditAction,
                RecipeAuditSnapshots.TryParseRecipeDetailsAudit,
                cancellationToken
            );
            if (!ok || snapshot is null || snapshot.Recipe.ConcurrencyVersion != 1L)
            {
                return CommandResult<CreateRecipeResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<CreateRecipeResult>.Success(
                new CreateRecipeResult(
                    existingOperation.Id,
                    snapshot,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await RecipeWriteLocks.AcquireOwnerRecipeLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var userError = await this.VerifyActiveUserAsync(ownerId, cancellationToken);
        if (userError is not null)
        {
            return CommandResult<CreateRecipeResult>.Failure(userError);
        }

        var (style, styleError) = await this.ResolveBeerStyleAsync(
            create.BeerStyleId,
            requireActive: true,
            cancellationToken
        );
        if (styleError is not null)
        {
            return CommandResult<CreateRecipeResult>.Failure(styleError);
        }

        var policyError = await this.VerifyCalculationPolicyAsync(
            create.CalculationPolicyId,
            cancellationToken
        );
        if (policyError is not null)
        {
            return CommandResult<CreateRecipeResult>.Failure(policyError);
        }

        var (canonicalMap, canonicalError) = await this.ResolveAndValidateCanonicalIngredientsAsync(
            create.Ingredients,
            cancellationToken
        );
        if (canonicalError is not null)
        {
            return CommandResult<CreateRecipeResult>.Failure(canonicalError);
        }

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var operationId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var versionId = Guid.NewGuid();

        var operationRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            createOperationKind,
            create.IdempotencyKey,
            create.RequestHash,
            committedAt
        );
        this.unitOfWork.Add(operationRow);

        // Phase A: Insert RecipeRow in Proposed state (CurrentVersionId = null) because both
        // recipe <-> recipe_version FKs are NOT DEFERRABLE in PostgreSQL.
        var recipeRow = new RecipeRow
        {
            Id = recipeId,
            UserId = ownerId,
            Name = create.Name,
            State = "Proposed",
            Visibility = create.Visibility,
            CurrentVersionId = null,
            CopiedFromRecipeId = null,
            InternalNotes = create.InternalNotes,
            PublicNotes = create.PublicNotes,
            CreatedAt = committedAt,
            UpdatedAt = committedAt,
            ConcurrencyVersion = 1L,
            ArchivedAt = null,
        };
        this.unitOfWork.Add(recipeRow);

        var phaseAError = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (phaseAError is not null)
        {
            return CommandResult<CreateRecipeResult>.Failure(phaseAError);
        }

        // Phase B: Insert RecipeVersionRow + RecipeIngredientRows + depth-ordered RecipeStepRows.
        using var sourceRawDoc = ParseOptionalJsonDocument(create.Source.SourceRawJson);
        var versionRow = BuildVersionRow(
            versionId,
            ownerId,
            recipeId,
            revisionNumber: 1,
            parentVersionId: null,
            nameSnapshot: create.Name,
            beerStyleId: create.BeerStyleId,
            targets: create.Targets,
            calculationPolicyId: create.CalculationPolicyId,
            source: create.Source,
            sourceRawDoc: sourceRawDoc,
            proposalOperationId: operationId,
            committedAt: committedAt
        );
        this.unitOfWork.Add(versionRow);

        var (ingredientRows, ingredientResults) = BuildIngredientRowsAndResults(
            ownerId,
            versionId,
            create.Ingredients,
            canonicalMap,
            committedAt
        );
        foreach (var ingRow in ingredientRows)
        {
            this.unitOfWork.Add(ingRow);
        }

        var (stepBatchesByDepth, stepResults) = BuildStepRowsAndResults(
            ownerId,
            versionId,
            create.Steps,
            ingredientRows,
            committedAt
        );

        if (stepBatchesByDepth.TryGetValue(0, out var rootSteps))
        {
            foreach (var stepRow in rootSteps)
            {
                this.unitOfWork.Add(stepRow);
            }
        }

        var phaseBError = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (phaseBError is not null)
        {
            return CommandResult<CreateRecipeResult>.Failure(phaseBError);
        }

        if (stepBatchesByDepth.Count > 0)
        {
            var maxDepth = stepBatchesByDepth.Keys.Max();
            for (var depth = 1; depth <= maxDepth; depth++)
            {
                if (!stepBatchesByDepth.TryGetValue(depth, out var depthBatch))
                {
                    continue;
                }

                foreach (var stepRow in depthBatch)
                {
                    this.unitOfWork.Add(stepRow);
                }

                var depthError = await this.SaveWithExceptionMappingAsync(cancellationToken);
                if (depthError is not null)
                {
                    return CommandResult<CreateRecipeResult>.Failure(depthError);
                }
            }
        }

        // Phase C: Transition RecipeRow to Saved and point CurrentVersionId, keeping ConcurrencyVersion == 1L.
        recipeRow.State = "Saved";
        recipeRow.CurrentVersionId = versionId;
        recipeRow.UpdatedAt = committedAt;

        var details = AssembleDetails(
            recipeRow,
            concurrencyVersion: 1L,
            versionRow,
            style,
            ingredientResults,
            stepResults
        );

        using var auditDoc = RecipeAuditSnapshots.CreateRecipeDetailsAudit(details);
        this.unitOfWork.Add(
            CreateAuditRow(ownerId, operationId, recipeId, createAuditAction, auditDoc, committedAt)
        );

        CommandError? commitError;
        using (this.dbContext.SuppressConcurrencyVersionAdvance())
        {
            commitError = await this.CommitWithExceptionMappingAsync(
                transaction,
                cancellationToken
            );
        }

        if (commitError is not null)
        {
            return CommandResult<CreateRecipeResult>.Failure(commitError);
        }

        return CommandResult<CreateRecipeResult>.Success(
            new CreateRecipeResult(operationId, details, committedAt, WasReplayed: false)
        );
    }

    public async Task<CommandResult<CreateRecipeRevisionResult>> CreateRecipeRevisionAsync(
        Guid ownerId,
        PreparedCreateRecipeRevision revision,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(revision);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            revision.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            revision.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                revisionOperationKind,
                revision.RequestHash,
                revision.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<CreateRecipeRevisionResult>.Failure(replayError);
            }

            var expectedNextVersion = checked(revision.ExpectedConcurrencyVersion + 1L);
            var (ok, snapshot) = await this.LoadAndParseSingleAuditAsync<RecipeDetails>(
                ownerId,
                existingOperation.Id,
                revision.RecipeId,
                revisionAuditAction,
                RecipeAuditSnapshots.TryParseRecipeDetailsAudit,
                cancellationToken
            );
            if (
                !ok
                || snapshot is null
                || snapshot.Recipe.RecipeId != revision.RecipeId
                || snapshot.Recipe.ConcurrencyVersion != expectedNextVersion
            )
            {
                return CommandResult<CreateRecipeRevisionResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<CreateRecipeRevisionResult>.Success(
                new CreateRecipeRevisionResult(
                    existingOperation.Id,
                    snapshot,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await RecipeWriteLocks.AcquireOwnerRecipeLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var userError = await this.VerifyActiveUserAsync(ownerId, cancellationToken);
        if (userError is not null)
        {
            return CommandResult<CreateRecipeRevisionResult>.Failure(userError);
        }

        var (recipeRow, loadError) = await this.LoadOwnedActiveSavedRecipeAsync(
            ownerId,
            revision.RecipeId,
            revision.ExpectedConcurrencyVersion,
            cancellationToken
        );
        if (loadError is not null)
        {
            return CommandResult<CreateRecipeRevisionResult>.Failure(loadError);
        }

        var currentVersion = await this
            .unitOfWork.GetTable<RecipeVersionRow>()
            .AsNoTracking()
            .Where(v =>
                v.UserId == ownerId
                && v.RecipeId == recipeRow!.Id
                && v.Id == recipeRow.CurrentVersionId!.Value
            )
            .Select(v => new
            {
                v.AcceptedAt,
                v.BeerStyleId,
                v.CalculationPolicyId,
                v.SourceKind,
                v.SourceUrl,
                v.SourceName,
                v.SourceAuthor,
                v.SourceFormat,
                SourceRaw = revision.Source.IsSpecified ? null : v.SourceRaw,
            })
            .FirstOrDefaultAsync(cancellationToken);

        using var inheritedRawDoc = currentVersion?.SourceRaw;

        if (currentVersion is null || !currentVersion.AcceptedAt.HasValue)
        {
            return CommandResult<CreateRecipeRevisionResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "CurrentVersionId")
            );
        }

        var resolvedBeerStyleId = revision.BeerStyleId.IsSpecified
            ? revision.BeerStyleId.Value
            : currentVersion.BeerStyleId;

        var (style, styleError) = await this.ResolveBeerStyleAsync(
            resolvedBeerStyleId,
            requireActive: revision.BeerStyleId.IsSpecified,
            cancellationToken
        );
        if (styleError is not null)
        {
            return CommandResult<CreateRecipeRevisionResult>.Failure(styleError);
        }

        var resolvedPolicyId = revision.CalculationPolicyId.IsSpecified
            ? revision.CalculationPolicyId.Value
            : currentVersion.CalculationPolicyId;

        if (revision.CalculationPolicyId.IsSpecified)
        {
            var policyError = await this.VerifyCalculationPolicyAsync(
                resolvedPolicyId,
                cancellationToken
            );
            if (policyError is not null)
            {
                return CommandResult<CreateRecipeRevisionResult>.Failure(policyError);
            }
        }

        var (canonicalMap, canonicalError) = await this.ResolveAndValidateCanonicalIngredientsAsync(
            revision.Ingredients,
            cancellationToken
        );
        if (canonicalError is not null)
        {
            return CommandResult<CreateRecipeRevisionResult>.Failure(canonicalError);
        }

        var maxRevision = await this
            .unitOfWork.GetTable<RecipeVersionRow>()
            .AsNoTracking()
            .Where(v => v.UserId == ownerId && v.RecipeId == recipeRow!.Id)
            .Select(v => (int?)v.RevisionNumber)
            .MaxAsync(cancellationToken);

        var nextRevisionNumber = checked((maxRevision ?? 0) + 1);
        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var operationId = Guid.NewGuid();
        var newVersionId = Guid.NewGuid();

        PreparedRecipeSource effectiveSource;
        string? rawJsonForNewVersion;
        if (revision.Source.IsSpecified)
        {
            effectiveSource = revision.Source.Value!;
            rawJsonForNewVersion = effectiveSource.SourceRawJson;
        }
        else
        {
            var inheritedRawText = inheritedRawDoc?.RootElement.GetRawText();
            effectiveSource = new PreparedRecipeSource(
                currentVersion.SourceKind,
                currentVersion.SourceUrl,
                currentVersion.SourceName,
                currentVersion.SourceAuthor,
                currentVersion.SourceFormat,
                inheritedRawText
            );
            rawJsonForNewVersion = inheritedRawText;
        }

        using var sourceRawDoc = ParseOptionalJsonDocument(rawJsonForNewVersion);

        var operationRow = InventoryOperationPersistence.CreateOperationRow(
            operationId,
            ownerId,
            revisionOperationKind,
            revision.IdempotencyKey,
            revision.RequestHash,
            committedAt
        );
        this.unitOfWork.Add(operationRow);

        var nameSnapshot = revision.NameSnapshot ?? recipeRow!.Name;
        var versionRow = BuildVersionRow(
            newVersionId,
            ownerId,
            recipeRow!.Id,
            revisionNumber: nextRevisionNumber,
            parentVersionId: recipeRow.CurrentVersionId!.Value,
            nameSnapshot: nameSnapshot,
            beerStyleId: resolvedBeerStyleId,
            targets: revision.Targets,
            calculationPolicyId: resolvedPolicyId,
            source: effectiveSource,
            sourceRawDoc: sourceRawDoc,
            proposalOperationId: operationId,
            committedAt: committedAt
        );
        this.unitOfWork.Add(versionRow);

        var (ingredientRows, ingredientResults) = BuildIngredientRowsAndResults(
            ownerId,
            newVersionId,
            revision.Ingredients,
            canonicalMap,
            committedAt
        );
        foreach (var ingRow in ingredientRows)
        {
            this.unitOfWork.Add(ingRow);
        }

        var (stepBatchesByDepth, stepResults) = BuildStepRowsAndResults(
            ownerId,
            newVersionId,
            revision.Steps,
            ingredientRows,
            committedAt
        );

        if (stepBatchesByDepth.TryGetValue(0, out var rootSteps))
        {
            foreach (var stepRow in rootSteps)
            {
                this.unitOfWork.Add(stepRow);
            }
        }

        var versionInsertError = await this.SaveWithExceptionMappingAsync(cancellationToken);
        if (versionInsertError is not null)
        {
            return CommandResult<CreateRecipeRevisionResult>.Failure(versionInsertError);
        }

        if (stepBatchesByDepth.Count > 0)
        {
            var maxDepth = stepBatchesByDepth.Keys.Max();
            for (var depth = 1; depth <= maxDepth; depth++)
            {
                if (!stepBatchesByDepth.TryGetValue(depth, out var depthBatch))
                {
                    continue;
                }

                foreach (var stepRow in depthBatch)
                {
                    this.unitOfWork.Add(stepRow);
                }

                var depthError = await this.SaveWithExceptionMappingAsync(cancellationToken);
                if (depthError is not null)
                {
                    return CommandResult<CreateRecipeRevisionResult>.Failure(depthError);
                }
            }
        }

        recipeRow.CurrentVersionId = newVersionId;
        recipeRow.UpdatedAt = committedAt;
        var nextVersion = this.AdvanceRowVersion(recipeRow, revision.ExpectedConcurrencyVersion);

        var details = AssembleDetails(
            recipeRow,
            nextVersion,
            versionRow,
            style,
            ingredientResults,
            stepResults
        );

        using var auditDoc = RecipeAuditSnapshots.CreateRecipeDetailsAudit(details);
        this.unitOfWork.Add(
            CreateAuditRow(
                ownerId,
                operationId,
                recipeRow.Id,
                revisionAuditAction,
                auditDoc,
                committedAt
            )
        );

        var commitError = await this.CommitWithExceptionMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<CreateRecipeRevisionResult>.Failure(commitError);
        }

        return CommandResult<CreateRecipeRevisionResult>.Success(
            new CreateRecipeRevisionResult(operationId, details, committedAt, WasReplayed: false)
        );
    }

    public async Task<CommandResult<UpdateRecipeMetadataResult>> UpdateRecipeMetadataAsync(
        Guid ownerId,
        PreparedUpdateRecipeMetadata update,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(update);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            update.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            update.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                updateMetadataOperationKind,
                update.RequestHash,
                update.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<UpdateRecipeMetadataResult>.Failure(replayError);
            }

            var expectedNextVersion = checked(update.ExpectedConcurrencyVersion + 1L);
            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<RecipeAuditSnapshots.UpdateRecipeMetadataAuditPayload>(
                    ownerId,
                    existingOperation.Id,
                    update.RecipeId,
                    updateMetadataAuditAction,
                    RecipeAuditSnapshots.TryParseUpdateMetadataAudit,
                    cancellationToken
                );
            if (
                !ok
                || payload is null
                || payload.Recipe.Recipe.RecipeId != update.RecipeId
                || payload.Recipe.Recipe.ConcurrencyVersion != expectedNextVersion
            )
            {
                return CommandResult<UpdateRecipeMetadataResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<UpdateRecipeMetadataResult>.Success(
                new UpdateRecipeMetadataResult(
                    existingOperation.Id,
                    payload.Recipe,
                    payload.CreatedNewRevision,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await RecipeWriteLocks.AcquireOwnerRecipeLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var userError = await this.VerifyActiveUserAsync(ownerId, cancellationToken);
        if (userError is not null)
        {
            return CommandResult<UpdateRecipeMetadataResult>.Failure(userError);
        }

        var (recipeRow, loadError) = await this.LoadOwnedActiveSavedRecipeAsync(
            ownerId,
            update.RecipeId,
            update.ExpectedConcurrencyVersion,
            cancellationToken
        );
        if (loadError is not null)
        {
            return CommandResult<UpdateRecipeMetadataResult>.Failure(loadError);
        }

        var requiresNewRevision = update.BeerStyleId.IsSpecified || update.Source.IsSpecified;

        var currentVersionData = await this
            .unitOfWork.GetTable<RecipeVersionRow>()
            .AsNoTracking()
            .Where(v =>
                v.UserId == ownerId
                && v.RecipeId == recipeRow!.Id
                && v.Id == recipeRow.CurrentVersionId!.Value
            )
            .Select(v => new
            {
                v.Id,
                v.RecipeId,
                v.RevisionNumber,
                v.NameSnapshot,
                v.ParentVersionId,
                v.CreatedAt,
                v.AcceptedAt,
                v.BeerStyleId,
                v.TargetVolumeMl,
                v.TargetVolumeBasis,
                v.TargetOgBrix,
                v.TargetFgBrix,
                v.TargetAbvPercent,
                v.TargetIbu,
                v.TargetColorEbc,
                v.EfficiencyPercent,
                v.EfficiencyBasis,
                v.CalculationPolicyId,
                v.SourceKind,
                v.SourceUrl,
                v.SourceName,
                v.SourceAuthor,
                v.SourceFormat,
                SourceRaw = requiresNewRevision && !update.Source.IsSpecified ? v.SourceRaw : null,
            })
            .FirstOrDefaultAsync(cancellationToken);

        using var inheritedRawDoc = currentVersionData?.SourceRaw;

        if (currentVersionData is null || !currentVersionData.AcceptedAt.HasValue)
        {
            return CommandResult<UpdateRecipeMetadataResult>.Failure(
                new CommandError(CommandFailureKind.InvalidData, "CurrentVersionId")
            );
        }

        var effectiveBeerStyleId = update.BeerStyleId.IsSpecified
            ? update.BeerStyleId.Value
            : currentVersionData.BeerStyleId;

        var (style, styleError) = await this.ResolveBeerStyleAsync(
            effectiveBeerStyleId,
            requireActive: update.BeerStyleId.IsSpecified,
            cancellationToken
        );
        if (styleError is not null)
        {
            return CommandResult<UpdateRecipeMetadataResult>.Failure(styleError);
        }

        var existingIngredients = await this
            .unitOfWork.GetTable<RecipeIngredientRow>()
            .AsNoTracking()
            .Where(i => i.UserId == ownerId && i.RecipeVersionId == currentVersionData.Id)
            .OrderBy(i => i.Position)
            .ThenBy(i => i.Id)
            .Select(i => new
            {
                i.Id,
                i.CanonicalIngredientId,
                CanonicalKind = i.CanonicalIngredient != null ? i.CanonicalIngredient.Kind : null,
                CanonicalName = i.CanonicalIngredient != null ? i.CanonicalIngredient.Name : null,
                i.OriginalName,
                i.Amount,
                i.Unit,
                i.IngredientKind,
                i.ManufacturerName,
                i.CountryOfOrigin,
                i.Form,
                i.CropYear,
                i.AlphaAcidPercent,
                i.ColorEbc,
                i.ExtractPercent,
                i.ExtractBasis,
                i.MoisturePercent,
                i.ConcentrationPercent,
                i.ConcentrationBasis,
                i.DensityGPerMl,
                i.GrainState,
                i.Position,
                i.Stage,
                i.Notes,
            })
            .ToListAsync(cancellationToken);

        var existingSteps = await this
            .unitOfWork.GetTable<RecipeStepRow>()
            .AsNoTracking()
            .Where(s => s.UserId == ownerId && s.RecipeVersionId == currentVersionData.Id)
            .OrderBy(s => s.ParentStepId.HasValue)
            .ThenBy(s => s.ParentStepId)
            .ThenBy(s => s.Position)
            .ThenBy(s => s.Id)
            .Select(s => new
            {
                s.Id,
                s.ParentStepId,
                s.IngredientId,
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
                s.ExpectedMeasurement,
            })
            .ToListAsync(cancellationToken);

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var operationId = Guid.NewGuid();
        this.unitOfWork.Add(
            InventoryOperationPersistence.CreateOperationRow(
                operationId,
                ownerId,
                updateMetadataOperationKind,
                update.IdempotencyKey,
                update.RequestHash,
                committedAt
            )
        );

        RecipeDetails details;
        using var newRevisionSourceRawDoc = requiresNewRevision
            ? ParseOptionalJsonDocument(
                update.Source.IsSpecified
                    ? update.Source.Value!.SourceRawJson
                    : inheritedRawDoc?.RootElement.GetRawText()
            )
            : null;

        if (!requiresNewRevision)
        {
            ApplyRootMetadataPatches(recipeRow!, update);
            recipeRow!.UpdatedAt = committedAt;
            var nextVersion = this.AdvanceRowVersion(recipeRow, update.ExpectedConcurrencyVersion);

            var versionSummary = new RecipeVersionSummary(
                currentVersionData.Id,
                currentVersionData.RecipeId,
                currentVersionData.RevisionNumber,
                currentVersionData.NameSnapshot,
                currentVersionData.ParentVersionId,
                currentVersionData.CreatedAt,
                currentVersionData.AcceptedAt.Value,
                style,
                new RecipeTargets(
                    currentVersionData.TargetVolumeMl,
                    currentVersionData.TargetVolumeBasis,
                    currentVersionData.TargetOgBrix,
                    currentVersionData.TargetFgBrix,
                    currentVersionData.TargetAbvPercent,
                    currentVersionData.TargetIbu,
                    currentVersionData.TargetColorEbc,
                    currentVersionData.EfficiencyPercent,
                    currentVersionData.EfficiencyBasis
                ),
                currentVersionData.CalculationPolicyId
            );

            var sourceResult = new RecipeSource(
                currentVersionData.SourceKind,
                currentVersionData.SourceUrl,
                currentVersionData.SourceName,
                currentVersionData.SourceAuthor,
                currentVersionData.SourceFormat
            );

            var ingredientResults = existingIngredients
                .Select(x => new RecipeIngredient(
                    x.Id,
                    new IngredientIdentity(
                        x.CanonicalIngredientId.HasValue ? x.CanonicalKind : x.IngredientKind,
                        x.CanonicalIngredientId
                    ),
                    x.IngredientKind,
                    x.CanonicalName,
                    x.OriginalName,
                    x.Amount,
                    x.Unit,
                    x.Position,
                    x.Stage,
                    x.Notes,
                    x.ManufacturerName,
                    x.CountryOfOrigin,
                    x.Form,
                    x.CropYear,
                    x.AlphaAcidPercent,
                    x.ColorEbc,
                    x.ExtractPercent,
                    x.MoisturePercent,
                    x.ConcentrationPercent,
                    x.DensityGPerMl,
                    x.ExtractBasis,
                    x.ConcentrationBasis,
                    x.GrainState
                ))
                .ToList();

            var stepResults = existingSteps
                .Select(s => new RecipeStep(
                    s.Id,
                    s.ParentStepId,
                    s.IngredientId,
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
                .ToList();

            details = new RecipeDetails(
                new RecipeMetadata(
                    recipeRow.Id,
                    recipeRow.Name,
                    recipeRow.Visibility,
                    recipeRow.CreatedAt,
                    recipeRow.UpdatedAt,
                    recipeRow.ArchivedAt,
                    recipeRow.InternalNotes,
                    recipeRow.PublicNotes,
                    recipeRow.CopiedFromRecipeId,
                    nextVersion
                ),
                currentVersionData.Id,
                IsCurrent: true,
                versionSummary,
                sourceResult,
                ingredientResults,
                stepResults
            );
        }
        else
        {
            var maxRevision = await this
                .unitOfWork.GetTable<RecipeVersionRow>()
                .AsNoTracking()
                .Where(v => v.UserId == ownerId && v.RecipeId == recipeRow!.Id)
                .Select(v => (int?)v.RevisionNumber)
                .MaxAsync(cancellationToken);

            var nextRevisionNumber = checked((maxRevision ?? 0) + 1);
            var newVersionId = Guid.NewGuid();

            PreparedRecipeSource effectiveSource;
            if (update.Source.IsSpecified)
            {
                effectiveSource = update.Source.Value!;
            }
            else
            {
                var inheritedRawText = inheritedRawDoc?.RootElement.GetRawText();
                effectiveSource = new PreparedRecipeSource(
                    currentVersionData.SourceKind,
                    currentVersionData.SourceUrl,
                    currentVersionData.SourceName,
                    currentVersionData.SourceAuthor,
                    currentVersionData.SourceFormat,
                    inheritedRawText
                );
            }

            var targets = new PreparedRecipeTargets(
                currentVersionData.TargetVolumeMl,
                currentVersionData.TargetVolumeBasis,
                currentVersionData.TargetOgBrix,
                currentVersionData.TargetFgBrix,
                currentVersionData.TargetAbvPercent,
                currentVersionData.TargetIbu,
                currentVersionData.TargetColorEbc,
                currentVersionData.EfficiencyPercent,
                currentVersionData.EfficiencyBasis
            );

            var effectiveName = update.Name.IsSpecified ? update.Name.Value! : recipeRow!.Name;
            var newVersionRow = BuildVersionRow(
                newVersionId,
                ownerId,
                recipeRow!.Id,
                nextRevisionNumber,
                currentVersionData.Id,
                effectiveName,
                effectiveBeerStyleId,
                targets,
                currentVersionData.CalculationPolicyId,
                effectiveSource,
                newRevisionSourceRawDoc,
                operationId,
                committedAt
            );
            this.unitOfWork.Add(newVersionRow);

            var ingredientIdMap = new Dictionary<Guid, Guid>(existingIngredients.Count);
            var clonedIngredientResults = new List<RecipeIngredient>(existingIngredients.Count);
            foreach (var oldIng in existingIngredients)
            {
                var newIngId = Guid.NewGuid();
                ingredientIdMap[oldIng.Id] = newIngId;

                this.unitOfWork.Add(
                    new RecipeIngredientRow
                    {
                        Id = newIngId,
                        UserId = ownerId,
                        RecipeVersionId = newVersionId,
                        CanonicalIngredientId = oldIng.CanonicalIngredientId,
                        OriginalName = oldIng.OriginalName,
                        Amount = oldIng.Amount,
                        Unit = oldIng.Unit,
                        IngredientKind = oldIng.IngredientKind,
                        ManufacturerName = oldIng.ManufacturerName,
                        CountryOfOrigin = oldIng.CountryOfOrigin,
                        Form = oldIng.Form,
                        CropYear = oldIng.CropYear,
                        AlphaAcidPercent = oldIng.AlphaAcidPercent,
                        ColorEbc = oldIng.ColorEbc,
                        ExtractPercent = oldIng.ExtractPercent,
                        ExtractBasis = oldIng.ExtractBasis,
                        MoisturePercent = oldIng.MoisturePercent,
                        ConcentrationPercent = oldIng.ConcentrationPercent,
                        ConcentrationBasis = oldIng.ConcentrationBasis,
                        DensityGPerMl = oldIng.DensityGPerMl,
                        GrainState = oldIng.GrainState,
                        Position = oldIng.Position,
                        Stage = oldIng.Stage,
                        Notes = oldIng.Notes,
                        CreatedAt = committedAt,
                    }
                );

                clonedIngredientResults.Add(
                    new RecipeIngredient(
                        newIngId,
                        new IngredientIdentity(
                            oldIng.CanonicalIngredientId.HasValue
                                ? oldIng.CanonicalKind
                                : oldIng.IngredientKind,
                            oldIng.CanonicalIngredientId
                        ),
                        oldIng.IngredientKind,
                        oldIng.CanonicalName,
                        oldIng.OriginalName,
                        oldIng.Amount,
                        oldIng.Unit,
                        oldIng.Position,
                        oldIng.Stage,
                        oldIng.Notes,
                        oldIng.ManufacturerName,
                        oldIng.CountryOfOrigin,
                        oldIng.Form,
                        oldIng.CropYear,
                        oldIng.AlphaAcidPercent,
                        oldIng.ColorEbc,
                        oldIng.ExtractPercent,
                        oldIng.MoisturePercent,
                        oldIng.ConcentrationPercent,
                        oldIng.DensityGPerMl,
                        oldIng.ExtractBasis,
                        oldIng.ConcentrationBasis,
                        oldIng.GrainState
                    )
                );
            }

            clonedIngredientResults.Sort(
                (a, b) =>
                {
                    var cmp = a.Position.CompareTo(b.Position);
                    return cmp != 0 ? cmp : a.IngredientId.CompareTo(b.IngredientId);
                }
            );

            var stepIdMap = new Dictionary<Guid, Guid>(existingSteps.Count);
            var oldParentMap = new Dictionary<Guid, Guid?>(existingSteps.Count);
            foreach (var oldStep in existingSteps)
            {
                stepIdMap[oldStep.Id] = Guid.NewGuid();
                oldParentMap[oldStep.Id] = oldStep.ParentStepId;
            }

            var clonedStepBatches = new Dictionary<int, List<RecipeStepRow>>();
            var clonedStepResults = new List<RecipeStep>(existingSteps.Count);
            foreach (var oldStep in existingSteps)
            {
                var depth = ComputeExistingStepDepth(oldStep.Id, oldParentMap);
                var newStepId = stepIdMap[oldStep.Id];
                var newParentId =
                    oldStep.ParentStepId.HasValue
                    && stepIdMap.TryGetValue(oldStep.ParentStepId.Value, out var mappedParent)
                        ? mappedParent
                        : (Guid?)null;
                var newIngId =
                    oldStep.IngredientId.HasValue
                    && ingredientIdMap.TryGetValue(oldStep.IngredientId.Value, out var mappedIng)
                        ? mappedIng
                        : (Guid?)null;

                var clonedStepRow = new RecipeStepRow
                {
                    Id = newStepId,
                    UserId = ownerId,
                    RecipeVersionId = newVersionId,
                    ParentStepId = newParentId,
                    IngredientId = newIngId,
                    Kind = oldStep.Kind,
                    Position = oldStep.Position,
                    Name = oldStep.Name,
                    Description = oldStep.Description,
                    DurationSeconds = oldStep.DurationSeconds,
                    RelativeOffsetSeconds = oldStep.RelativeOffsetSeconds,
                    TemperatureMinC = oldStep.TemperatureMinC,
                    TemperatureMaxC = oldStep.TemperatureMaxC,
                    PhMin = oldStep.PhMin,
                    PhMax = oldStep.PhMax,
                    ExpectedMeasurement = oldStep.ExpectedMeasurement,
                    CreatedAt = committedAt,
                };

                if (!clonedStepBatches.TryGetValue(depth, out var batch))
                {
                    batch = [];
                    clonedStepBatches[depth] = batch;
                }

                batch.Add(clonedStepRow);

                clonedStepResults.Add(
                    new RecipeStep(
                        newStepId,
                        newParentId,
                        newIngId,
                        oldStep.Kind,
                        oldStep.Position,
                        oldStep.Name,
                        oldStep.Description,
                        oldStep.DurationSeconds,
                        oldStep.RelativeOffsetSeconds,
                        oldStep.TemperatureMinC,
                        oldStep.TemperatureMaxC,
                        oldStep.PhMin,
                        oldStep.PhMax,
                        oldStep.ExpectedMeasurement
                    )
                );
            }

            clonedStepResults.Sort(CompareRecipeSteps);

            if (clonedStepBatches.TryGetValue(0, out var depthZeroSteps))
            {
                foreach (var s in depthZeroSteps)
                {
                    this.unitOfWork.Add(s);
                }
            }

            var cloneInsertError = await this.SaveWithExceptionMappingAsync(cancellationToken);
            if (cloneInsertError is not null)
            {
                return CommandResult<UpdateRecipeMetadataResult>.Failure(cloneInsertError);
            }

            if (clonedStepBatches.Count > 0)
            {
                var maxDepth = clonedStepBatches.Keys.Max();
                for (var depth = 1; depth <= maxDepth; depth++)
                {
                    if (!clonedStepBatches.TryGetValue(depth, out var depthBatch))
                    {
                        continue;
                    }

                    foreach (var s in depthBatch)
                    {
                        this.unitOfWork.Add(s);
                    }

                    var depthError = await this.SaveWithExceptionMappingAsync(cancellationToken);
                    if (depthError is not null)
                    {
                        return CommandResult<UpdateRecipeMetadataResult>.Failure(depthError);
                    }
                }
            }

            ApplyRootMetadataPatches(recipeRow, update);
            recipeRow.CurrentVersionId = newVersionId;
            recipeRow.UpdatedAt = committedAt;
            var nextVersion = this.AdvanceRowVersion(recipeRow, update.ExpectedConcurrencyVersion);

            details = AssembleDetails(
                recipeRow,
                nextVersion,
                newVersionRow,
                style,
                clonedIngredientResults,
                clonedStepResults
            );
        }

        using var auditDoc = RecipeAuditSnapshots.CreateUpdateMetadataAudit(
            details,
            requiresNewRevision
        );
        this.unitOfWork.Add(
            CreateAuditRow(
                ownerId,
                operationId,
                recipeRow.Id,
                updateMetadataAuditAction,
                auditDoc,
                committedAt
            )
        );

        var commitError = await this.CommitWithExceptionMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<UpdateRecipeMetadataResult>.Failure(commitError);
        }

        return CommandResult<UpdateRecipeMetadataResult>.Success(
            new UpdateRecipeMetadataResult(
                operationId,
                details,
                requiresNewRevision,
                committedAt,
                WasReplayed: false
            )
        );
    }

    public async Task<CommandResult<ArchiveRecipeResult>> ArchiveRecipeAsync(
        Guid ownerId,
        PreparedArchiveRecipe archive,
        CancellationToken cancellationToken = default
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (ownerId == Guid.Empty)
        {
            throw new ArgumentException("Owner id must not be empty.", nameof(ownerId));
        }

        ArgumentNullException.ThrowIfNull(archive);

        await using var transaction = await this.unitOfWork.BeginTransactionAsync(
            cancellationToken
        );

        await InventoryWriteLocks.AcquireIdempotencyLockAsync(
            this.dbContext,
            ownerId,
            archive.IdempotencyKey,
            cancellationToken
        );

        var existingOperation = await InventoryOperationPersistence.LookupExistingOperationAsync(
            this.unitOfWork,
            ownerId,
            archive.IdempotencyKey,
            cancellationToken
        );
        if (existingOperation is not null)
        {
            var replayError = InventoryOperationPersistence.ValidateReplayHeader(
                existingOperation,
                archiveOperationKind,
                archive.RequestHash,
                archive.ExpectedConcurrencyVersion
            );
            if (replayError is not null)
            {
                return CommandResult<ArchiveRecipeResult>.Failure(replayError);
            }

            var expectedNextVersion = checked(archive.ExpectedConcurrencyVersion + 1L);
            var (ok, payload) =
                await this.LoadAndParseSingleAuditAsync<RecipeAuditSnapshots.ArchiveRecipeAuditPayload>(
                    ownerId,
                    existingOperation.Id,
                    archive.RecipeId,
                    archiveAuditAction,
                    RecipeAuditSnapshots.TryParseArchiveAudit,
                    cancellationToken
                );
            if (
                !ok
                || payload is null
                || payload.RecipeId != archive.RecipeId
                || payload.ConcurrencyVersion != expectedNextVersion
            )
            {
                return CommandResult<ArchiveRecipeResult>.Failure(
                    new CommandError(CommandFailureKind.InvalidData, "IdempotencyKey")
                );
            }

            await transaction.RollbackCleanAsync(cancellationToken);
            return CommandResult<ArchiveRecipeResult>.Success(
                new ArchiveRecipeResult(
                    existingOperation.Id,
                    payload.RecipeId,
                    payload.Name,
                    payload.ArchivedAt,
                    payload.ConcurrencyVersion,
                    payload.LinkedBrewPlanCount,
                    existingOperation.CommittedAt!.Value,
                    WasReplayed: true
                )
            );
        }

        await RecipeWriteLocks.AcquireOwnerRecipeLockAsync(
            this.dbContext,
            ownerId,
            cancellationToken
        );

        var userError = await this.VerifyActiveUserAsync(ownerId, cancellationToken);
        if (userError is not null)
        {
            return CommandResult<ArchiveRecipeResult>.Failure(userError);
        }

        var (recipeRow, loadError) = await this.LoadOwnedActiveSavedRecipeAsync(
            ownerId,
            archive.RecipeId,
            archive.ExpectedConcurrencyVersion,
            cancellationToken
        );
        if (loadError is not null)
        {
            return CommandResult<ArchiveRecipeResult>.Failure(loadError);
        }

        var linkedPlanCount = await this
            .unitOfWork.GetTable<BrewPlanRow>()
            .AsNoTracking()
            .Where(p => p.UserId == ownerId && p.RecipeVersion.RecipeId == recipeRow!.Id)
            .CountAsync(cancellationToken);

        var committedAt = InventoryAuditJson.TruncateToUtcMicroseconds(
            this.timeProvider.GetUtcNow()
        );
        var operationId = Guid.NewGuid();

        recipeRow!.ArchivedAt = committedAt;
        recipeRow.UpdatedAt = committedAt;
        var nextVersion = this.AdvanceRowVersion(recipeRow, archive.ExpectedConcurrencyVersion);

        this.unitOfWork.Add(
            InventoryOperationPersistence.CreateOperationRow(
                operationId,
                ownerId,
                archiveOperationKind,
                archive.IdempotencyKey,
                archive.RequestHash,
                committedAt
            )
        );

        using var auditDoc = RecipeAuditSnapshots.CreateArchiveAudit(
            recipeRow.Id,
            recipeRow.Name,
            committedAt,
            nextVersion,
            linkedPlanCount
        );
        this.unitOfWork.Add(
            CreateAuditRow(
                ownerId,
                operationId,
                recipeRow.Id,
                archiveAuditAction,
                auditDoc,
                committedAt
            )
        );

        var commitError = await this.CommitWithExceptionMappingAsync(
            transaction,
            cancellationToken
        );
        if (commitError is not null)
        {
            return CommandResult<ArchiveRecipeResult>.Failure(commitError);
        }

        return CommandResult<ArchiveRecipeResult>.Success(
            new ArchiveRecipeResult(
                operationId,
                recipeRow.Id,
                recipeRow.Name,
                committedAt,
                nextVersion,
                linkedPlanCount,
                committedAt,
                WasReplayed: false
            )
        );
    }

    private async Task<CommandError?> VerifyActiveUserAsync(
        Guid ownerId,
        CancellationToken cancellationToken
    )
    {
        var user = await this
            .unitOfWork.GetTable<AppUserRow>()
            .AsNoTracking()
            .Where(u => u.Id == ownerId)
            .Select(u => new { u.Id, u.ArchivedAt })
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return new CommandError(CommandFailureKind.NotFound, "UserId");
        }

        if (user.ArchivedAt is not null)
        {
            return new CommandError(CommandFailureKind.Conflict, "UserId");
        }

        return null;
    }

    private async Task<(RecipeBeerStyle? Style, CommandError? Error)> ResolveBeerStyleAsync(
        Guid? beerStyleId,
        bool requireActive,
        CancellationToken cancellationToken
    )
    {
        if (!beerStyleId.HasValue)
        {
            return (null, null);
        }

        var id = beerStyleId.Value;
        var query = this.unitOfWork.GetTable<BeerStyleRow>().AsNoTracking().Where(s => s.Id == id);

        if (requireActive)
        {
            query = query.Where(s => s.IsActive);
        }

        var style = await query
            .Select(s => new RecipeBeerStyle(
                s.Id,
                s.Standard,
                s.StandardVersion,
                s.DatasetRevision,
                s.Code,
                s.Name
            ))
            .FirstOrDefaultAsync(cancellationToken);

        return style is null
            ? (null, new CommandError(CommandFailureKind.NotFound, "BeerStyleId"))
            : (style, null);
    }

    private async Task<CommandError?> VerifyCalculationPolicyAsync(
        Guid? calculationPolicyId,
        CancellationToken cancellationToken
    )
    {
        if (!calculationPolicyId.HasValue)
        {
            return null;
        }

        var id = calculationPolicyId.Value;
        var exists = await this
            .unitOfWork.GetTable<CalculationPolicyRow>()
            .AsNoTracking()
            .AnyAsync(p => p.Id == id, cancellationToken);

        return exists ? null : new CommandError(CommandFailureKind.NotFound, "CalculationPolicyId");
    }

    private async Task<(
        Dictionary<Guid, RecipeCanonicalIngredientSummary> Map,
        CommandError? Error
    )> ResolveAndValidateCanonicalIngredientsAsync(
        IReadOnlyList<PreparedRecipeIngredient> ingredients,
        CancellationToken cancellationToken
    )
    {
        var ids = ingredients
            .Where(i => i.CanonicalIngredientId.HasValue)
            .Select(i => i.CanonicalIngredientId!.Value)
            .Distinct()
            .ToArray();

        if (ids.Length == 0)
        {
            return (new Dictionary<Guid, RecipeCanonicalIngredientSummary>(), null);
        }

        var rows = await this
            .unitOfWork.GetTable<CanonicalIngredientRow>()
            .AsNoTracking()
            .Where(c => ids.Contains(c.Id))
            .Select(c => new RecipeCanonicalIngredientSummary(c.Id, c.Kind, c.Name, c.IsActive))
            .ToListAsync(cancellationToken);

        var map = rows.ToDictionary(c => c.CanonicalIngredientId);
        for (var i = 0; i < ingredients.Count; i++)
        {
            var ing = ingredients[i];
            if (!ing.CanonicalIngredientId.HasValue)
            {
                continue;
            }

            if (
                !map.TryGetValue(ing.CanonicalIngredientId.Value, out var canonical)
                || !canonical.IsActive
            )
            {
                return (
                    map,
                    new CommandError(CommandFailureKind.NotFound, "CanonicalIngredientId")
                );
            }

            if (
                ing.IngredientKind is not null
                && !string.Equals(
                    ing.IngredientKind,
                    canonical.Kind,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                return (
                    map,
                    new CommandError(
                        CommandFailureKind.InvalidRequest,
                        $"Ingredients[{i}].IngredientKind"
                    )
                );
            }
        }

        return (map, null);
    }

    private async Task<(RecipeRow? Recipe, CommandError? Error)> LoadOwnedActiveSavedRecipeAsync(
        Guid ownerId,
        Guid recipeId,
        long expectedConcurrencyVersion,
        CancellationToken cancellationToken
    )
    {
        var row = await this
            .unitOfWork.GetTable<RecipeRow>()
            .SingleOrDefaultAsync(
                r => r.UserId == ownerId && r.Id == recipeId && r.State == "Saved",
                cancellationToken
            );

        if (row is null)
        {
            return (null, new CommandError(CommandFailureKind.NotFound, "RecipeId"));
        }

        if (row.ArchivedAt is not null)
        {
            return (null, new CommandError(CommandFailureKind.Conflict, "RecipeId"));
        }

        if (
            row.ConcurrencyVersion == long.MaxValue
            || row.ConcurrencyVersion != expectedConcurrencyVersion
        )
        {
            return (
                null,
                new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion")
            );
        }

        if (!row.CurrentVersionId.HasValue)
        {
            return (null, new CommandError(CommandFailureKind.InvalidData, "CurrentVersionId"));
        }

        return (row, null);
    }

    private long AdvanceRowVersion(RecipeRow row, long expectedConcurrencyVersion)
    {
        var nextVersion = checked(expectedConcurrencyVersion + 1L);
        var entry = this.dbContext.Entry(row);
        if (entry.State != EntityState.Detached)
        {
            entry.Property(nameof(RecipeRow.UpdatedAt)).IsModified = true;
        }
        else
        {
            row.ConcurrencyVersion = nextVersion;
        }

        return nextVersion;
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
            var id = entityId.Value;
            query = query.Where(a => a.EntityId == id);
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

    private async Task<CommandError?> SaveWithExceptionMappingAsync(
        CancellationToken cancellationToken
    )
    {
        try
        {
            await this.unitOfWork.SaveChangesAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion");
        }
        catch (DbUpdateException exception)
            when (TryMapPostgresWriteException(exception, out var mappedError))
        {
            return mappedError;
        }
    }

    private async Task<CommandError?> CommitWithExceptionMappingAsync(
        IUnitOfWorkTransaction transaction,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await transaction.CommitAsync(cancellationToken);
            return null;
        }
        catch (DbUpdateConcurrencyException)
        {
            return new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion");
        }
        catch (DbUpdateException exception)
            when (TryMapPostgresWriteException(exception, out var mappedError))
        {
            return mappedError;
        }
    }

    private static bool TryMapPostgresWriteException(
        DbUpdateException exception,
        out CommandError error
    )
    {
        if (exception.GetBaseException() is PostgresException pg)
        {
            if (
                pg.SqlState == PostgresErrorCodes.UniqueViolation
                && pg.ConstraintName == idempotencyUniqueConstraint
            )
            {
                error = new CommandError(CommandFailureKind.Conflict, "IdempotencyKey");
                return true;
            }

            if (
                pg.SqlState == PostgresErrorCodes.UniqueViolation
                && pg.ConstraintName == revisionUniqueConstraint
            )
            {
                error = new CommandError(CommandFailureKind.Conflict, "ExpectedConcurrencyVersion");
                return true;
            }

            if (pg.SqlState == PostgresErrorCodes.ForeignKeyViolation)
            {
                if (pg.ConstraintName == beerStyleFkConstraint)
                {
                    error = new CommandError(CommandFailureKind.NotFound, "BeerStyleId");
                    return true;
                }

                if (pg.ConstraintName == calcPolicyFkConstraint)
                {
                    error = new CommandError(CommandFailureKind.NotFound, "CalculationPolicyId");
                    return true;
                }

                if (pg.ConstraintName == canonicalFkConstraint)
                {
                    error = new CommandError(CommandFailureKind.NotFound, "CanonicalIngredientId");
                    return true;
                }
            }
        }

        error = null!;
        return false;
    }

    private static RecipeVersionRow BuildVersionRow(
        Guid versionId,
        Guid ownerId,
        Guid recipeId,
        int revisionNumber,
        Guid? parentVersionId,
        string nameSnapshot,
        Guid? beerStyleId,
        PreparedRecipeTargets targets,
        Guid? calculationPolicyId,
        PreparedRecipeSource source,
        JsonDocument? sourceRawDoc,
        Guid proposalOperationId,
        DateTimeOffset committedAt
    ) =>
        new()
        {
            Id = versionId,
            UserId = ownerId,
            RecipeId = recipeId,
            RevisionNumber = revisionNumber,
            ParentVersionId = parentVersionId,
            NameSnapshot = nameSnapshot,
            BeerStyleId = beerStyleId,
            TargetVolumeMl = targets.TargetVolumeMl,
            TargetVolumeBasis = targets.TargetVolumeBasis,
            TargetOgBrix = targets.TargetOgBrix,
            TargetFgBrix = targets.TargetFgBrix,
            TargetAbvPercent = targets.TargetAbvPercent,
            TargetIbu = targets.TargetIbu,
            TargetColorEbc = targets.TargetColorEbc,
            EfficiencyPercent = targets.EfficiencyPercent,
            EfficiencyBasis = targets.EfficiencyBasis,
            CalculationPolicyId = calculationPolicyId,
            SourceKind = source.SourceKind,
            SourceUrl = source.SourceUrl,
            SourceName = source.SourceName,
            SourceAuthor = source.SourceAuthor,
            SourceFormat = source.SourceFormat,
            SourceRaw = sourceRawDoc,
            ProposalOperationId = proposalOperationId,
            AcceptedAt = committedAt,
            CreatedAt = committedAt,
        };

    private static (
        List<RecipeIngredientRow> Rows,
        List<RecipeIngredient> Results
    ) BuildIngredientRowsAndResults(
        Guid ownerId,
        Guid versionId,
        IReadOnlyList<PreparedRecipeIngredient> inputs,
        IReadOnlyDictionary<Guid, RecipeCanonicalIngredientSummary> canonicalMap,
        DateTimeOffset committedAt
    )
    {
        var rows = new List<RecipeIngredientRow>(inputs.Count);
        var results = new List<RecipeIngredient>(inputs.Count);

        foreach (var item in inputs)
        {
            var id = Guid.NewGuid();
            rows.Add(
                new RecipeIngredientRow
                {
                    Id = id,
                    UserId = ownerId,
                    RecipeVersionId = versionId,
                    CanonicalIngredientId = item.CanonicalIngredientId,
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
                    Position = item.Position,
                    Stage = item.Stage,
                    Notes = item.Notes,
                    CreatedAt = committedAt,
                }
            );

            RecipeCanonicalIngredientSummary? canonical = null;
            if (item.CanonicalIngredientId.HasValue)
            {
                canonicalMap.TryGetValue(item.CanonicalIngredientId.Value, out canonical);
            }

            var effectiveKind = item.CanonicalIngredientId.HasValue
                ? canonical?.Kind
                : item.IngredientKind;

            results.Add(
                new RecipeIngredient(
                    id,
                    new IngredientIdentity(effectiveKind, item.CanonicalIngredientId),
                    item.IngredientKind,
                    canonical?.Name,
                    item.OriginalName,
                    item.Amount,
                    item.Unit,
                    item.Position,
                    item.Stage,
                    item.Notes,
                    item.ManufacturerName,
                    item.CountryOfOrigin,
                    item.Form,
                    item.CropYear,
                    item.AlphaAcidPercent,
                    item.ColorEbc,
                    item.ExtractPercent,
                    item.MoisturePercent,
                    item.ConcentrationPercent,
                    item.DensityGPerMl,
                    item.ExtractBasis,
                    item.ConcentrationBasis,
                    item.GrainState
                )
            );
        }

        results.Sort(
            (a, b) =>
            {
                var cmp = a.Position.CompareTo(b.Position);
                return cmp != 0 ? cmp : a.IngredientId.CompareTo(b.IngredientId);
            }
        );

        return (rows, results);
    }

    private static (
        Dictionary<int, List<RecipeStepRow>> BatchesByDepth,
        List<RecipeStep> Results
    ) BuildStepRowsAndResults(
        Guid ownerId,
        Guid versionId,
        IReadOnlyList<PreparedRecipeStep> inputs,
        IReadOnlyList<RecipeIngredientRow> ingredientRows,
        DateTimeOffset committedAt
    )
    {
        var batches = new Dictionary<int, List<RecipeStepRow>>();
        var results = new List<RecipeStep>(inputs.Count);
        if (inputs.Count == 0)
        {
            return (batches, results);
        }

        var stepIds = new Guid[inputs.Count];
        for (var i = 0; i < inputs.Count; i++)
        {
            stepIds[i] = Guid.NewGuid();
        }

        for (var i = 0; i < inputs.Count; i++)
        {
            var s = inputs[i];
            var parentId = s.ParentStepIndex.HasValue
                ? stepIds[s.ParentStepIndex.Value]
                : (Guid?)null;
            var ingredientId = s.IngredientIndex.HasValue
                ? ingredientRows[s.IngredientIndex.Value].Id
                : (Guid?)null;

            var row = new RecipeStepRow
            {
                Id = stepIds[i],
                UserId = ownerId,
                RecipeVersionId = versionId,
                ParentStepId = parentId,
                IngredientId = ingredientId,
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
                CreatedAt = committedAt,
            };

            if (!batches.TryGetValue(s.Depth, out var list))
            {
                list = [];
                batches[s.Depth] = list;
            }

            list.Add(row);

            results.Add(
                new RecipeStep(
                    stepIds[i],
                    parentId,
                    ingredientId,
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
                )
            );
        }

        results.Sort(CompareRecipeSteps);
        return (batches, results);
    }

    private static int ComputeExistingStepDepth(Guid stepId, Dictionary<Guid, Guid?> parentMap)
    {
        var depth = 0;
        var current = stepId;
        var visited = new HashSet<Guid>();
        while (parentMap.TryGetValue(current, out var parent) && parent.HasValue)
        {
            if (!visited.Add(current))
            {
                break;
            }

            depth++;
            current = parent.Value;
        }

        return depth;
    }

    private static int CompareRecipeSteps(RecipeStep a, RecipeStep b)
    {
        var hasParentCmp = a.ParentStepId.HasValue.CompareTo(b.ParentStepId.HasValue);
        if (hasParentCmp != 0)
        {
            return hasParentCmp;
        }

        var parentCmp = Nullable.Compare(a.ParentStepId, b.ParentStepId);
        if (parentCmp != 0)
        {
            return parentCmp;
        }

        var posCmp = a.Position.CompareTo(b.Position);
        return posCmp != 0 ? posCmp : a.StepId.CompareTo(b.StepId);
    }

    private static RecipeDetails AssembleDetails(
        RecipeRow recipe,
        long concurrencyVersion,
        RecipeVersionRow version,
        RecipeBeerStyle? style,
        IReadOnlyList<RecipeIngredient> ingredients,
        IReadOnlyList<RecipeStep> steps
    ) =>
        new(
            new RecipeMetadata(
                recipe.Id,
                recipe.Name,
                recipe.Visibility,
                recipe.CreatedAt,
                recipe.UpdatedAt,
                recipe.ArchivedAt,
                recipe.InternalNotes,
                recipe.PublicNotes,
                recipe.CopiedFromRecipeId,
                concurrencyVersion
            ),
            version.Id,
            IsCurrent: true,
            new RecipeVersionSummary(
                version.Id,
                recipe.Id,
                version.RevisionNumber,
                version.NameSnapshot,
                version.ParentVersionId,
                version.CreatedAt,
                version.AcceptedAt!.Value,
                style,
                new RecipeTargets(
                    version.TargetVolumeMl,
                    version.TargetVolumeBasis,
                    version.TargetOgBrix,
                    version.TargetFgBrix,
                    version.TargetAbvPercent,
                    version.TargetIbu,
                    version.TargetColorEbc,
                    version.EfficiencyPercent,
                    version.EfficiencyBasis
                ),
                version.CalculationPolicyId
            ),
            new RecipeSource(
                version.SourceKind,
                version.SourceUrl,
                version.SourceName,
                version.SourceAuthor,
                version.SourceFormat
            ),
            ingredients,
            steps
        );

    private static DomainAuditRow CreateAuditRow(
        Guid ownerId,
        Guid operationId,
        Guid entityId,
        string action,
        JsonDocument details,
        DateTimeOffset committedAt
    ) =>
        new()
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            OperationId = operationId,
            EntityKind = auditEntityKind,
            EntityId = entityId,
            Action = action,
            Details = details,
            CreatedAt = committedAt,
        };

    private static JsonDocument? ParseOptionalJsonDocument(string? json) =>
        json is null ? null : JsonDocument.Parse(json);

    private static void ApplyRootMetadataPatches(
        RecipeRow recipeRow,
        PreparedUpdateRecipeMetadata update
    )
    {
        if (update.Name.IsSpecified)
        {
            recipeRow.Name = update.Name.Value!;
        }

        if (update.Visibility.IsSpecified)
        {
            recipeRow.Visibility = update.Visibility.Value!;
        }

        if (update.InternalNotes.IsSpecified)
        {
            recipeRow.InternalNotes = update.InternalNotes.Value;
        }

        if (update.PublicNotes.IsSpecified)
        {
            recipeRow.PublicNotes = update.PublicNotes.Value;
        }
    }
}
