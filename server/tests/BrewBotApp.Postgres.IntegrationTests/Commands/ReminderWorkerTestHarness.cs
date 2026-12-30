using System.Collections.Concurrent;
using System.Data.Common;
using System.Globalization;
using System.Text.RegularExpressions;
using BrewBotApp.Application.Common.Identity;
using BrewBotApp.Application.Notifications;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.Inventory;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;
using BrewBotApp.Postgres.IntegrationTests.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BrewBotApp.Postgres.IntegrationTests.Commands;

internal sealed class ReminderWorkerMutableClock(DateTimeOffset initialUtc) : TimeProvider
{
    private long utcTicks = initialUtc.ToUniversalTime().Ticks;

    public override DateTimeOffset GetUtcNow() =>
        new(Interlocked.Read(ref this.utcTicks), TimeSpan.Zero);

    public void SetUtcNow(DateTimeOffset nextUtc) =>
        Interlocked.Exchange(ref this.utcTicks, nextUtc.ToUniversalTime().Ticks);

    public void Advance(TimeSpan delta) => Interlocked.Add(ref this.utcTicks, delta.Ticks);
}

internal sealed class RecordingReminderTransport(
    Func<
        ReminderSendTransportRequest,
        CancellationToken,
        Task<ReminderSendTransportResult>
    >? handler = null
) : IReminderSendTransport
{
    private readonly ConcurrentQueue<ReminderSendTransportRequest> requests = new();
    private long nextExternalMessageId = 1000L;

    public IReadOnlyList<ReminderSendTransportRequest> Requests => this.requests.ToArray();

    public int CallCount => this.requests.Count;

    public Task<ReminderSendTransportResult> SendAsync(
        ReminderSendTransportRequest request,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(request);
        this.requests.Enqueue(request);

        if (handler is not null)
        {
            return handler(request, cancellationToken);
        }

        var externalId = Interlocked.Increment(ref this.nextExternalMessageId);
        return Task.FromResult(ReminderSendTransportResult.Sent(externalId));
    }
}

internal static class ReminderWorkerTestHarness
{
    public static ServiceProvider CreateWorkerServiceProvider(
        OwnedPersistenceFixture fixture,
        TimeProvider clock,
        QueryTrackingBehavior queryTrackingBehavior = QueryTrackingBehavior.TrackAll
    )
    {
        ArgumentNullException.ThrowIfNull(fixture);
        ArgumentNullException.ThrowIfNull(clock);

        var services = new ServiceCollection();
        services.AddSingleton(clock);
        services.AddDbContext<BrewBotDbContext>(options =>
        {
            options.UseNpgsql(fixture.Lease.RuntimeDataSource);
            if (queryTrackingBehavior != QueryTrackingBehavior.TrackAll)
            {
                options.UseQueryTrackingBehavior(queryTrackingBehavior);
            }
        });
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IReminderReconciliationRepository, ReminderReconciliationRepository>();
        services.AddScoped<IReminderDispatchRepository, ReminderDispatchRepository>();
        services.AddScoped<IReminderSendRepository, ReminderSendRepository>();
        services.AddScoped<IReminderSendService, ReminderSendService>();
        services.AddScoped<IReminderSweepDiscoveryRepository, ReminderSweepDiscoveryRepository>();
        services.AddScoped<IReminderSweepWorker, ReminderSweepWorker>();
        services.AddScoped<
            IReminderAcknowledgementWriteRepository,
            ReminderAcknowledgementWriteRepository
        >();
        services.AddScoped<ISessionReminderReadRepository, ReminderReadRepository>();

        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    public static ServiceProvider CreateAcknowledgementCommandProvider(
        OwnedPersistenceFixture fixture,
        Guid ownerId,
        TimeProvider clock,
        QueryTrackingBehavior queryTrackingBehavior
    )
    {
        ArgumentNullException.ThrowIfNull(fixture);
        ArgumentNullException.ThrowIfNull(clock);

        var services = new ServiceCollection();
        services.AddSingleton(clock);
        services.AddDbContext<BrewBotDbContext>(options =>
        {
            options.UseNpgsql(fixture.Lease.RuntimeDataSource);
            if (queryTrackingBehavior != QueryTrackingBehavior.TrackAll)
            {
                options.UseQueryTrackingBehavior(queryTrackingBehavior);
            }
        });
        services.AddScoped<IUnitOfWork, EfUnitOfWork>();
        services.AddScoped<IApplicationActorContext>(_ => new FixedWorkerActorContext(ownerId));
        services.AddScoped<ICommandAccessService, CommandAccessService>();
        services.AddScoped<
            IReminderAcknowledgementWriteRepository,
            ReminderAcknowledgementWriteRepository
        >();
        services.AddScoped<IReminderAcknowledgementCommands, ReminderAcknowledgementCommands>();

        return services.BuildServiceProvider(
            new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true }
        );
    }

