using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Application.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Communication;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWriteDependencyTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid otherSessionId = Guid.Parse(
        "88888888-8888-8888-8888-888888888802"
    );
    private static readonly DateTimeOffset baseNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 20);

    [Fact]
    public async Task ReviseAsync_OG_preview_hash_invalidates_when_dependent_FG_revision_or_selection_changes_without_session_version_bump()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        var confirmation = new TestBrewMeasurementConfirmationContext();
        var clock = new MutableTimeProvider(baseNow);
        SeedSession(uow, version: 5);

        var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
        var ogSel = SeedSelection(uow, "OG", ogM.Id);
        var fgSel = SeedSelection(uow, "FG", fgM.Id);

        var repo = CreateRepo(uow, confirmation, clock);
        var revObs = MakeRefractometerReplacement(13.2m, "PostBoil", "BeforeAlcohol");

        var preview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "dep-og-fg-1",
                sessionId,
                5,
                ogM.Id,
                ogR1.Id,
                revObs
            )
        );
        Assert.True(preview.IsSuccess, $"Preview failed: {preview.Error}");
        var p = preview.Value!.Preview!;
        Assert.Contains(
            p.Consequences,
            c => c.Contains("refractometer FG", StringComparison.OrdinalIgnoreCase)
        );
        Assert.DoesNotContain(
            p.Consequences,
            c =>
                c.Contains("IBU", StringComparison.OrdinalIgnoreCase)
                || c.Contains("efficiency", StringComparison.OrdinalIgnoreCase)
        );

        // Mutate dependent FG selection ConcurrencyVersion WITHOUT bumping session version
        fgSel.ConcurrencyVersion = 2;

        confirmation.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "dep-og-fg-1",
            sessionId,
            ogM.Id,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x11, 32).ToArray()
        );

        var staleConfirm = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "dep-og-fg-1",
                sessionId,
                5,
                ogM.Id,
                ogR1.Id,
                revObs,
                p.PreviewHash
            )
        );
        Assert.False(staleConfirm.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleConfirm.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", staleConfirm.Error.Field);
        Assert.Equal(2, uow.Revisions.Count);

        // Also mutating target OG selection ConcurrencyVersion without bumping session version invalidates preview hash
        fgSel.ConcurrencyVersion = 1;
        ogSel.ConcurrencyVersion = 2;
        var staleTargetSel = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "dep-og-fg-1",
                sessionId,
                5,
                ogM.Id,
                ogR1.Id,
                revObs,
                p.PreviewHash
            )
        );
        Assert.False(staleTargetSel.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleTargetSel.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", staleTargetSel.Error.Field);
    }

    [Fact]
    public async Task ReviseAsync_dependent_FG_preview_hash_invalidates_when_selected_OG_changes_and_broken_dependency_fails_at_preview()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        var confirmation = new TestBrewMeasurementConfirmationContext();
        var clock = new MutableTimeProvider(baseNow);
        SeedSession(uow, version: 5);

        var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
        SeedSelection(uow, "OG", ogM.Id);
        SeedSelection(uow, "FG", fgM.Id);

        var repo = CreateRepo(uow, confirmation, clock);
        var fgRevObs = MakeRefractometerReplacement(6.10m, "Fermentation", "AlcoholPresent");

        var preview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "dep-fg-og-1",
                sessionId,
                5,
                fgM.Id,
                fgR1.Id,
                fgRevObs
            )
        );
        Assert.True(preview.IsSuccess, $"Preview failed: {preview.Error}");
        var p = preview.Value!.Preview!;

        // Change OG revision WITHOUT bumping session version -> stale FG confirmation MUST fail
        var ogR2Id = Guid.NewGuid();
        uow.Revisions.Add(
            new MeasurementRevisionRow
            {
                Id = ogR2Id,
                UserId = ownerId,
                MeasurementId = ogM.Id,
                BrewSessionId = sessionId,
                RevisionNumber = 2,
                OperationId = Guid.NewGuid(),
                RawValue = 13.5m,
                RawUnit = "Brix",
                Stage = "PostBoil",
                Method = "Refractometer",
                WortCorrectionFactor = 1.04m,
                ObservedOn = observedDate,
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "BeforeAlcohol",
                IsVoid = false,
                CreatedAt = baseNow,
            }
        );
        ogM.CurrentRevisionId = ogR2Id;
        ogM.ConcurrencyVersion = 2;

        confirmation.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "dep-fg-og-1",
            sessionId,
            fgM.Id,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x22, 32).ToArray()
        );

        var staleConfirm = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "dep-fg-og-1",
                sessionId,
                5,
                fgM.Id,
                fgR1.Id,
                fgRevObs,
                p.PreviewHash
            )
        );
        Assert.False(staleConfirm.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleConfirm.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", staleConfirm.Error.Field);

        // Broken dependency (OG points to foreign session measurement) -> InvalidData(Selections) ALREADY at preview!
        ogM.BrewSessionId = otherSessionId;
        var brokenPreview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "dep-fg-broken",
                sessionId,
                5,
                fgM.Id,
                fgR1.Id,
                fgRevObs
            )
        );
        Assert.False(brokenPreview.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, brokenPreview.Error!.Kind);
        Assert.Equal("Selections", brokenPreview.Error.Field);
    }

    [Fact]
    public async Task ReviseAsync_incompatible_existing_role_returns_InvalidData_even_when_proposed_is_compatible()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow, version: 5);
        // Existing revision has stage=Fermentation, which is incompatible with OG role!
        var (badOgM, badOgR1) = SeedRefractometer(uow, 13.0m, "Fermentation", "BeforeAlcohol");
        SeedSelection(uow, "OG", badOgM.Id);

        var repo = CreateRepo(
            uow,
            new UnavailableBrewMeasurementConfirmationContext(),
            new MutableTimeProvider(baseNow)
        );
        var validProposed = MakeRefractometerReplacement(13.0m, "PostBoil", "BeforeAlcohol");

        var res = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "bad-existing-role",
                sessionId,
                5,
                badOgM.Id,
                badOgR1.Id,
                validProposed
            )
        );
        Assert.False(res.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
        Assert.Equal("Selections", res.Error.Field);
    }

    [Fact]
    public async Task Clock_advancing_across_30_minute_boundary_during_source_message_read_rejects_both_Revise_and_ChangeSelection_while_1us_before_succeeds()
    {
        // 1. ReviseAsync: clock starts at 29:59.999999 and advances to 30:00.000000 when ConversationMessageRow is read -> Conflict
        var revClock = new MutableTimeProvider(baseNow);
        var revConf = new TestBrewMeasurementConfirmationContext();
        var revUow = new ClockAdvancingUnitOfWork(onMessageRead: () =>
            revClock.UtcNow = baseNow.AddMinutes(30)
        );
        SeedSession(revUow.Inner, version: 5);
        var (ogM, ogR1) = SeedRefractometer(revUow.Inner, 13.0m, "PostBoil", "BeforeAlcohol");
        SeedSelection(revUow.Inner, "OG", ogM.Id);
        var msgId = SeedUserMessage(revUow.Inner);
        var revRepo = CreateRepo(revUow, revConf, revClock);
        var revObs = MakeRefractometerReplacement(13.2m, "PostBoil", "BeforeAlcohol");

        var revPreview = await revRepo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "clock-rev-exp",
                sessionId,
                5,
                ogM.Id,
                ogR1.Id,
                revObs
            )
        );
        Assert.True(revPreview.IsSuccess);
        var rp = revPreview.Value!.Preview!;

        var justBeforeExpiry = baseNow.AddMinutes(30).AddMicroseconds(-1);
        revClock.UtcNow = justBeforeExpiry;
        revConf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "clock-rev-exp",
            sessionId,
            ogM.Id,
            rp.PreviewHash,
            rp.IssuedAtUtc,
            rp.ExpiresAtUtc,
            justBeforeExpiry,
            SourceMessageId: msgId,
            CallbackDigest: null
        );

        var expiredRev = await revRepo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "clock-rev-exp",
                sessionId,
                5,
                ogM.Id,
                ogR1.Id,
                revObs,
                rp.PreviewHash
            )
        );
        Assert.False(expiredRev.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, expiredRev.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", expiredRev.Error.Field);
        Assert.Empty(revUow.Inner.Operations);

        // 2. ChangeSelectionAsync: clock starts at 29:59.999999 and advances to 30:00.000000 during SourceMessage read -> Conflict
        var selClock = new MutableTimeProvider(baseNow);
        var selConf = new TestBrewMeasurementConfirmationContext();
        var selUow = new ClockAdvancingUnitOfWork(onMessageRead: () =>
            selClock.UtcNow = baseNow.AddMinutes(30)
        );
        SeedSession(selUow.Inner, version: 5);
        var (sOgM, sOgR1) = SeedRefractometer(selUow.Inner, 13.0m, "PostBoil", "BeforeAlcohol");
        SeedSelection(selUow.Inner, "OG", sOgM.Id);
        var selMsgId = SeedUserMessage(selUow.Inner);
        var selRepo = CreateRepo(selUow, selConf, selClock);

        var selPreview = await selRepo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "clock-sel-exp",
                sessionId,
                5,
                "OG",
                "Clear",
                sOgM.Id,
                sOgR1.Id
            )
        );
        Assert.True(selPreview.IsSuccess);
        var sp = selPreview.Value!.Preview!;

        selClock.UtcNow = justBeforeExpiry;
        selConf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "clock-sel-exp",
            sessionId,
            sOgM.Id,
            sp.PreviewHash,
            sp.IssuedAtUtc,
            sp.ExpiresAtUtc,
            justBeforeExpiry,
            SourceMessageId: selMsgId,
            CallbackDigest: null
        );

        var expiredSel = await selRepo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "clock-sel-exp",
                sessionId,
                5,
                "OG",
                "Clear",
                sOgM.Id,
                sOgR1.Id,
                sp.PreviewHash
            )
        );
        Assert.False(expiredSel.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, expiredSel.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", expiredSel.Error.Field);
        Assert.Empty(selUow.Inner.Operations);

        // 3. Server clock at 29:59.999999 + 500ns (sub-microsecond server clock truncates to 29:59.999999)
        // with ConfirmedAt strictly earlier than now -> succeeds with post-read timestamp for all rows, preserving ConfirmedAt!
        // Assign a dependent FG before Clear OG preview so we verify non-empty correction of its revision, Unavailable, reason, and post-read timestamp.
        var (selDepFgM, selDepFgR) = SeedRefractometer(
            selUow.Inner,
            6.24m,
            "Fermentation",
            "AlcoholPresent"
        );
        SeedSelection(selUow.Inner, "FG", selDepFgM.Id);
        selClock.UtcNow = baseNow;
        var selPreview2 = await selRepo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "clock-sel-ok",
                sessionId,
                5,
                "OG",
                "Clear",
                sOgM.Id,
                sOgR1.Id
            )
        );
        Assert.True(selPreview2.IsSuccess);
        var sp2 = selPreview2.Value!.Preview!;

        var earlierConfirmedAt = baseNow.AddMinutes(10);
        var postReadInstant = justBeforeExpiry;

        selUow.OnMessageRead = () => selClock.UtcNow = postReadInstant.AddTicks(5);
        selClock.UtcNow = baseNow.AddMinutes(29);
        selConf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "clock-sel-ok",
            sessionId,
            sOgM.Id,
            sp2.PreviewHash,
            sp2.IssuedAtUtc,
            sp2.ExpiresAtUtc,
            earlierConfirmedAt,
            SourceMessageId: selMsgId,
            CallbackDigest: null
        );
        var okSel = await selRepo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "clock-sel-ok",
                sessionId,
                5,
                "OG",
                "Clear",
                sOgM.Id,
                sOgR1.Id,
                sp2.PreviewHash
            )
        );
        Assert.True(okSel.IsSuccess, $"Expected success 1us before expiry: {okSel.Error}");
        Assert.Equal(postReadInstant, okSel.Value!.CommittedAt);
        Assert.Equal(postReadInstant, selUow.Inner.Operations.Single().CommittedAt);
        Assert.Equal(earlierConfirmedAt, selUow.Inner.Operations.Single().ConfirmedAt);
        Assert.Equal(
            postReadInstant,
            selUow.Inner.Audits.Single(a => a.EntityKind == "BrewMeasurement").CreatedAt
        );
        Assert.Equal(postReadInstant, selUow.Inner.Events.Single().CreatedAt);
        var clearedFgCorr = Assert.Single(okSel.Value.Corrections);
        Assert.Equal(selDepFgR.Id, clearedFgCorr.MeasurementRevisionId);
        Assert.Equal("Unavailable", clearedFgCorr.State);
        Assert.Equal("MissingSelectedOriginalGravity", clearedFgCorr.UnavailableReason);
        Assert.Equal(postReadInstant, clearedFgCorr.CreatedAt);
        Assert.All(selUow.Inner.Corrections, c => Assert.Equal(postReadInstant, c.CreatedAt));

        // 4. ReviseAsync positive case: server clock at 29:59.999999 + 500ns with ConfirmedAt strictly earlier than now
        var revDepFg = SeedRefractometer(revUow.Inner, 6.24m, "Fermentation", "AlcoholPresent");
        SeedSelection(revUow.Inner, "FG", revDepFg.Measurement.Id);
        revClock.UtcNow = baseNow;
        var revPreview2 = await revRepo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "clock-rev-ok",
                sessionId,
                5,
                ogM.Id,
                ogR1.Id,
                revObs
            )
        );
        Assert.True(revPreview2.IsSuccess);
        var rp2 = revPreview2.Value!.Preview!;
        revUow.OnMessageRead = () => revClock.UtcNow = postReadInstant.AddTicks(5);
        revClock.UtcNow = baseNow.AddMinutes(29);
        revConf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "clock-rev-ok",
            sessionId,
            ogM.Id,
            rp2.PreviewHash,
            rp2.IssuedAtUtc,
            rp2.ExpiresAtUtc,
            earlierConfirmedAt,
            SourceMessageId: msgId,
            CallbackDigest: null
        );
        var okRev = await revRepo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "clock-rev-ok",
                sessionId,
                5,
                ogM.Id,
                ogR1.Id,
                revObs,
                rp2.PreviewHash
            )
        );
        Assert.True(okRev.IsSuccess, $"Expected Revise success 1us before expiry: {okRev.Error}");
        Assert.Equal(postReadInstant, okRev.Value!.CommittedAt);
        Assert.Equal(postReadInstant, revUow.Inner.Operations.Single().CommittedAt);
        Assert.Equal(earlierConfirmedAt, revUow.Inner.Operations.Single().ConfirmedAt);
        Assert.Equal(
            postReadInstant,
            revUow.Inner.Audits.Single(a => a.EntityKind == "BrewMeasurement").CreatedAt
        );
        Assert.All(revUow.Inner.Audits, a => Assert.Equal(postReadInstant, a.CreatedAt));
        Assert.Equal(postReadInstant, revUow.Inner.Events.Single().CreatedAt);
        Assert.Equal(
            postReadInstant,
            revUow.Inner.Revisions.Single(r => r.Id == okRev.Value.RevisionId).CreatedAt
        );
        Assert.Equal(2, revUow.Inner.Corrections.Count);
        Assert.All(revUow.Inner.Corrections, c => Assert.Equal(postReadInstant, c.CreatedAt));

        // 5. Reject ConfirmedAt with 100ns remainder for BOTH commands (must NOT normalize client evidence)
        var revSubUsUow = new ClockAdvancingUnitOfWork(onMessageRead: () => { });
        var revSubUsClock = new MutableTimeProvider(baseNow.AddMinutes(15).AddTicks(5));
        var revSubUsConf = new TestBrewMeasurementConfirmationContext();
        SeedSession(revSubUsUow.Inner, version: 5);
        var (subOgM, subOgR1) = SeedRefractometer(
            revSubUsUow.Inner,
            13.0m,
            "PostBoil",
            "BeforeAlcohol"
        );
        SeedSelection(revSubUsUow.Inner, "OG", subOgM.Id);
        var subMsgId = SeedUserMessage(revSubUsUow.Inner);
        var revSubUsRepo = CreateRepo(revSubUsUow, revSubUsConf, revSubUsClock);
        revSubUsClock.UtcNow = baseNow;
        var subRevPrev = await revSubUsRepo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "clock-rev-subus",
                sessionId,
                5,
                subOgM.Id,
                subOgR1.Id,
                revObs
            )
        );
        Assert.True(subRevPrev.IsSuccess);
        var subRp = subRevPrev.Value!.Preview!;
        revSubUsClock.UtcNow = baseNow.AddMinutes(15).AddTicks(5);
        revSubUsConf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "clock-rev-subus",
            sessionId,
            subOgM.Id,
            subRp.PreviewHash,
            subRp.IssuedAtUtc,
            subRp.ExpiresAtUtc,
            earlierConfirmedAt.AddTicks(1),
            SourceMessageId: subMsgId,
            CallbackDigest: null
        );
        var badRevSubUs = await revSubUsRepo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "clock-rev-subus",
                sessionId,
                5,
                subOgM.Id,
                subOgR1.Id,
                revObs,
                subRp.PreviewHash
            )
        );
        Assert.False(badRevSubUs.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, badRevSubUs.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", badRevSubUs.Error.Field);
        Assert.Empty(revSubUsUow.Inner.Operations);

        var selSubUsUow = new ClockAdvancingUnitOfWork(onMessageRead: () => { });
        var selSubUsClock = new MutableTimeProvider(baseNow);
        var selSubUsConf = new TestBrewMeasurementConfirmationContext();
        SeedSession(selSubUsUow.Inner, version: 5);
        var (subSelOgM, subSelOgR1) = SeedRefractometer(
            selSubUsUow.Inner,
            13.0m,
            "PostBoil",
            "BeforeAlcohol"
        );
        SeedSelection(selSubUsUow.Inner, "OG", subSelOgM.Id);
        var subSelMsgId = SeedUserMessage(selSubUsUow.Inner);
        var selSubUsRepo = CreateRepo(selSubUsUow, selSubUsConf, selSubUsClock);
        var subSelPrev = await selSubUsRepo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "clock-sel-subus",
                sessionId,
                5,
                "OG",
                "Clear",
                subSelOgM.Id,
                subSelOgR1.Id
            )
        );
        Assert.True(subSelPrev.IsSuccess);
        var subSp = subSelPrev.Value!.Preview!;
        selSubUsClock.UtcNow = baseNow.AddMinutes(15).AddTicks(5);
        selSubUsConf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "clock-sel-subus",
            sessionId,
            subSelOgM.Id,
            subSp.PreviewHash,
            subSp.IssuedAtUtc,
            subSp.ExpiresAtUtc,
            earlierConfirmedAt.AddTicks(1),
            SourceMessageId: subSelMsgId,
            CallbackDigest: null
        );
        var badSelSubUs = await selSubUsRepo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "clock-sel-subus",
                sessionId,
                5,
                "OG",
                "Clear",
                subSelOgM.Id,
                subSelOgR1.Id,
                subSp.PreviewHash
            )
        );
        Assert.False(badSelSubUs.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, badSelSubUs.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", badSelSubUs.Error.Field);
        Assert.Empty(selSubUsUow.Inner.Operations);
    }

    [Fact]
    public async Task ReviseAsync_preview_hash_invalidates_when_target_revision_number_changes_without_id_or_version_change()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        var confirmation = new TestBrewMeasurementConfirmationContext();
        var clock = new MutableTimeProvider(baseNow);
        var calcId = Guid.NewGuid();
        SeedSession(uow, version: 5);
        uow.Sessions.Single().CurrentCalculationId = calcId;

        var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
        SeedSelection(uow, "OG", ogM.Id);

        var repo = CreateRepo(uow, confirmation, clock);
        var revObs = MakeRefractometerReplacement(13.2m, "PostBoil", "BeforeAlcohol");

        var preview = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "target-rev-num-bind-1",
                sessionId,
                5,
                ogM.Id,
                ogR1.Id,
                revObs
            )
        );
        Assert.True(preview.IsSuccess, $"Preview failed: {preview.Error}");
        var p = preview.Value!.Preview!;

        // Change ONLY the target revision's positive RevisionNumber without changing ID, content, or any ConcurrencyVersion
        ogR1.RevisionNumber = 2;

        confirmation.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "target-rev-num-bind-1",
            sessionId,
            ogM.Id,
            p.PreviewHash,
            p.IssuedAtUtc,
            p.ExpiresAtUtc,
            baseNow,
            SourceMessageId: null,
            CallbackDigest: Enumerable.Repeat((byte)0x33, 32).ToArray()
        );

        var staleConfirm = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "target-rev-num-bind-1",
                sessionId,
                5,
                ogM.Id,
                ogR1.Id,
                revObs,
                p.PreviewHash
            )
        );
        Assert.False(staleConfirm.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, staleConfirm.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", staleConfirm.Error.Field);
        Assert.Empty(uow.Operations);
        Assert.Empty(uow.Audits);
        Assert.Empty(uow.Events);
        Assert.Empty(uow.Corrections);
        Assert.Single(uow.Revisions);
        Assert.Equal(5, uow.Sessions.Single().ConcurrencyVersion);
        Assert.Equal(calcId, uow.Sessions.Single().CurrentCalculationId);
    }

    [Fact]
    public async Task ReviseAsync_OG_preview_hash_invalidates_on_FG_mirror_revision_and_dependency_add_remove_replace_without_session_version_bump()
    {
        var revObs = MakeRefractometerReplacement(13.2m, "PostBoil", "BeforeAlcohol");
        var calcId = Guid.NewGuid();

        // A. Mirror revision change of FG (same method, value, stage, context; different revision ID) + same selection version
        {
            var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
            var confirmation = new TestBrewMeasurementConfirmationContext();
            var clock = new MutableTimeProvider(baseNow);
            SeedSession(uow, version: 5);
            uow.Sessions.Single().CurrentCalculationId = calcId;
            var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
            var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
            SeedSelection(uow, "OG", ogM.Id);
            SeedSelection(uow, "FG", fgM.Id);
            var repo = CreateRepo(uow, confirmation, clock);

            var preview = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "dep-mirror",
                    sessionId,
                    5,
                    ogM.Id,
                    ogR1.Id,
                    revObs
                )
            );
            Assert.True(preview.IsSuccess);
            var p = preview.Value!.Preview!;

            var fgR2Id = Guid.NewGuid();
            uow.Revisions.Add(
                new MeasurementRevisionRow
                {
                    Id = fgR2Id,
                    UserId = ownerId,
                    MeasurementId = fgM.Id,
                    BrewSessionId = sessionId,
                    RevisionNumber = fgR1.RevisionNumber,
                    OperationId = Guid.NewGuid(),
                    RawValue = fgR1.RawValue,
                    RawUnit = fgR1.RawUnit,
                    Stage = fgR1.Stage,
                    Method = fgR1.Method,
                    WortCorrectionFactor = fgR1.WortCorrectionFactor,
                    ObservedOn = fgR1.ObservedOn,
                    ObservedTimeZone = fgR1.ObservedTimeZone,
                    TimePrecision = fgR1.TimePrecision,
                    FermentationContext = fgR1.FermentationContext,
                    IsVoid = false,
                    CreatedAt = baseNow,
                }
            );
            fgM.CurrentRevisionId = fgR2Id;

            confirmation.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementRevise",
                "dep-mirror",
                sessionId,
                ogM.Id,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                baseNow,
                SourceMessageId: null,
                CallbackDigest: Enumerable.Repeat((byte)0x41, 32).ToArray()
            );

            var stale = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "dep-mirror",
                    sessionId,
                    5,
                    ogM.Id,
                    ogR1.Id,
                    revObs,
                    p.PreviewHash
                )
            );
            AssertStaleConflictNoWrites(stale, uow, expectedRevisions: 3, calcId);
        }

        // B. Removal of dependent FG selection without session version bump
        {
            var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
            var confirmation = new TestBrewMeasurementConfirmationContext();
            var clock = new MutableTimeProvider(baseNow);
            SeedSession(uow, version: 5);
            uow.Sessions.Single().CurrentCalculationId = calcId;
            var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
            var (fgM, _) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
            SeedSelection(uow, "OG", ogM.Id);
            var fgSel = SeedSelection(uow, "FG", fgM.Id);
            var repo = CreateRepo(uow, confirmation, clock);

            var preview = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "dep-remove",
                    sessionId,
                    5,
                    ogM.Id,
                    ogR1.Id,
                    revObs
                )
            );
            Assert.True(preview.IsSuccess);
            var p = preview.Value!.Preview!;

            uow.Selections.Remove(fgSel);
            confirmation.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementRevise",
                "dep-remove",
                sessionId,
                ogM.Id,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                baseNow,
                SourceMessageId: null,
                CallbackDigest: Enumerable.Repeat((byte)0x42, 32).ToArray()
            );

            var stale = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "dep-remove",
                    sessionId,
                    5,
                    ogM.Id,
                    ogR1.Id,
                    revObs,
                    p.PreviewHash
                )
            );
            AssertStaleConflictNoWrites(stale, uow, expectedRevisions: 2, calcId);
        }

        // C. Appearance of dependent FG selection after preview without session version bump
        {
            var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
            var confirmation = new TestBrewMeasurementConfirmationContext();
            var clock = new MutableTimeProvider(baseNow);
            SeedSession(uow, version: 5);
            uow.Sessions.Single().CurrentCalculationId = calcId;
            var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
            var (fgM, _) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
            SeedSelection(uow, "OG", ogM.Id);
            var repo = CreateRepo(uow, confirmation, clock);

            var preview = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "dep-add",
                    sessionId,
                    5,
                    ogM.Id,
                    ogR1.Id,
                    revObs
                )
            );
            Assert.True(preview.IsSuccess);
            var p = preview.Value!.Preview!;
            Assert.DoesNotContain(
                p.Consequences,
                c => c.Contains("refractometer FG", StringComparison.OrdinalIgnoreCase)
            );

            SeedSelection(uow, "FG", fgM.Id);
            confirmation.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementRevise",
                "dep-add",
                sessionId,
                ogM.Id,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                baseNow,
                SourceMessageId: null,
                CallbackDigest: Enumerable.Repeat((byte)0x43, 32).ToArray()
            );

            var stale = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "dep-add",
                    sessionId,
                    5,
                    ogM.Id,
                    ogR1.Id,
                    revObs,
                    p.PreviewHash
                )
            );
            AssertStaleConflictNoWrites(stale, uow, expectedRevisions: 2, calcId);
        }

        // D. Replacement of dependent FG measurement on the same selection row without version bump
        {
            var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
            var confirmation = new TestBrewMeasurementConfirmationContext();
            var clock = new MutableTimeProvider(baseNow);
            SeedSession(uow, version: 5);
            uow.Sessions.Single().CurrentCalculationId = calcId;
            var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
            var (fg1M, _) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
            var (fg2M, _) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
            SeedSelection(uow, "OG", ogM.Id);
            var fgSel = SeedSelection(uow, "FG", fg1M.Id);
            var repo = CreateRepo(uow, confirmation, clock);

            var preview = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "dep-replace",
                    sessionId,
                    5,
                    ogM.Id,
                    ogR1.Id,
                    revObs
                )
            );
            Assert.True(preview.IsSuccess);
            var p = preview.Value!.Preview!;

            fgSel.MeasurementId = fg2M.Id;
            confirmation.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementRevise",
                "dep-replace",
                sessionId,
                ogM.Id,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                baseNow,
                SourceMessageId: null,
                CallbackDigest: Enumerable.Repeat((byte)0x44, 32).ToArray()
            );

            var stale = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "dep-replace",
                    sessionId,
                    5,
                    ogM.Id,
                    ogR1.Id,
                    revObs,
                    p.PreviewHash
                )
            );
            AssertStaleConflictNoWrites(stale, uow, expectedRevisions: 3, calcId);
        }
    }

    [Fact]
    public async Task ReviseAsync_rejects_void_and_incompatible_dependency_at_preview()
    {
        var ogRevObs = MakeRefractometerReplacement(13.2m, "PostBoil", "BeforeAlcohol");
        var fgRevObs = MakeRefractometerReplacement(6.1m, "Fermentation", "AlcoholPresent");

        // 1. Void FG dependency during OG preview
        {
            var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
            SeedSession(uow, version: 5);
            var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
            var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
            fgR1.IsVoid = true;
            SeedSelection(uow, "OG", ogM.Id);
            SeedSelection(uow, "FG", fgM.Id);

            var res = await CreateRepo(
                    uow,
                    new UnavailableBrewMeasurementConfirmationContext(),
                    new MutableTimeProvider(baseNow)
                )
                .ReviseAsync(
                    ownerId,
                    BrewMeasurementWriteRepositoryTests.PrepareRevise(
                        "void-fg-dep",
                        sessionId,
                        5,
                        ogM.Id,
                        ogR1.Id,
                        ogRevObs
                    )
                );
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
            Assert.Equal("Selections", res.Error.Field);
            Assert.Empty(uow.Operations);
        }

        // 2. Incompatible FG dependency (PostBoil stage) during OG preview
        {
            var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
            SeedSession(uow, version: 5);
            var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
            var (badFgM, _) = SeedRefractometer(uow, 6.24m, "PostBoil", "BeforeAlcohol");
            SeedSelection(uow, "OG", ogM.Id);
            SeedSelection(uow, "FG", badFgM.Id);

            var res = await CreateRepo(
                    uow,
                    new UnavailableBrewMeasurementConfirmationContext(),
                    new MutableTimeProvider(baseNow)
                )
                .ReviseAsync(
                    ownerId,
                    BrewMeasurementWriteRepositoryTests.PrepareRevise(
                        "incompat-fg-dep",
                        sessionId,
                        5,
                        ogM.Id,
                        ogR1.Id,
                        ogRevObs
                    )
                );
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
            Assert.Equal("Selections", res.Error.Field);
            Assert.Empty(uow.Operations);
        }

        // 3. Void OG dependency during dependent FG preview
        {
            var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
            SeedSession(uow, version: 5);
            var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
            ogR1.IsVoid = true;
            var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
            SeedSelection(uow, "OG", ogM.Id);
            SeedSelection(uow, "FG", fgM.Id);

            var res = await CreateRepo(
                    uow,
                    new UnavailableBrewMeasurementConfirmationContext(),
                    new MutableTimeProvider(baseNow)
                )
                .ReviseAsync(
                    ownerId,
                    BrewMeasurementWriteRepositoryTests.PrepareRevise(
                        "void-og-dep",
                        sessionId,
                        5,
                        fgM.Id,
                        fgR1.Id,
                        fgRevObs
                    )
                );
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
            Assert.Equal("Selections", res.Error.Field);
            Assert.Empty(uow.Operations);
        }

        // 4. Incompatible OG dependency (Fermentation stage) during dependent FG preview
        {
            var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
            SeedSession(uow, version: 5);
            var (badOgM, _) = SeedRefractometer(uow, 13.0m, "Fermentation", "BeforeAlcohol");
            var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
            SeedSelection(uow, "OG", badOgM.Id);
            SeedSelection(uow, "FG", fgM.Id);

            var res = await CreateRepo(
                    uow,
                    new UnavailableBrewMeasurementConfirmationContext(),
                    new MutableTimeProvider(baseNow)
                )
                .ReviseAsync(
                    ownerId,
                    BrewMeasurementWriteRepositoryTests.PrepareRevise(
                        "incompat-og-dep",
                        sessionId,
                        5,
                        fgM.Id,
                        fgR1.Id,
                        fgRevObs
                    )
                );
            Assert.False(res.IsSuccess);
            Assert.Equal(CommandFailureKind.InvalidData, res.Error!.Kind);
            Assert.Equal("Selections", res.Error.Field);
            Assert.Empty(uow.Operations);
        }
    }

    [Fact]
    public async Task ReviseAsync_FG_method_transitions_report_truthful_consequences_and_corrections()
    {
        // A. Dependent refractometer FG -> independent Hydrometer FG (with OG selected): no OG reference on new correction
        {
            var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
            var confirmation = new TestBrewMeasurementConfirmationContext();
            var clock = new MutableTimeProvider(baseNow);
            SeedSession(uow, version: 5);
            var (ogM, _) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
            var (fgM, fgR1) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
            var hydroDeviceId = SeedHydrometerDevice(uow);
            SeedSelection(uow, "OG", ogM.Id);
            SeedSelection(uow, "FG", fgM.Id);
            var repo = CreateRepo(uow, confirmation, clock);

            var toHydro = new BrewObservationReplacement(
                "Density",
                1.012m,
                observedDate,
                "SG",
                "Hydrometer",
                hydroDeviceId,
                "UTC",
                null,
                "Fermentation",
                null,
                "AlcoholPresent",
                20m,
                null
            );
            var preview = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "fg-to-indep",
                    sessionId,
                    5,
                    fgM.Id,
                    fgR1.Id,
                    toHydro
                )
            );
            Assert.True(preview.IsSuccess);
            var p = preview.Value!.Preview!;
            Assert.Contains(
                p.Consequences,
                c =>
                    c.Contains(
                        "no longer depends on selected OG",
                        StringComparison.OrdinalIgnoreCase
                    )
            );
            Assert.DoesNotContain(
                p.Consequences,
                c => c.Contains("using the selected OG", StringComparison.OrdinalIgnoreCase)
            );

            confirmation.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementRevise",
                "fg-to-indep",
                sessionId,
                fgM.Id,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                baseNow,
                SourceMessageId: null,
                CallbackDigest: Enumerable.Repeat((byte)0x51, 32).ToArray()
            );
            var commit = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "fg-to-indep",
                    sessionId,
                    5,
                    fgM.Id,
                    fgR1.Id,
                    toHydro,
                    p.PreviewHash
                )
            );
            Assert.True(commit.IsSuccess, $"Commit failed: {commit.Error}");
            var corr = Assert.Single(
                uow.Corrections,
                c => c.MeasurementRevisionId == commit.Value!.RevisionId
            );
            Assert.Null(corr.OriginalExtractRevisionId);
            Assert.Equal("Calculated", corr.State);
            Assert.Equal(1.012m, corr.CorrectedValue);
            Assert.Equal("SG", corr.CorrectedUnit);
        }

        // B. Independent Hydrometer FG -> dependent Refractometer FG (with NO OG selected): honest Unavailable preview & row
        {
            var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
            var confirmation = new TestBrewMeasurementConfirmationContext();
            var clock = new MutableTimeProvider(baseNow);
            SeedSession(uow, version: 5);
            var (fgM, fgR1) = SeedHydrometer(uow, 1.012m, "Fermentation", "AlcoholPresent");
            SeedSelection(uow, "FG", fgM.Id);
            var repo = CreateRepo(uow, confirmation, clock);

            var toRefract = MakeRefractometerReplacement(6.24m, "Fermentation", "AlcoholPresent");
            var preview = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "fg-to-dep-no-og",
                    sessionId,
                    5,
                    fgM.Id,
                    fgR1.Id,
                    toRefract
                )
            );
            Assert.True(preview.IsSuccess);
            var p = preview.Value!.Preview!;
            Assert.Contains(
                p.Consequences,
                c =>
                    c.Contains("No OG is currently selected", StringComparison.OrdinalIgnoreCase)
                    && c.Contains("Unavailable", StringComparison.OrdinalIgnoreCase)
            );
            Assert.DoesNotContain(
                p.Consequences,
                c => c.Contains("using the selected OG", StringComparison.OrdinalIgnoreCase)
            );

            confirmation.Current = new BrewMeasurementConfirmation(
                ownerId,
                "BrewMeasurementRevise",
                "fg-to-dep-no-og",
                sessionId,
                fgM.Id,
                p.PreviewHash,
                p.IssuedAtUtc,
                p.ExpiresAtUtc,
                baseNow,
                SourceMessageId: null,
                CallbackDigest: Enumerable.Repeat((byte)0x52, 32).ToArray()
            );
            var commit = await repo.ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "fg-to-dep-no-og",
                    sessionId,
                    5,
                    fgM.Id,
                    fgR1.Id,
                    toRefract,
                    p.PreviewHash
                )
            );
            Assert.True(commit.IsSuccess, $"Commit failed: {commit.Error}");
            var corr = Assert.Single(uow.Corrections);
            Assert.Equal("Unavailable", corr.State);
            Assert.Equal("MissingSelectedOriginalGravity", corr.UnavailableReason);
            Assert.Null(corr.OriginalExtractRevisionId);
        }
    }

    [Fact]
    public async Task ReviseAsync_independent_FG_does_not_query_unnecessary_OG()
    {
        var trackingUow = new SelectionQueryCountingUnitOfWork();
        SeedSession(trackingUow.Inner, version: 5);
        // Seed a broken OG (foreign session) to prove ReviseAsync on independent FG never queries or validates OG
        var (brokenOgM, _) = SeedRefractometer(
            trackingUow.Inner,
            13.0m,
            "PostBoil",
            "BeforeAlcohol"
        );
        brokenOgM.BrewSessionId = otherSessionId;
        SeedSelection(trackingUow.Inner, "OG", brokenOgM.Id);

        var (fgM, fgR1) = SeedHydrometer(
            trackingUow.Inner,
            1.012m,
            "Fermentation",
            "AlcoholPresent"
        );
        SeedSelection(trackingUow.Inner, "FG", fgM.Id);

        var nextHydro = new BrewObservationReplacement(
            "Density",
            1.010m,
            observedDate,
            "SG",
            "Hydrometer",
            null,
            "UTC",
            null,
            "Fermentation",
            null,
            "AlcoholPresent",
            20m,
            null
        );
        var res = await CreateRepo(
                trackingUow,
                new UnavailableBrewMeasurementConfirmationContext(),
                new MutableTimeProvider(baseNow)
            )
            .ReviseAsync(
                ownerId,
                BrewMeasurementWriteRepositoryTests.PrepareRevise(
                    "indep-fg-no-og-query",
                    sessionId,
                    5,
                    fgM.Id,
                    fgR1.Id,
                    nextHydro
                )
            );
        Assert.True(res.IsSuccess, $"Independent FG preview should ignore OG: {res.Error}");
        Assert.Equal(1, trackingUow.SelectionTableQueries);
        Assert.Contains(
            res.Value!.Preview!.Consequences,
            c => c.Contains("independently without OG", StringComparison.OrdinalIgnoreCase)
        );
    }

    [Fact]
    public async Task ChangeSelectionAsync_OG_consequences_distinguish_dependent_and_independent_FG()
    {
        // 1. Clearing OG with dependent refractometer FG -> Unavailable consequence (no IBU/efficiency)
        {
            var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
            SeedSession(uow, version: 5);
            var (ogM, ogR1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
            var (fgM, _) = SeedRefractometer(uow, 6.24m, "Fermentation", "AlcoholPresent");
            SeedSelection(uow, "OG", ogM.Id);
            SeedSelection(uow, "FG", fgM.Id);

            var preview = await CreateRepo(
                    uow,
                    new UnavailableBrewMeasurementConfirmationContext(),
                    new MutableTimeProvider(baseNow)
                )
                .ChangeSelectionAsync(
                    ownerId,
                    BrewMeasurementWriteSelectionTests.PrepareSelection(
                        "sel-og-clear-dep",
                        sessionId,
                        5,
                        "OG",
                        "Clear",
                        ogM.Id,
                        ogR1.Id
                    )
                );
            Assert.True(preview.IsSuccess);
            var consequences = preview.Value!.Preview!.Consequences;
            Assert.Contains(
                consequences,
                c =>
                    c.Contains("refractometer FG", StringComparison.OrdinalIgnoreCase)
                    && c.Contains("Unavailable", StringComparison.OrdinalIgnoreCase)
                    && c.Contains("cleared", StringComparison.OrdinalIgnoreCase)
            );
            Assert.DoesNotContain(
                consequences,
                c =>
                    c.Contains("IBU", StringComparison.OrdinalIgnoreCase)
                    || c.Contains("efficiency", StringComparison.OrdinalIgnoreCase)
            );
        }

        // 2. Clearing and replacing OG with independent Hydrometer FG -> explicitly not recalculated
        {
            var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
            SeedSession(uow, version: 5);
            var (og1M, og1R1) = SeedRefractometer(uow, 13.0m, "PostBoil", "BeforeAlcohol");
            var (og2M, og2R1) = SeedRefractometer(uow, 13.4m, "PostBoil", "BeforeAlcohol");
            var (fgM, _) = SeedHydrometer(uow, 1.012m, "Fermentation", "AlcoholPresent");
            SeedSelection(uow, "OG", og1M.Id);
            SeedSelection(uow, "FG", fgM.Id);
            var repo = CreateRepo(
                uow,
                new UnavailableBrewMeasurementConfirmationContext(),
                new MutableTimeProvider(baseNow)
            );

            var clearPrev = await repo.ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "sel-og-clear-indep",
                    sessionId,
                    5,
                    "OG",
                    "Clear",
                    og1M.Id,
                    og1R1.Id
                )
            );
            Assert.True(clearPrev.IsSuccess);
            Assert.Contains(
                clearPrev.Value!.Preview!.Consequences,
                c =>
                    c.Contains("independent method", StringComparison.OrdinalIgnoreCase)
                    && c.Contains("will not be recalculated", StringComparison.OrdinalIgnoreCase)
            );

            var replacePrev = await repo.ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "sel-og-rep-indep",
                    sessionId,
                    5,
                    "OG",
                    "Set",
                    og2M.Id,
                    og2R1.Id
                )
            );
            Assert.True(replacePrev.IsSuccess);
            Assert.Contains(
                replacePrev.Value!.Preview!.Consequences,
                c =>
                    c.Contains("independent method", StringComparison.OrdinalIgnoreCase)
                    && c.Contains("will not be recalculated", StringComparison.OrdinalIgnoreCase)
            );
        }
    }

    private static void AssertStaleConflictNoWrites(
        CommandResult<BrewBotApp.Application.BrewMeasurements.Models.Results.BrewMeasurementWriteResult> result,
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        int expectedRevisions,
        Guid expectedCalculationId
    )
    {
        Assert.False(result.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, result.Error!.Kind);
        Assert.Equal("ConfirmedPreviewHash", result.Error.Field);
        Assert.Empty(uow.Operations);
        Assert.Empty(uow.Audits);
        Assert.Empty(uow.Events);
        Assert.Empty(uow.Corrections);
        Assert.Equal(expectedRevisions, uow.Revisions.Count);
        Assert.Equal(5, uow.Sessions.Single().ConcurrencyVersion);
        Assert.Equal(expectedCalculationId, uow.Sessions.Single().CurrentCalculationId);
    }

    private static Guid SeedHydrometerDevice(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow
    )
    {
        var equipId = Guid.NewGuid();
        var deviceId = Guid.NewGuid();
        uow.Equipment.Add(
            new BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater.EquipmentRow
            {
                Id = equipId,
                UserId = ownerId,
                Name = "Test Hydrometer",
                Kind = "Measurement",
                CreatedAt = baseNow.AddDays(-5),
                UpdatedAt = baseNow.AddDays(-5),
            }
        );
        uow.Devices.Add(
            new BrewBotApp.Infrastructure.Persistence.Models.EquipmentWater.MeasurementDeviceRow
            {
                Id = deviceId,
                UserId = ownerId,
                EquipmentId = equipId,
                Kind = "Hydrometer",
                CalibrationTemperatureC = 20m,
                CreatedAt = baseNow.AddDays(-5),
                UpdatedAt = baseNow.AddDays(-5),
            }
        );
        return deviceId;
    }

    private static (BrewMeasurementRow Measurement, MeasurementRevisionRow Revision) SeedHydrometer(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        decimal sg,
        string stage,
        string context
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        var m = new BrewMeasurementRow
        {
            Id = mId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Density",
            CurrentRevisionId = rId,
            CreatedAt = baseNow.AddHours(-1),
            UpdatedAt = baseNow.AddHours(-1),
            ConcurrencyVersion = 1L,
        };
        var r = new MeasurementRevisionRow
        {
            Id = rId,
            UserId = ownerId,
            MeasurementId = mId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = Guid.NewGuid(),
            RawValue = sg,
            RawUnit = "SG",
            Stage = stage,
            Method = "Hydrometer",
            TemperatureC = 20m,
            ObservedOn = observedDate,
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = context,
            IsVoid = false,
            CreatedAt = baseNow.AddHours(-1),
        };
        uow.Measurements.Add(m);
        uow.Revisions.Add(r);
        return (m, r);
    }

    private sealed class SelectionQueryCountingUnitOfWork : IUnitOfWork
    {
        public BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork Inner { get; } =
            new();
        public int SelectionTableQueries { get; private set; }

        public IRepository<TEntity> GetRepository<TEntity>()
            where TEntity : class => this.Inner.GetRepository<TEntity>();

        public IQueryable<TEntity> GetTable<TEntity>()
            where TEntity : class
        {
            if (typeof(TEntity) == typeof(BrewMeasurementSelectionRow))
            {
                this.SelectionTableQueries++;
            }

            return this.Inner.GetTable<TEntity>();
        }

        public void Add<TEntity>(TEntity entity)
            where TEntity : class => this.Inner.Add(entity);

        public void AddRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class => this.Inner.AddRange(entities);

        public void Remove<TEntity>(TEntity entity)
            where TEntity : class => this.Inner.Remove(entity);

        public void RemoveRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class => this.Inner.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            this.Inner.SaveChangesAsync(cancellationToken);

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => this.Inner.BeginTransactionAsync(cancellationToken);

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => this.Inner.ExecuteAsync(action, cancellationToken);

        public ValueTask DisposeAsync() => this.Inner.DisposeAsync();
    }

    private static BrewMeasurementWriteRepository CreateRepo(
        IUnitOfWork uow,
        IBrewMeasurementConfirmationContext confirmation,
        TimeProvider clock
    )
    {
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        return new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmation,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            clock
        );
    }

    private static void SeedSession(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        long version
    ) => BrewMeasurementWriteRepositoryTests.SeedSession(uow, "Fermenting", version: version);

    private static (
        BrewMeasurementRow Measurement,
        MeasurementRevisionRow Revision
    ) SeedRefractometer(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        decimal brix,
        string stage,
        string context
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        var m = new BrewMeasurementRow
        {
            Id = mId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Density",
            CurrentRevisionId = rId,
            CreatedAt = baseNow.AddHours(-1),
            UpdatedAt = baseNow.AddHours(-1),
            ConcurrencyVersion = 1L,
        };
        var r = new MeasurementRevisionRow
        {
            Id = rId,
            UserId = ownerId,
            MeasurementId = mId,
            BrewSessionId = sessionId,
            RevisionNumber = 1,
            OperationId = Guid.NewGuid(),
            RawValue = brix,
            RawUnit = "Brix",
            Stage = stage,
            Method = "Refractometer",
            WortCorrectionFactor = 1.04m,
            ObservedOn = observedDate,
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = context,
            IsVoid = false,
            CreatedAt = baseNow.AddHours(-1),
        };
        uow.Measurements.Add(m);
        uow.Revisions.Add(r);
        return (m, r);
    }

    private static BrewMeasurementSelectionRow SeedSelection(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        string role,
        Guid measurementId
    )
    {
        var sel = new BrewMeasurementSelectionRow
        {
            Id = Guid.NewGuid(),
            UserId = ownerId,
            BrewSessionId = sessionId,
            Role = role,
            MeasurementId = measurementId,
            OperationId = Guid.NewGuid(),
            CreatedAt = baseNow.AddHours(-1),
            UpdatedAt = baseNow.AddHours(-1),
            ConcurrencyVersion = 1L,
        };
        uow.Selections.Add(sel);
        return sel;
    }

    private static Guid SeedUserMessage(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow
    )
    {
        var id = Guid.NewGuid();
        uow.Messages.Add(
            new ConversationMessageRow
            {
                Id = id,
                UserId = ownerId,
                ConversationId = Guid.NewGuid(),
                Role = "User",
                Kind = "Text",
                Text = "Confirm",
                BrewSessionId = sessionId,
                CreatedAt = baseNow,
            }
        );
        return id;
    }

    private static BrewObservationReplacement MakeRefractometerReplacement(
        decimal brix,
        string stage,
        string context
    ) =>
        new(
            "Density",
            brix,
            observedDate,
            "Brix",
            "Refractometer",
            null,
            "UTC",
            null,
            stage,
            null,
            context,
            null,
            null
        );

    private sealed class ClockAdvancingUnitOfWork(Action onMessageRead) : IUnitOfWork
    {
        public BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork Inner { get; } =
            new();
        public Action OnMessageRead { get; set; } = onMessageRead;

        public IRepository<TEntity> GetRepository<TEntity>()
            where TEntity : class => this.Inner.GetRepository<TEntity>();

        public IQueryable<TEntity> GetTable<TEntity>()
            where TEntity : class
        {
            if (typeof(TEntity) == typeof(ConversationMessageRow))
            {
                return (IQueryable<TEntity>)
                    (object)
                        new PostReadClockAdvancingAsyncEnumerable<ConversationMessageRow>(
                            this.Inner.Messages,
                            () => this.OnMessageRead()
                        );
            }

            return this.Inner.GetTable<TEntity>();
        }

        public void Add<TEntity>(TEntity entity)
            where TEntity : class => this.Inner.Add(entity);

        public void AddRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class => this.Inner.AddRange(entities);

        public void Remove<TEntity>(TEntity entity)
            where TEntity : class => this.Inner.Remove(entity);

        public void RemoveRange<TEntity>(IEnumerable<TEntity> entities)
            where TEntity : class => this.Inner.RemoveRange(entities);

        public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
            this.Inner.SaveChangesAsync(cancellationToken);

        public Task<IUnitOfWorkTransaction> BeginTransactionAsync(
            CancellationToken cancellationToken = default
        ) => this.Inner.BeginTransactionAsync(cancellationToken);

        public Task<T> ExecuteAsync<T>(
            Func<IUnitOfWorkScope, CancellationToken, Task<T>> action,
            CancellationToken cancellationToken = default
        ) => this.Inner.ExecuteAsync(action, cancellationToken);

        public ValueTask DisposeAsync() => this.Inner.DisposeAsync();
    }

    private sealed class PostReadClockAdvancingAsyncEnumerable<T>
        : EnumerableQuery<T>,
            IAsyncEnumerable<T>,
            IQueryable<T>
    {
        private readonly Action onAfterRead;

        public PostReadClockAdvancingAsyncEnumerable(IEnumerable<T> enumerable, Action onAfterRead)
            : base(enumerable)
        {
            this.onAfterRead = onAfterRead;
        }

        public PostReadClockAdvancingAsyncEnumerable(
            System.Linq.Expressions.Expression expression,
            Action onAfterRead
        )
            : base(expression)
        {
            this.onAfterRead = onAfterRead;
        }

        public IAsyncEnumerator<T> GetAsyncEnumerator(
            CancellationToken cancellationToken = default
        ) => new PostReadEnumerator(this.AsEnumerable().GetEnumerator(), this.onAfterRead);

        IQueryProvider IQueryable.Provider => new PostReadQueryProvider(this, this.onAfterRead);

        private sealed class PostReadEnumerator(IEnumerator<T> inner, Action onAfterRead)
            : IAsyncEnumerator<T>
        {
            private bool fired;

            public T Current => inner.Current;

            public ValueTask<bool> MoveNextAsync()
            {
                var hasNext = inner.MoveNext();
                if (!hasNext && !this.fired)
                {
                    this.fired = true;
                    onAfterRead();
                }

                return ValueTask.FromResult(hasNext);
            }

            public ValueTask DisposeAsync()
            {
                inner.Dispose();
                return ValueTask.CompletedTask;
            }
        }

        private sealed class PostReadQueryProvider(IQueryProvider inner, Action onAfterRead)
            : Microsoft.EntityFrameworkCore.Query.IAsyncQueryProvider
        {
            public IQueryable CreateQuery(System.Linq.Expressions.Expression expression)
            {
                var elemType = expression.Type.GetGenericArguments()[0];
                var enumType = typeof(PostReadClockAdvancingAsyncEnumerable<>).MakeGenericType(
                    elemType
                );
                return (IQueryable)Activator.CreateInstance(enumType, expression, onAfterRead)!;
            }

            public IQueryable<TElement> CreateQuery<TElement>(
                System.Linq.Expressions.Expression expression
            ) => new PostReadClockAdvancingAsyncEnumerable<TElement>(expression, onAfterRead);

            public object? Execute(System.Linq.Expressions.Expression expression)
            {
                var result = inner.Execute(expression);
                onAfterRead();
                return result;
            }

            public TResult Execute<TResult>(System.Linq.Expressions.Expression expression)
            {
                var result = inner.Execute<TResult>(expression);
                onAfterRead();
                return result;
            }

            public TResult ExecuteAsync<TResult>(
                System.Linq.Expressions.Expression expression,
                CancellationToken cancellationToken = default
            )
            {
                var expectedType = typeof(TResult).GetGenericArguments()[0];
                var execMethod = typeof(IQueryProvider)
                    .GetMethods()
                    .Single(m => m.Name == nameof(Execute) && m.IsGenericMethod)
                    .MakeGenericMethod(expectedType);
                var result = execMethod.Invoke(inner, [expression]);
                onAfterRead();
                var fromResult = typeof(Task)
                    .GetMethod(nameof(Task.FromResult))!
                    .MakeGenericMethod(expectedType);
                return (TResult)fromResult.Invoke(null, [result])!;
            }
        }
    }

    private sealed class MutableTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public DateTimeOffset UtcNow { get; set; } = utcNow;

        public override DateTimeOffset GetUtcNow() => this.UtcNow;
    }
}
