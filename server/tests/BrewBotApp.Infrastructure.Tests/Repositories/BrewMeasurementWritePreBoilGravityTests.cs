using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWritePreBoilGravityTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid otherOwnerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa2");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly DateTimeOffset baseNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 20);

    [Fact]
    public async Task ChangeSelectionAsync_Set_matrix_distinguishes_stored_incompatible_binding_duplicate_and_new_incompatible_target()
    {
        // A. PreBoilGravity with stored incompatible PostBoil density binding
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow, version: 5, calcId: null);
        var (badPostBoilM, badPostBoilR) = SeedRefractometer(
            uow,
            13.0m,
            1.04m,
            "PostBoil",
            "BeforeAlcohol"
        );
        var (goodPreBoilM, goodPreBoilR) = SeedRefractometer(
            uow,
            12.0m,
            1.04m,
            "PreBoil",
            "BeforeAlcohol"
        );
        var (otherBadPostBoilM, otherBadPostBoilR) = SeedRefractometer(
            uow,
            14.0m,
            1.04m,
            "PostBoil",
            "BeforeAlcohol"
        );
        uow.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PreBoilGravity",
                MeasurementId = badPostBoilM.Id,
                OperationId = Guid.NewGuid(),
                CreatedAt = baseNow.AddMinutes(-10),
                UpdatedAt = baseNow.AddMinutes(-10),
                ConcurrencyVersion = 1L,
            }
        );

        var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext(), baseNow);

        // 1. Repeated Set on stored incompatible PreBoilGravity binding -> InvalidData("Selections"), like Clear, 0 writes
        var repeatBadPbg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "matrix-pbg-repeat-bad",
                sessionId,
                5,
                "PreBoilGravity",
                "Set",
                badPostBoilM.Id,
                badPostBoilR.Id
            )
        );
        Assert.False(repeatBadPbg.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, repeatBadPbg.Error?.Kind);
        Assert.Equal("Selections", repeatBadPbg.Error?.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.True(uow.LastTransaction!.RolledBackCleanly);

        // Verify Clear on same stored incompatible binding also returns InvalidData("Selections")
        var clearBadPbg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "matrix-pbg-clear-bad",
                sessionId,
                5,
                "PreBoilGravity",
                "Clear",
                badPostBoilM.Id,
                badPostBoilR.Id
            )
        );
        Assert.False(clearBadPbg.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, clearBadPbg.Error?.Kind);
        Assert.Equal("Selections", clearBadPbg.Error?.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);

        // 2. New incompatible target for PreBoilGravity -> Conflict("Role"), 0 writes
        var newBadPbg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "matrix-pbg-new-bad",
                sessionId,
                5,
                "PreBoilGravity",
                "Set",
                otherBadPostBoilM.Id,
                otherBadPostBoilR.Id
            )
        );
        Assert.False(newBadPbg.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, newBadPbg.Error?.Kind);
        Assert.Equal("Role", newBadPbg.Error?.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);

        // 3. Compatible duplicate Set -> Conflict("MeasurementId"), 0 writes
        uow.Selections.Clear();
        uow.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "PreBoilGravity",
                MeasurementId = goodPreBoilM.Id,
                OperationId = Guid.NewGuid(),
                CreatedAt = baseNow.AddMinutes(-10),
                UpdatedAt = baseNow.AddMinutes(-10),
                ConcurrencyVersion = 1L,
            }
        );
        var dupGoodPbg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "matrix-pbg-dup-good",
                sessionId,
                5,
                "PreBoilGravity",
                "Set",
                goodPreBoilM.Id,
                goodPreBoilR.Id
            )
        );
        Assert.False(dupGoodPbg.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, dupGoodPbg.Error?.Kind);
        Assert.Equal("MeasurementId", dupGoodPbg.Error?.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);

        // B. Existing role (OG) with stored incompatible AlcoholPresent binding
        var (badOgM, badOgR) = SeedRefractometer(
            uow,
            6.5m,
            1.04m,
            "Fermentation",
            "AlcoholPresent"
        );
        var (otherBadOgM, otherBadOgR) = SeedRefractometer(
            uow,
            6.0m,
            1.04m,
            "Fermentation",
            "AlcoholPresent"
        );
        uow.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = "OG",
                MeasurementId = badOgM.Id,
                OperationId = Guid.NewGuid(),
                CreatedAt = baseNow.AddMinutes(-10),
                UpdatedAt = baseNow.AddMinutes(-10),
                ConcurrencyVersion = 1L,
            }
        );

        var repeatBadOg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "matrix-og-repeat-bad",
                sessionId,
                5,
                "OG",
                "Set",
                badOgM.Id,
                badOgR.Id
            )
        );
        Assert.False(repeatBadOg.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, repeatBadOg.Error?.Kind);
        Assert.Equal("Selections", repeatBadOg.Error?.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);

        var newBadOg = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "matrix-og-new-bad",
                sessionId,
                5,
                "OG",
                "Set",
                otherBadOgM.Id,
                otherBadOgR.Id
            )
        );
        Assert.False(newBadOg.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, newBadOg.Error?.Kind);
        Assert.Equal("Role", newBadOg.Error?.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);
    }

    [Fact]
    public async Task ChangeSelectionAsync_first_Set_selects_exact_PreBoilGravity_with_independent_corrections_and_Unavailable_allowed()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow, version: 5, calcId: Guid.NewGuid());
        var (refM, refR1) = SeedRefractometer(uow, 13.0m, 1.04m, "PreBoil", "BeforeAlcohol");
        var (hydroM, hydroR1) = SeedHydrometer(
            uow,
            1.050m,
            20m,
            20m,
            -0.002m,
            "SG",
            "PreBoil",
            "BeforeAlcohol"
        );
        var (hydroNoTempM, hydroNoTempR1) = SeedHydrometer(
            uow,
            1.049m,
            sampleTemp: null,
            calTemp: 20m,
            offset: null,
            offsetUnit: null,
            "PreBoil",
            "BeforeAlcohol"
        );
        var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext(), baseNow);

        // Same-day readings: explicit Set selects exactly refM, no confirmation needed.
        var setRef = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "pbg-set-ref",
                sessionId,
                5,
                "PreBoilGravity",
                "Set",
                refM.Id,
                refR1.Id
            )
        );
        Assert.True(setRef.IsSuccess, $"First Set failed: {setRef.Error}");
        Assert.True(setRef.Value!.Committed);
        Assert.Equal("PreBoilGravity", setRef.Value.Role);
        Assert.Equal(refM.Id, setRef.Value.MeasurementId);
        Assert.Single(setRef.Value.Corrections);
        Assert.Equal("Calculated", setRef.Value.Corrections[0].State);
        Assert.Equal(12.5m, setRef.Value.Corrections[0].CorrectedValue);
        Assert.Equal("Brix", setRef.Value.Corrections[0].CorrectedUnit);
        Assert.Null(setRef.Value.Corrections[0].OriginalExtractRevisionId);
        Assert.NotNull(uow.Sessions[0].CurrentCalculationId);
        Assert.Contains(
            uow.Calculations,
            c =>
                c.Id == uow.Sessions[0].CurrentCalculationId
                && string.Equals(c.Scope, "ActualResult", StringComparison.Ordinal)
        );
        Assert.Equal(6L, uow.Sessions[0].ConcurrencyVersion);
        var selected = Assert.Single(uow.Selections);
        Assert.Equal(refM.Id, selected.MeasurementId);
        Assert.Equal("PreBoilGravity", selected.Role);
        Assert.Equal(refR1.Id, Assert.Single(uow.Corrections).MeasurementRevisionId);
        Assert.Equal(hydroR1.Id, hydroM.CurrentRevisionId);
        Assert.Equal(hydroNoTempR1.Id, hydroNoTempM.CurrentRevisionId);

        // Verify Hydrometer offset correction (1.050 - 0.002 = 1.048 SG at 20/20°C) via explicit Set on fresh session
        var uow2 = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow2, version: 5, calcId: null);
        var (h2M, h2R) = SeedHydrometer(
            uow2,
            1.050m,
            20m,
            20m,
            -0.002m,
            "SG",
            "PreBoil",
            "BeforeAlcohol"
        );
        var setHydro = await CreateRepo(
                uow2,
                new UnavailableBrewMeasurementConfirmationContext(),
                baseNow
            )
            .ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "pbg-set-hydro",
                    sessionId,
                    5,
                    "PreBoilGravity",
                    "Set",
                    h2M.Id,
                    h2R.Id
                )
            );
        Assert.True(setHydro.IsSuccess, $"Hydro Set failed: {setHydro.Error}");
        Assert.Equal("Calculated", setHydro.Value!.Corrections[0].State);
        Assert.Equal(1.048m, setHydro.Value.Corrections[0].CorrectedValue);
        Assert.Equal("SG", setHydro.Value.Corrections[0].CorrectedUnit);
        Assert.Null(setHydro.Value.Corrections[0].OriginalExtractRevisionId);

        // Verify compatible fact with Unavailable correction (missing sample temperature) is still selectable!
        var uow3 = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow3, version: 5, calcId: null);
        var (hNoTempM, hNoTempR) = SeedHydrometer(
            uow3,
            1.049m,
            null,
            20m,
            null,
            null,
            "PreBoil",
            "BeforeAlcohol"
        );
        var setUnavail = await CreateRepo(
                uow3,
                new UnavailableBrewMeasurementConfirmationContext(),
                baseNow
            )
            .ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "pbg-set-unavail",
                    sessionId,
                    5,
                    "PreBoilGravity",
                    "Set",
                    hNoTempM.Id,
                    hNoTempR.Id
                )
            );
        Assert.True(setUnavail.IsSuccess, $"Unavailable Set failed: {setUnavail.Error}");
        Assert.Equal("Unavailable", setUnavail.Value!.Corrections[0].State);
        Assert.Null(setUnavail.Value.Corrections[0].CorrectedValue);
        Assert.NotNull(setUnavail.Value.Corrections[0].UnavailableReason);
    }

    [Fact]
    public async Task ChangeSelectionAsync_and_ReviseAsync_reject_incompatible_foreign_stale_and_corrupted_PreBoilGravity()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow, version: 5, calcId: null);
        var (postBoilM, postBoilR) = SeedRefractometer(
            uow,
            13.0m,
            1.04m,
            "PostBoil",
            "BeforeAlcohol"
        );
        var (pbgM, pbgR) = SeedRefractometer(uow, 12.5m, 1.04m, "PreBoil", "BeforeAlcohol");
        var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext(), baseNow);

        // PostBoil density cannot be assigned PreBoilGravity -> Conflict(Role)
        var badRole = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "pbg-bad-role",
                sessionId,
                5,
                "PreBoilGravity",
                "Set",
                postBoilM.Id,
                postBoilR.Id
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, badRole.Error?.Kind);
        Assert.Equal("Role", badRole.Error?.Field);

        // Foreign measurement belonging to another session -> NotFound(MeasurementId)
        var otherSessionMId = Guid.NewGuid();
        var otherSessionRId = Guid.NewGuid();
        uow.Measurements.Add(
            new BrewMeasurementRow
            {
                Id = otherSessionMId,
                UserId = ownerId,
                BrewSessionId = Guid.NewGuid(),
                Kind = "Density",
                CurrentRevisionId = otherSessionRId,
                CreatedAt = baseNow.AddHours(-1),
                UpdatedAt = baseNow.AddHours(-1),
                ConcurrencyVersion = 1L,
            }
        );
        uow.Revisions.Add(
            new MeasurementRevisionRow
            {
                Id = otherSessionRId,
                UserId = ownerId,
                MeasurementId = otherSessionMId,
                BrewSessionId = uow.Measurements[^1].BrewSessionId,
                RevisionNumber = 1,
                OperationId = Guid.NewGuid(),
                RawValue = 12.0m,
                RawUnit = "Brix",
                Stage = "PreBoil",
                Method = "Refractometer",
                WortCorrectionFactor = 1.04m,
                ObservedOn = observedDate,
                ObservedTimeZone = "UTC",
                TimePrecision = "Date",
                FermentationContext = "BeforeAlcohol",
                IsVoid = false,
                CreatedAt = baseNow.AddHours(-1),
            }
        );
        var otherSession = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "pbg-other-session",
                sessionId,
                5,
                "PreBoilGravity",
                "Set",
                otherSessionMId,
                otherSessionRId
            )
        );
        Assert.Equal(CommandFailureKind.NotFound, otherSession.Error?.Kind);
        Assert.Equal("MeasurementId", otherSession.Error?.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);

        // Foreign owner -> NotFound(BrewSessionId)
        var foreign = await repo.ChangeSelectionAsync(
            otherOwnerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "pbg-foreign",
                sessionId,
                5,
                "PreBoilGravity",
                "Set",
                pbgM.Id,
                pbgR.Id
            )
        );
        Assert.Equal(CommandFailureKind.NotFound, foreign.Error?.Kind);
        Assert.Equal("BrewSessionId", foreign.Error?.Field);

        // Stale session version -> Conflict(ExpectedSessionConcurrencyVersion)
        var staleVer = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "pbg-stale-ver",
                sessionId,
                4,
                "PreBoilGravity",
                "Set",
                pbgM.Id,
                pbgR.Id
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, staleVer.Error?.Kind);
        Assert.Equal("ExpectedSessionConcurrencyVersion", staleVer.Error?.Field);

        // Stale revision -> Conflict(ExpectedCurrentRevisionId)
        var staleRev = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "pbg-stale-rev",
                sessionId,
                5,
                "PreBoilGravity",
                "Set",
                pbgM.Id,
                Guid.NewGuid()
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, staleRev.Error?.Kind);
        Assert.Equal("ExpectedCurrentRevisionId", staleRev.Error?.Field);
        Assert.Equal(0, uow.SaveChangesCallCount);

        // Select pbgM, then attempt incompatible Revise (PostBoil) -> Conflict(Selections)
        var okSet = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "pbg-ok-set",
                sessionId,
                5,
                "PreBoilGravity",
                "Set",
                pbgM.Id,
                pbgR.Id
            )
        );
        Assert.True(okSet.IsSuccess);
        var savesAfterSet = uow.SaveChangesCallCount;
        var badProposed = new BrewObservationReplacement(
            "Density",
            12.8m,
            observedDate,
            "Brix",
            "Refractometer",
            null,
            "UTC",
            null,
            "PostBoil",
            null,
            "BeforeAlcohol",
            null,
            null
        );
        var incompatRev = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "pbg-rev-bad",
                sessionId,
                6,
                pbgM.Id,
                pbgR.Id,
                badProposed
            )
        );
        Assert.Equal(CommandFailureKind.Conflict, incompatRev.Error?.Kind);
        Assert.Equal("Selections", incompatRev.Error?.Field);

        // Corrupted existing binding -> InvalidData(Selections)
        pbgR.Stage = "PostBoil";
        var validProposed = badProposed with { Stage = "PreBoil" };
        var corruptExisting = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "pbg-rev-corrupt",
                sessionId,
                6,
                pbgM.Id,
                pbgR.Id,
                validProposed
            )
        );
        Assert.Equal(CommandFailureKind.InvalidData, corruptExisting.Error?.Kind);
        Assert.Equal("Selections", corruptExisting.Error?.Field);
        Assert.Equal(savesAfterSet, uow.SaveChangesCallCount);
    }

    [Fact]
    public async Task Replace_clear_and_Revise_PreBoilGravity_require_confirmation_replace_calculation_preserving_history_and_replay_cleanly()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow, version: 5, calcId: null);
        var (pbg1M, pbg1R1) = SeedRefractometer(uow, 13.0m, 1.04m, "PreBoil", "BeforeAlcohol");
        var (pbg2M, pbg2R1) = SeedRefractometer(uow, 12.74m, 1.04m, "PreBoil", "BeforeAlcohol");
        var conf = new TestBrewMeasurementConfirmationContext();
        var repo = CreateRepo(uow, conf, baseNow);

        // 1. Initial Set (v5 -> v6) creates a real ActualResult with real CalculationMeasurementInputRow
        var s1 = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "pbg-s1",
                sessionId,
                5,
                "PreBoilGravity",
                "Set",
                pbg1M.Id,
                pbg1R1.Id
            )
        );
        Assert.True(s1.IsSuccess);
        var calcId = uow.Sessions[0].CurrentCalculationId!.Value;
        var calc1 = uow.Calculations.Single(c => c.Id == calcId);
        Assert.Equal("ActualResult", calc1.Scope);
        var calc1Input = Assert.Single(
            uow.CalculationMeasurementInputs,
            i => i.CalculationId == calcId && i.Role == "PreBoilGravity"
        );
        Assert.Equal(pbg1R1.Id, calc1Input.MeasurementRevisionId);

        var savesBeforeReplacePreview = uow.SaveChangesCallCount;
        // 2. Replace preview (no writes, Tinseth IBU consequences) -> confirm (v6 -> v7)
        var repPrev = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "pbg-rep",
                sessionId,
                6,
                "PreBoilGravity",
                "Set",
                pbg2M.Id,
                pbg2R1.Id
            )
        );
        Assert.True(repPrev.IsSuccess && !repPrev.Value!.Committed);
        Assert.Contains(
            repPrev.Value!.Preview!.Consequences,
            c => c.Contains("Tinseth IBU", StringComparison.OrdinalIgnoreCase)
        );
        Assert.Equal(calcId, uow.Sessions[0].CurrentCalculationId);
        Assert.Equal(savesBeforeReplacePreview, uow.SaveChangesCallCount);

        // Expired preview at exact 30:00 boundary fails closed
        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "pbg-rep",
            sessionId,
            pbg2M.Id,
            repPrev.Value.Preview.PreviewHash,
            repPrev.Value.Preview.IssuedAtUtc,
            repPrev.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x91, 32).ToArray()
        );
        var repExpired = await CreateRepo(uow, conf, repPrev.Value.Preview.ExpiresAtUtc)
            .ChangeSelectionAsync(
                ownerId,
                BrewMeasurementWriteSelectionTests.PrepareSelection(
                    "pbg-rep",
                    sessionId,
                    6,
                    "PreBoilGravity",
                    "Set",
                    pbg2M.Id,
                    pbg2R1.Id,
                    repPrev.Value.Preview.PreviewHash
                )
            );
        Assert.Equal(CommandFailureKind.Conflict, repExpired.Error?.Kind);
        Assert.Equal("ConfirmedPreviewHash", repExpired.Error?.Field);
        Assert.Equal(savesBeforeReplacePreview, uow.SaveChangesCallCount);

        // Unconfirmed hash fails closed
        conf.Current = null;
        var noConf = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "pbg-rep",
                sessionId,
                6,
                "PreBoilGravity",
                "Set",
                pbg2M.Id,
                pbg2R1.Id,
                repPrev.Value.Preview.PreviewHash
            )
        );
        Assert.Equal(CommandFailureKind.PermissionDenied, noConf.Error?.Kind);

        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "pbg-rep",
            sessionId,
            pbg2M.Id,
            repPrev.Value.Preview.PreviewHash,
            repPrev.Value.Preview.IssuedAtUtc,
            repPrev.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x91, 32).ToArray()
        );
        var repCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "pbg-rep",
            sessionId,
            6,
            "PreBoilGravity",
            "Set",
            pbg2M.Id,
            pbg2R1.Id,
            repPrev.Value.Preview.PreviewHash
        );
        var repOk = await repo.ChangeSelectionAsync(ownerId, repCmd);
        Assert.True(repOk.IsSuccess && repOk.Value!.Committed);
        var calcAfterReplaceId = uow.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(calcId, calcAfterReplaceId);
        var calcAfterReplace = uow.Calculations.Single(c => c.Id == calcAfterReplaceId);
        Assert.Equal("ActualResult", calcAfterReplace.Scope);
        var calcAfterReplaceInput = Assert.Single(
            uow.CalculationMeasurementInputs,
            i => i.CalculationId == calcAfterReplaceId && i.Role == "PreBoilGravity"
        );
        Assert.Equal(pbg2R1.Id, calcAfterReplaceInput.MeasurementRevisionId);
        var savedCalcAfterReplace = (
            calcAfterReplace.Id,
            calcAfterReplace.Scope,
            calcAfterReplace.SessionVersion,
            calcAfterReplace.Ibu
        );
        var savedInputAfterReplace = (
            calcAfterReplaceInput.Id,
            calcAfterReplaceInput.CalculationId,
            calcAfterReplaceInput.MeasurementRevisionId,
            calcAfterReplaceInput.CorrectionId
        );
        var pbg2R1CorrBeforeRevise = uow.Corrections.Single(c =>
            c.MeasurementRevisionId == pbg2R1.Id
        );
        var savedPbg2R1Corr = (
            pbg2R1CorrBeforeRevise.Id,
            pbg2R1CorrBeforeRevise.State,
            pbg2R1CorrBeforeRevise.CorrectedValue,
            pbg2R1CorrBeforeRevise.CorrectedUnit
        );
        Assert.Single(
            uow.Audits,
            a => a.OperationId == repOk.Value.OperationId && a.EntityKind == "MeasurementCorrection"
        );
        Assert.Equal(7L, uow.Sessions[0].ConcurrencyVersion);

        // 3. Revise selected PreBoilGravity (R1 -> R2, v7 -> v8) WITHOUT resetting CurrentCalculationId to old calcId
        conf.Current = null;
        var revObs = new BrewObservationReplacement(
            "Density",
            12.48m,
            observedDate,
            "Brix",
            "Refractometer",
            null,
            "UTC",
            null,
            "PreBoil",
            null,
            "BeforeAlcohol",
            null,
            "Corrected pre-boil"
        );
        var revPrev = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "pbg-rev",
                sessionId,
                7,
                pbg2M.Id,
                pbg2R1.Id,
                revObs
            )
        );
        Assert.True(revPrev.IsSuccess && !revPrev.Value!.Committed);
        Assert.Contains("PreBoilGravity", revPrev.Value!.Preview!.AffectedRoles);
        Assert.Contains(
            revPrev.Value.Preview.Consequences,
            c => c.Contains("Tinseth IBU", StringComparison.OrdinalIgnoreCase)
        );

        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "pbg-rev",
            sessionId,
            pbg2M.Id,
            revPrev.Value.Preview.PreviewHash,
            revPrev.Value.Preview.IssuedAtUtc,
            revPrev.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x92, 32).ToArray()
        );
        var revCmd = BrewMeasurementWriteRepositoryTests.PrepareRevise(
            "pbg-rev",
            sessionId,
            7,
            pbg2M.Id,
            pbg2R1.Id,
            revObs,
            revPrev.Value.Preview.PreviewHash
        );
        var revOk = await repo.ReviseAsync(ownerId, revCmd);
        Assert.True(revOk.IsSuccess && revOk.Value!.Committed);
        Assert.Equal(2, revOk.Value.RevisionNumber);
        Assert.Equal(8L, uow.Sessions[0].ConcurrencyVersion);
        var calcAfterReviseId = uow.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(calcAfterReplaceId, calcAfterReviseId);
        var calcAfterRevise = uow.Calculations.Single(c => c.Id == calcAfterReviseId);
        Assert.Equal("ActualResult", calcAfterRevise.Scope);
        var calcAfterReviseInput = Assert.Single(
            uow.CalculationMeasurementInputs,
            i => i.CalculationId == calcAfterReviseId && i.Role == "PreBoilGravity"
        );
        Assert.Equal(revOk.Value.RevisionId!.Value, calcAfterReviseInput.MeasurementRevisionId);
        var pbg2R2CorrBeforeClear = uow.Corrections.Single(c =>
            c.MeasurementRevisionId == revOk.Value.RevisionId.Value
        );
        Assert.Equal(pbg2R2CorrBeforeClear.Id, calcAfterReviseInput.CorrectionId);
        var savedCalcAfterRevise = (
            calcAfterRevise.Id,
            calcAfterRevise.Scope,
            calcAfterRevise.SessionVersion,
            calcAfterRevise.Ibu
        );
        var savedInputAfterRevise = (
            calcAfterReviseInput.Id,
            calcAfterReviseInput.CalculationId,
            calcAfterReviseInput.MeasurementRevisionId,
            calcAfterReviseInput.CorrectionId
        );
        var savedPbg2R2Corr = (
            pbg2R2CorrBeforeClear.Id,
            pbg2R2CorrBeforeClear.MeasurementRevisionId,
            pbg2R2CorrBeforeClear.State,
            pbg2R2CorrBeforeClear.CorrectedValue,
            pbg2R2CorrBeforeClear.CorrectedUnit
        );

        static void AssertActualResultPreserved(
            BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork unitOfWork,
            (Guid Id, string Scope, long? SessionVersion, decimal? Ibu) expectedCalc,
            (
                Guid Id,
                Guid CalculationId,
                Guid MeasurementRevisionId,
                Guid? CorrectionId
            ) expectedInput,
            (
                Guid Id,
                Guid MeasurementRevisionId,
                string State,
                decimal? CorrectedValue,
                string? CorrectedUnit
            ) expectedCorr
        )
        {
            var calc = unitOfWork.Calculations.Single(c => c.Id == expectedCalc.Id);
            Assert.Equal(expectedCalc, (calc.Id, calc.Scope, calc.SessionVersion, calc.Ibu));
            var input = unitOfWork.CalculationMeasurementInputs.Single(i =>
                i.CalculationId == expectedCalc.Id && i.Role == "PreBoilGravity"
            );
            Assert.Equal(
                expectedInput,
                (input.Id, input.CalculationId, input.MeasurementRevisionId, input.CorrectionId)
            );
            var corr = unitOfWork.Corrections.Single(c => c.Id == expectedCorr.Id);
            Assert.Equal(expectedCorr.Id, input.CorrectionId);
            Assert.Equal(expectedCorr.MeasurementRevisionId, input.MeasurementRevisionId);
            Assert.Equal(
                expectedCorr,
                (
                    corr.Id,
                    corr.MeasurementRevisionId,
                    corr.State,
                    corr.CorrectedValue,
                    corr.CorrectedUnit
                )
            );
        }

        var savedPbg2R1CorrWithRev = (
            savedPbg2R1Corr.Id,
            pbg2R1.Id,
            savedPbg2R1Corr.State,
            savedPbg2R1Corr.CorrectedValue,
            savedPbg2R1Corr.CorrectedUnit
        );
        Assert.Equal(savedPbg2R1Corr.Id, savedInputAfterReplace.CorrectionId);

        // Verify previous ActualResult (Replace), its CalculationMeasurementInputRow, and previous correction are preserved intact
        AssertActualResultPreserved(
            uow,
            savedCalcAfterReplace,
            savedInputAfterReplace,
            savedPbg2R1CorrWithRev
        );
        Assert.Equal(pbg2M.Id, uow.Selections.Single().MeasurementId);
        Assert.Single(uow.Corrections, c => c.MeasurementRevisionId == pbg2R1.Id);
        var revPbgCorr = Assert.Single(
            uow.Corrections,
            c => c.MeasurementRevisionId == revOk.Value.RevisionId
        );
        var revPbgLink = Assert.Single(
            uow.Audits,
            a => a.OperationId == revOk.Value.OperationId && a.EntityKind == "MeasurementCorrection"
        );
        Assert.Equal(revPbgCorr.Id, revPbgLink.EntityId);
        Assert.Equal(BrewMeasurementCorrectionAuditLinks.CreatedAction, revPbgLink.Action);
        Assert.Null(revPbgLink.Details);

        // 4. Clear PreBoilGravity (v8 -> v9, 0 links, IBU unavailable consequence)
        conf.Current = null;
        var clrPrev = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "pbg-clr",
                sessionId,
                8,
                "PreBoilGravity",
                "Clear",
                pbg2M.Id,
                revOk.Value.RevisionId!.Value
            )
        );
        Assert.True(clrPrev.IsSuccess && !clrPrev.Value!.Committed);
        Assert.Contains(
            clrPrev.Value!.Preview!.Consequences,
            c =>
                c.Contains("IBU", StringComparison.OrdinalIgnoreCase)
                && c.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
        );

        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "pbg-clr",
            sessionId,
            pbg2M.Id,
            clrPrev.Value.Preview.PreviewHash,
            clrPrev.Value.Preview.IssuedAtUtc,
            clrPrev.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x93, 32).ToArray()
        );
        var clrCmd = BrewMeasurementWriteSelectionTests.PrepareSelection(
            "pbg-clr",
            sessionId,
            8,
            "PreBoilGravity",
            "Clear",
            pbg2M.Id,
            revOk.Value.RevisionId.Value,
            clrPrev.Value.Preview.PreviewHash
        );
        var clrOk = await repo.ChangeSelectionAsync(ownerId, clrCmd);
        Assert.True(clrOk.IsSuccess && clrOk.Value!.Committed);
        Assert.Equal(9L, uow.Sessions[0].ConcurrencyVersion);
        Assert.Empty(uow.Selections);
        Assert.DoesNotContain(
            uow.Audits,
            a => a.OperationId == clrOk.Value.OperationId && a.EntityKind == "MeasurementCorrection"
        );

        // Immediately after Clear: verify NEW ActualResult by pointer, NO PreBoilGravity input, and BOTH previous results preserved
        var calcAfterClearId = uow.Sessions[0].CurrentCalculationId!.Value;
        Assert.NotEqual(calcAfterReplaceId, calcAfterClearId);
        Assert.NotEqual(calcAfterReviseId, calcAfterClearId);
        var calcAfterClear = uow.Calculations.Single(c => c.Id == calcAfterClearId);
        Assert.Equal("ActualResult", calcAfterClear.Scope);
        Assert.Equal(9L, calcAfterClear.SessionVersion);
        Assert.DoesNotContain(
            uow.CalculationMeasurementInputs,
            i => i.CalculationId == calcAfterClearId && i.Role == "PreBoilGravity"
        );
        AssertActualResultPreserved(
            uow,
            savedCalcAfterReplace,
            savedInputAfterReplace,
            savedPbg2R1CorrWithRev
        );
        AssertActualResultPreserved(
            uow,
            savedCalcAfterRevise,
            savedInputAfterRevise,
            savedPbg2R2Corr
        );

        // 5. Idempotent replay of replace, revise, and clear after expiry & subsequent changes (zero writes)
        var savesBeforeReplay = uow.SaveChangesCallCount;
        conf.Current = null;
        var expiredRepo = CreateRepo(
            uow,
            new UnavailableBrewMeasurementConfirmationContext(),
            baseNow.AddDays(5)
        );
        var repReplay = await expiredRepo.ChangeSelectionAsync(ownerId, repCmd);
        var revReplay = await expiredRepo.ReviseAsync(ownerId, revCmd);
        var clrReplay = await expiredRepo.ChangeSelectionAsync(ownerId, clrCmd);
        Assert.True(repReplay.IsSuccess && repReplay.Value!.WasReplayed);
        Assert.True(revReplay.IsSuccess && revReplay.Value!.WasReplayed);
        Assert.True(clrReplay.IsSuccess && clrReplay.Value!.WasReplayed);
        Assert.Equal(repOk.Value.OperationId, repReplay.Value.OperationId);
        Assert.Equal(revOk.Value.RevisionId, revReplay.Value.RevisionId);
        Assert.Equal(clrOk.Value.OperationId, clrReplay.Value.OperationId);
        Assert.Equal(savesBeforeReplay, uow.SaveChangesCallCount);
    }

    [Fact]
    public async Task PostBoilVolume_previews_explain_Tinseth_IBU_and_PreBoilGravity_does_not_touch_OG_or_FG()
    {
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow, version: 5, calcId: Guid.NewGuid());
        var (ogM, ogR) = SeedRefractometer(uow, 13.0m, 1.04m, "PostBoil", "BeforeAlcohol");
        var (fgM, fgR) = SeedRefractometer(uow, 6.5m, 1.04m, "Fermentation", "AlcoholPresent");
        var (pbv1M, pbv1R) = SeedVolume(uow, 20m, "PostBoil");
        var (pbv2M, pbv2R) = SeedVolume(uow, 21m, "PostBoil");
        var (pbgM, pbgR) = SeedRefractometer(uow, 12.5m, 1.04m, "PreBoil", "BeforeAlcohol");
        var repo = CreateRepo(uow, new UnavailableBrewMeasurementConfirmationContext(), baseNow);

        Assert.True(
            (
                await repo.ChangeSelectionAsync(
                    ownerId,
                    BrewMeasurementWriteSelectionTests.PrepareSelection(
                        "s-og",
                        sessionId,
                        5,
                        "OG",
                        "Set",
                        ogM.Id,
                        ogR.Id
                    )
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await repo.ChangeSelectionAsync(
                    ownerId,
                    BrewMeasurementWriteSelectionTests.PrepareSelection(
                        "s-fg",
                        sessionId,
                        6,
                        "FG",
                        "Set",
                        fgM.Id,
                        fgR.Id
                    )
                )
            ).IsSuccess
        );
        Assert.True(
            (
                await repo.ChangeSelectionAsync(
                    ownerId,
                    BrewMeasurementWriteSelectionTests.PrepareSelection(
                        "s-pbv",
                        sessionId,
                        7,
                        "PostBoilVolume",
                        "Set",
                        pbv1M.Id,
                        pbv1R.Id
                    )
                )
            ).IsSuccess
        );

        var fgCorrectionsBeforePbg = uow.Corrections.Count(c => c.MeasurementRevisionId == fgR.Id);
        var ogCorrectionsBeforePbg = uow.Corrections.Count(c => c.MeasurementRevisionId == ogR.Id);
        Assert.True(
            (
                await repo.ChangeSelectionAsync(
                    ownerId,
                    BrewMeasurementWriteSelectionTests.PrepareSelection(
                        "s-pbg",
                        sessionId,
                        8,
                        "PreBoilGravity",
                        "Set",
                        pbgM.Id,
                        pbgR.Id
                    )
                )
            ).IsSuccess
        );
        Assert.Equal(
            fgCorrectionsBeforePbg,
            uow.Corrections.Count(c => c.MeasurementRevisionId == fgR.Id)
        );
        Assert.Equal(
            ogCorrectionsBeforePbg,
            uow.Corrections.Count(c => c.MeasurementRevisionId == ogR.Id)
        );

        var pbvRepPrev = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "s-pbv-rep",
                sessionId,
                9,
                "PostBoilVolume",
                "Set",
                pbv2M.Id,
                pbv2R.Id
            )
        );
        Assert.True(pbvRepPrev.IsSuccess && !pbvRepPrev.Value!.Committed);
        Assert.Contains(
            pbvRepPrev.Value!.Preview!.Consequences,
            c => c.Contains("Tinseth IBU", StringComparison.OrdinalIgnoreCase)
        );

        var pbvClrPrev = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "s-pbv-clr",
                sessionId,
                9,
                "PostBoilVolume",
                "Clear",
                pbv1M.Id,
                pbv1R.Id
            )
        );
        Assert.True(pbvClrPrev.IsSuccess && !pbvClrPrev.Value!.Committed);
        Assert.Contains(
            pbvClrPrev.Value!.Preview!.Consequences,
            c =>
                c.Contains("IBU", StringComparison.OrdinalIgnoreCase)
                && c.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
        );

        var pbvRevPrev = await repo.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "s-pbv-rev",
                sessionId,
                9,
                pbv1M.Id,
                pbv1R.Id,
                new BrewObservationReplacement(
                    "Volume",
                    20.5m,
                    observedDate,
                    "L",
                    "Volumetric",
                    null,
                    "UTC",
                    null,
                    "PostBoil",
                    null,
                    "Unknown",
                    null,
                    null
                )
            )
        );
        Assert.True(pbvRevPrev.IsSuccess && !pbvRevPrev.Value!.Committed);
        Assert.Contains(
            pbvRevPrev.Value!.Preview!.Consequences,
            c => c.Contains("Tinseth IBU", StringComparison.OrdinalIgnoreCase)
        );
    }

    private static (BrewMeasurementRow M, MeasurementRevisionRow R) SeedVolume(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        decimal liters,
        string stage
    )
    {
        var mId = Guid.NewGuid();
        var rId = Guid.NewGuid();
        var m = new BrewMeasurementRow
        {
            Id = mId,
            UserId = ownerId,
            BrewSessionId = sessionId,
            Kind = "Volume",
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
            RawValue = liters,
            RawUnit = "L",
            Stage = stage,
            Method = "Volumetric",
            ObservedOn = observedDate,
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = "Unknown",
            IsVoid = false,
            CreatedAt = baseNow.AddHours(-1),
        };
        uow.Measurements.Add(m);
        uow.Revisions.Add(r);
        return (m, r);
    }

    private static BrewMeasurementWriteRepository CreateRepo(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        IBrewMeasurementConfirmationContext conf,
        DateTimeOffset now
    )
    {
        var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(now);
        return new(
            uow,
            db,
            conf,
            BrewMeasurementWriteRepositoryTests.CreateRealCorrectionService(),
            BrewMeasurementWriteRepositoryTests.CreateRealAutoRecalculator(uow, db),
            new BrewMeasurementWriteRepositoryTests.FixedTimeProvider(now)
        );
    }

    private static void SeedSession(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        long version,
        Guid? calcId
    ) =>
        BrewMeasurementWriteRepositoryTests.SeedSession(
            uow,
            "Brewing",
            version: version,
            currentCalculationId: calcId
        );

    private static (BrewMeasurementRow M, MeasurementRevisionRow R) SeedRefractometer(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        decimal brix,
        decimal wcf,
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
            WortCorrectionFactor = wcf,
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

    private static (BrewMeasurementRow M, MeasurementRevisionRow R) SeedHydrometer(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        decimal sg,
        decimal? sampleTemp,
        decimal? calTemp,
        decimal? offset,
        string? offsetUnit,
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
            TemperatureC = sampleTemp,
            CalibrationTemperatureC = calTemp,
            InstrumentOffset = offset,
            InstrumentOffsetUnit = offsetUnit,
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
}