    public static async Task QuiesceOwnerScopesAsync(
        OwnedPersistenceFixture fixture,
        DateTimeOffset archivedAtUtc,
        params Guid[] ownerIds
    )
    {
        if (ownerIds.Length == 0)
        {
            return;
        }

        await using var db = fixture.CreateRuntimeContext();

        var plans = await db.Set<BrewPlanRow>()
            .Where(p => ownerIds.Contains(p.UserId) && p.ArchivedAt == null)
            .ToListAsync();
        foreach (var plan in plans)
        {
            plan.ArchivedAt = archivedAtUtc;
            plan.UpdatedAt = archivedAtUtc;
        }

        var sessions = await db.Set<BrewSessionRow>()
            .Where(s => ownerIds.Contains(s.UserId) && s.ArchivedAt == null)
            .ToListAsync();
        foreach (var session in sessions)
        {
            session.RemindersEnabled = false;
            session.ArchivedAt = archivedAtUtc;
            session.UpdatedAt = archivedAtUtc;
        }

        var notifications = await db.Set<NotificationRow>()
            .Where(n =>
                ownerIds.Contains(n.UserId)
                && (
                    n.Status == ReminderNotificationStatuses.Pending
                    || n.Status == ReminderNotificationStatuses.Sent
                    || n.Status == ReminderNotificationStatuses.Failed
                )
            )
            .ToListAsync();
        foreach (var notification in notifications)
        {
            notification.Status = ReminderNotificationStatuses.Cancelled;
            notification.UpdatedAt = archivedAtUtc;
        }

        await db.SaveChangesAsync();
    }

    private sealed class FixedWorkerActorContext(Guid userId) : IApplicationActorContext
    {
        public Guid UserId => userId;
        public bool CanMutateDomain => true;
    }

    public static async Task<SeededOwner> SeedOwnerWithTelegramAsync(
        OwnedPersistenceFixture fixture,
        long telegramUserId,
        long telegramChatId,
        int repeatSeconds,
        DateTimeOffset nowUtc,
        string timeZone = "UTC",
        bool remindersEnabled = true
    )
    {
        var userId = Guid.NewGuid();
        var identityId = Guid.NewGuid();
        var settingsId = Guid.NewGuid();
        var accessId = Guid.NewGuid();

        await using var db = fixture.CreateRuntimeContext();
        db.Set<AppUserRow>()
            .Add(
                new AppUserRow
                {
                    Id = userId,
                    DisplayName = $"Brewer-{telegramUserId}",
                    IsAdmin = false,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<UserIdentityRow>()
            .Add(
                new UserIdentityRow
                {
                    Id = identityId,
                    UserId = userId,
                    Provider = "Telegram",
                    ExternalUserId = telegramUserId.ToString(CultureInfo.InvariantCulture),
                    TelegramChatId = telegramChatId,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<TelegramAccessRow>()
            .Add(
                new TelegramAccessRow
                {
                    Id = accessId,
                    TelegramUserId = telegramUserId,
                    Allowed = true,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<UserSettingsRow>()
            .Add(
                new UserSettingsRow
                {
                    Id = settingsId,
                    UserId = userId,
                    TimeZone = timeZone,
                    Language = "en",
                    UnitSystem = "Metric",
                    DensityUnit = "SG",
                    RemindersEnabled = remindersEnabled,
                    RepeatSeconds = repeatSeconds,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                }
            );

        await db.SaveChangesAsync();
        return new SeededOwner(userId, identityId, telegramUserId, telegramChatId);
    }

    public static async Task<SeededSessionScenario> SeedDueSessionWithStepsAndReservationAsync(
        OwnedPersistenceFixture fixture,
        Guid userId,
        DateTimeOffset nowUtc,
        DateTimeOffset mashInPlannedUtc,
        DateTimeOffset mashOutPlannedUtc,
        DateTimeOffset boilPlannedUtc,
        DateTimeOffset? gravityCheckPlannedUtc = null,
        bool includeStockAndReservation = false
    )
    {
        var opId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var mashInStepId = Guid.NewGuid();
        var mashOutStepId = Guid.NewGuid();
        var boilStepId = Guid.NewGuid();
        Guid? gravityStepId = gravityCheckPlannedUtc.HasValue ? Guid.NewGuid() : null;

        Guid? inventoryItemId = null;
        Guid? reservationId = null;

        await using var db = fixture.CreateRuntimeContext();

        db.Set<DomainOperationRow>()
            .Add(
                new DomainOperationRow
                {
                    Id = opId,
                    UserId = userId,
                    Kind = "CreateBrewPlanDraft",
                    IdempotencyKey = $"seed-{opId:N}",
                    RequestHash = new string('a', 64),
                    Status = "Committed",
                    CommittedAt = nowUtc,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<RecipeRow>()
            .Add(
                new RecipeRow
                {
                    Id = recipeId,
                    UserId = userId,
                    Name = "Worker Proof IPA",
                    State = "Proposed",
                    Visibility = "Private",
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<RecipeVersionRow>()
            .Add(
                new RecipeVersionRow
                {
                    Id = recipeVersionId,
                    UserId = userId,
                    RecipeId = recipeId,
                    RevisionNumber = 1,
                    NameSnapshot = "Worker Proof IPA v1",
                    SourceKind = "Manual",
                    ProposalOperationId = opId,
                    AcceptedAt = nowUtc,
                    CreatedAt = nowUtc,
                }
            );
        await db.SaveChangesAsync();

        await using (var seedTx = await db.Database.BeginTransactionAsync())
        {
            var plan = new BrewPlanRow
            {
                Id = planId,
                UserId = userId,
                SourceRecipeVersionId = recipeVersionId,
                SourceRecipeName = "Worker Proof IPA",
                Name = "Worker Proof Plan",
                Status = "Planned",
                SchedulePrecision = "Unscheduled",
                CurrentRevisionId = planRevisionId,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc,
                ConcurrencyVersion = 1L,
            };
            db.Set<BrewPlanRow>().Add(plan);
            await db.SaveChangesAsync();

            db.Set<BrewPlanRevisionRow>()
                .Add(
                    new BrewPlanRevisionRow
                    {
                        Id = planRevisionId,
                        UserId = userId,
                        BrewPlanId = planId,
                        SourceRecipeVersionId = recipeVersionId,
                        RevisionNumber = 1,
                        NameSnapshot = "Worker Proof Plan v1",
                        TargetVolumeMl = 20000m,
                        TargetVolumeBasis = "IntoFermenter",
                        OperationId = opId,
                        CreatedAt = nowUtc,
                    }
                );
            await db.SaveChangesAsync();

            plan.Status = "Started";
            plan.FrozenRevisionId = planRevisionId;
            plan.FrozenAt = nowUtc;
            await db.SaveChangesAsync();
            await seedTx.CommitAsync();
        }

        if (includeStockAndReservation)
        {
            var canonicalId = Guid.NewGuid();
            var planIngredientId = Guid.NewGuid();
            inventoryItemId = Guid.NewGuid();
            reservationId = Guid.NewGuid();

            db.Set<CanonicalIngredientRow>()
                .Add(
                    new CanonicalIngredientRow
                    {
                        Id = canonicalId,
                        CanonicalKey = $"malt:pilsner-{canonicalId:N}",
                        Kind = "Malt",
                        Name = $"Pilsner Malt {canonicalId:N}",
                        Aliases = [],
                        IsActive = true,
                        DefaultStockMode = "Tracked",
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc,
                        ConcurrencyVersion = 1L,
                    }
                );
            db.Set<InventoryItemRow>()
                .Add(
                    new InventoryItemRow
                    {
                        Id = inventoryItemId.Value,
                        UserId = userId,
                        CanonicalIngredientId = canonicalId,
                        OriginalName = "Pilsner Malt",
                        InitialAmount = 10000m,
                        InitialUnit = "g",
                        CurrentAmount = 10000m,
                        IngredientKind = "Malt",
                        PackageState = "Open",
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc,
                        ConcurrencyVersion = 1L,
                    }
                );
            db.Set<BrewPlanIngredientRow>()
                .Add(
                    new BrewPlanIngredientRow
                    {
                        Id = planIngredientId,
                        UserId = userId,
                        BrewPlanId = planId,
                        PlanRevisionId = planRevisionId,
                        SourceRecipeVersionId = recipeVersionId,
                        CanonicalIngredientId = canonicalId,
                        OriginalName = "Pilsner Malt",
                        Amount = 4500m,
                        Unit = "g",
                        IngredientKind = "Malt",
                        PropertyBasis = "Recipe",
                        StockMode = "Tracked",
                        Stage = "Mash",
                        Position = 0,
                        CreatedAt = nowUtc,
                    }
                );
            db.Set<InventoryReservationRow>()
                .Add(
                    new InventoryReservationRow
                    {
                        Id = reservationId.Value,
                        UserId = userId,
                        BrewPlanId = planId,
                        PlanRevisionId = planRevisionId,
                        PlanIngredientId = planIngredientId,
                        CanonicalIngredientId = canonicalId,
                        InventoryItemId = inventoryItemId.Value,
                        RequiredAmount = 4500m,
                        RequiredUnit = "g",
                        ReservedAmount = 4500m,
                        FulfilledAmount = 0m,
                        Status = "Active",
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc,
                        ConcurrencyVersion = 1L,
                    }
                );
            await db.SaveChangesAsync();
        }

        var session = new BrewSessionRow
        {
            Id = sessionId,
            UserId = userId,
            BrewPlanId = planId,
            PlanRevisionId = planRevisionId,
            Name = "Worker Proof Session",
            Status = "Brewing",
            StartedAt = mashInPlannedUtc.AddMinutes(-30),
            RemindersEnabled = true,
            CreatedAt = nowUtc,
            UpdatedAt = nowUtc,
            ConcurrencyVersion = 1L,
        };
        db.Set<BrewSessionRow>().Add(session);
        await db.SaveChangesAsync();

        var steps = new List<BrewSessionStepRow>
        {
            new()
            {
                Id = mashInStepId,
                UserId = userId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Kind = "Timed",
                NameSnapshot = "Mash In",
                Position = 0,
                Status = "Pending",
                EstimatedStartAt = mashInPlannedUtc,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc,
                ConcurrencyVersion = 1L,
            },
            new()
            {
                Id = mashOutStepId,
                UserId = userId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Kind = "Timed",
                NameSnapshot = "Mash Out",
                Position = 1,
                Status = "Pending",
                EstimatedStartAt = mashOutPlannedUtc,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc,
                ConcurrencyVersion = 1L,
            },
            new()
            {
                Id = boilStepId,
                UserId = userId,
                BrewSessionId = sessionId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Kind = "Timed",
                NameSnapshot = "Boil",
                Position = 2,
                Status = "Pending",
                EstimatedStartAt = boilPlannedUtc,
                CreatedAt = nowUtc,
                UpdatedAt = nowUtc,
                ConcurrencyVersion = 1L,
            },
        };

        if (gravityStepId.HasValue)
        {
            steps.Add(
                new BrewSessionStepRow
                {
                    Id = gravityStepId.Value,
                    UserId = userId,
                    BrewSessionId = sessionId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    Kind = "Measurement",
                    NameSnapshot = "Gravity Check",
                    Position = 3,
                    Status = "Pending",
                    EstimatedStartAt = gravityCheckPlannedUtc!.Value,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                }
            );
        }

        db.Set<BrewSessionStepRow>().AddRange(steps);
        await db.SaveChangesAsync();

        session.MashInStepId = mashInStepId;
        session.MashOutStepId = mashOutStepId;
        session.BoilStepId = boilStepId;
        session.GravityCheckStepId = gravityStepId;
        await db.SaveChangesAsync();

        return new SeededSessionScenario(
            planId,
            planRevisionId,
            sessionId,
            mashInStepId,
            mashOutStepId,
            boilStepId,
            gravityStepId,
            inventoryItemId,
            reservationId
        );
    }

    public static async Task<SeededOverduePlanScenario> SeedOverdueDatePlanWithReservationAsync(
        OwnedPersistenceFixture fixture,
        Guid userId,
        DateOnly scheduledOn,
        string scheduleTimeZone,
        DateTimeOffset nowUtc
    )
    {
        var opId = Guid.NewGuid();
        var recipeId = Guid.NewGuid();
        var recipeVersionId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var planRevisionId = Guid.NewGuid();
        var canonicalId = Guid.NewGuid();
        var planIngredientId = Guid.NewGuid();
        var inventoryItemId = Guid.NewGuid();
        var reservationId = Guid.NewGuid();

        await using var db = fixture.CreateRuntimeContext();
        db.Set<DomainOperationRow>()
            .Add(
                new DomainOperationRow
                {
                    Id = opId,
                    UserId = userId,
                    Kind = "CreateBrewPlanDraft",
                    IdempotencyKey = $"seed-plan-{opId:N}",
                    RequestHash = new string('b', 64),
                    Status = "Committed",
                    CommittedAt = nowUtc,
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<RecipeRow>()
            .Add(
                new RecipeRow
                {
                    Id = recipeId,
                    UserId = userId,
                    Name = "Overdue Plan Recipe",
                    State = "Proposed",
                    Visibility = "Private",
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<RecipeVersionRow>()
            .Add(
                new RecipeVersionRow
                {
                    Id = recipeVersionId,
                    UserId = userId,
                    RecipeId = recipeId,
                    RevisionNumber = 1,
                    NameSnapshot = "Overdue Plan Recipe v1",
                    SourceKind = "Manual",
                    ProposalOperationId = opId,
                    AcceptedAt = nowUtc,
                    CreatedAt = nowUtc,
                }
            );
        await db.SaveChangesAsync();

        await using (var seedTx = await db.Database.BeginTransactionAsync())
        {
            db.Set<BrewPlanRow>()
                .Add(
                    new BrewPlanRow
                    {
                        Id = planId,
                        UserId = userId,
                        SourceRecipeVersionId = recipeVersionId,
                        SourceRecipeName = "Overdue Plan Recipe",
                        Name = "Overdue Local-Day Plan",
                        Status = "Planned",
                        SchedulePrecision = "Date",
                        ScheduledOn = scheduledOn,
                        ScheduleTimeZone = scheduleTimeZone,
                        CurrentRevisionId = planRevisionId,
                        CreatedAt = nowUtc,
                        UpdatedAt = nowUtc,
                        ConcurrencyVersion = 1L,
                    }
                );
            await db.SaveChangesAsync();

            db.Set<BrewPlanRevisionRow>()
                .Add(
                    new BrewPlanRevisionRow
                    {
                        Id = planRevisionId,
                        UserId = userId,
                        BrewPlanId = planId,
                        SourceRecipeVersionId = recipeVersionId,
                        RevisionNumber = 1,
                        NameSnapshot = "Overdue Local-Day Plan v1",
                        TargetVolumeMl = 20000m,
                        TargetVolumeBasis = "IntoFermenter",
                        OperationId = opId,
                        CreatedAt = nowUtc,
                    }
                );
            await db.SaveChangesAsync();
            await seedTx.CommitAsync();
        }

        db.Set<CanonicalIngredientRow>()
            .Add(
                new CanonicalIngredientRow
                {
                    Id = canonicalId,
                    CanonicalKey = $"malt:munich-{canonicalId:N}",
                    Kind = "Malt",
                    Name = $"Munich Malt {canonicalId:N}",
                    Aliases = [],
                    IsActive = true,
                    DefaultStockMode = "Tracked",
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<InventoryItemRow>()
            .Add(
                new InventoryItemRow
                {
                    Id = inventoryItemId,
                    UserId = userId,
                    CanonicalIngredientId = canonicalId,
                    OriginalName = "Munich Malt",
                    InitialAmount = 8000m,
                    InitialUnit = "g",
                    CurrentAmount = 8000m,
                    IngredientKind = "Malt",
                    PackageState = "Open",
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                }
            );
        db.Set<BrewPlanIngredientRow>()
            .Add(
                new BrewPlanIngredientRow
                {
                    Id = planIngredientId,
                    UserId = userId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    SourceRecipeVersionId = recipeVersionId,
                    CanonicalIngredientId = canonicalId,
                    OriginalName = "Munich Malt",
                    Amount = 3200m,
                    Unit = "g",
                    IngredientKind = "Malt",
                    PropertyBasis = "Recipe",
                    StockMode = "Tracked",
                    Stage = "Mash",
                    Position = 0,
                    CreatedAt = nowUtc,
                }
            );
        db.Set<InventoryReservationRow>()
            .Add(
                new InventoryReservationRow
                {
                    Id = reservationId,
                    UserId = userId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    PlanIngredientId = planIngredientId,
                    CanonicalIngredientId = canonicalId,
                    InventoryItemId = inventoryItemId,
                    RequiredAmount = 3200m,
                    RequiredUnit = "g",
                    ReservedAmount = 3200m,
                    FulfilledAmount = 0m,
                    Status = "Active",
                    CreatedAt = nowUtc,
                    UpdatedAt = nowUtc,
                    ConcurrencyVersion = 1L,
                }
            );
        await db.SaveChangesAsync();

        return new SeededOverduePlanScenario(planId, inventoryItemId, reservationId);
    }

    internal sealed record SeededOwner(
        Guid UserId,
        Guid IdentityId,
        long TelegramUserId,
        long TelegramChatId
    );

    internal sealed record SeededSessionScenario(
        Guid PlanId,
        Guid PlanRevisionId,
        Guid SessionId,
        Guid MashInStepId,
        Guid MashOutStepId,
        Guid BoilStepId,
        Guid? GravityCheckStepId,
        Guid? InventoryItemId,
        Guid? ReservationId
    );

    internal sealed record SeededOverduePlanScenario(
        Guid PlanId,
        Guid InventoryItemId,
        Guid ReservationId
    );
}

internal sealed class ReadOnlySqlGuardInterceptor : DbCommandInterceptor
{
    private static readonly Regex forbiddenSqlPattern = new(
        @"\b(INSERT|UPDATE|DELETE|MERGE|CREATE|ALTER|DROP|TRUNCATE|FOR\s+UPDATE|FOR\s+NO\s+KEY\s+UPDATE|FOR\s+SHARE)\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled
    );

    private int executedCommandCount;

    public int ExecutedCommandCount => Volatile.Read(ref this.executedCommandCount);

    public override InterceptionResult<DbDataReader> ReaderExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result
    )
    {
        this.AssertReadOnly(command);
        return base.ReaderExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<DbDataReader> result,
        CancellationToken cancellationToken = default
    )
    {
        this.AssertReadOnly(command);
        return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override InterceptionResult<object> ScalarExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result
    )
    {
        this.AssertReadOnly(command);
        return base.ScalarExecuting(command, eventData, result);
    }

    public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<object> result,
        CancellationToken cancellationToken = default
    )
    {
        this.AssertReadOnly(command);
        return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
    }

    public override InterceptionResult<int> NonQueryExecuting(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result
    ) =>
        throw new InvalidOperationException(
            $"Non-query SQL is forbidden during read projection: {command.CommandText}"
        );

    public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
        DbCommand command,
        CommandEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default
    ) =>
        throw new InvalidOperationException(
            $"Non-query SQL is forbidden during read projection: {command.CommandText}"
        );

    private void AssertReadOnly(DbCommand command)
    {
        Interlocked.Increment(ref this.executedCommandCount);
        var sql = command.CommandText.TrimStart();
        if (
            (
                !sql.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase)
                && !sql.StartsWith("WITH", StringComparison.OrdinalIgnoreCase)
            ) || forbiddenSqlPattern.IsMatch(sql)
        )
        {
            throw new InvalidOperationException(
                $"Non-read SQL is forbidden during read projection: {command.CommandText}"
            );
        }
    }
}
