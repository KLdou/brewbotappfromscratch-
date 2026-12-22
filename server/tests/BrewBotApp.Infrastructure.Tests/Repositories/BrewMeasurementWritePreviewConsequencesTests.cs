using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;
using BrewBotApp.BrewingCalculations.Measurements;
using BrewBotApp.BrewingCalculations.Recipes;
using BrewBotApp.BrewingCalculations.Units;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;
using BrewBotApp.Infrastructure.Repositories;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

public sealed class BrewMeasurementWritePreviewConsequencesTests
{
    private static readonly Guid ownerId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaa1");
    private static readonly Guid sessionId = Guid.Parse("88888888-8888-8888-8888-888888888801");
    private static readonly Guid planId = Guid.Parse("77777777-7777-7777-7777-777777777701");
    private static readonly Guid planRevisionId = Guid.Parse(
        "66666666-6666-6666-6666-666666666601"
    );
    private static readonly DateTimeOffset baseNow = new(2026, 12, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly observedDate = new(2026, 12, 20);

    private static bool IsConditionalDependentFgMessage(string message) =>
        message.Contains("attempt", StringComparison.OrdinalIgnoreCase)
        && message.Contains("Unavailable", StringComparison.Ordinal)
        && message.Contains("FG inputs", StringComparison.OrdinalIgnoreCase);

    private static void AssertUnchangedNoWrites(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        BrewMeasurementRow measurement,
        Guid expectedRevisionId,
        long expectedSessionVersion,
        long expectedMeasurementVersion,
        Guid? expectedCalcId
    )
    {
        Assert.Equal(expectedSessionVersion, uow.Sessions[0].ConcurrencyVersion);
        Assert.Equal(expectedCalcId, uow.Sessions[0].CurrentCalculationId);
        Assert.Equal(expectedMeasurementVersion, measurement.ConcurrencyVersion);
        Assert.Equal(expectedRevisionId, measurement.CurrentRevisionId);
        Assert.Single(uow.Revisions);
        Assert.Empty(uow.Operations);
        Assert.Empty(uow.Audits);
        Assert.Empty(uow.Events);
        Assert.Empty(uow.Corrections);
        Assert.Empty(uow.Calculations);
        Assert.Empty(uow.CalculationMeasurementInputs);
        Assert.Equal(0, uow.SaveChangesCallCount);
        Assert.NotNull(uow.LastTransaction);
        Assert.False(uow.LastTransaction.Committed);
        Assert.True(uow.LastTransaction.RolledBackCleanly);
    }

    [Fact]
    public async Task ReviseAsync_checks_all_current_selected_roles_for_InvalidData_before_Conflict_on_proposed_observation()
    {
        // Case 1: Density at Fermentation/AlcoholPresent bound to FG (compatible, sorted 1st) and OG (incompatible, sorted 2nd);
        // proposed is PostBoil/BeforeAlcohol (incompatible with FG!).
        // Current OG corruption MUST return InvalidData("Selections"), not Conflict("Selections").
        var uow1 = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow1, version: 5, calcId: null);
        var (m1, r1) = SeedRefractometer(
            uow1,
            6.24m,
            "Brix",
            1.04m,
            "Fermentation",
            "AlcoholPresent"
        );
        SeedSelection(uow1, "FG", m1.Id);
        SeedSelection(uow1, "OG", m1.Id);

        using var db1 = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo1 = CreateRepo(uow1, db1, new UnavailableBrewMeasurementConfirmationContext());
        var proposedPostBoil = new BrewObservationReplacement(
            "Density",
            13.0m,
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

        var res1 = await repo1.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "prio-fg-then-og",
                sessionId,
                5,
                m1.Id,
                r1.Id,
                proposedPostBoil
            )
        );
        Assert.False(res1.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res1.Error?.Kind);
        Assert.Equal("Selections", res1.Error?.Field);
        AssertUnchangedNoWrites(uow1, m1, r1.Id, 5L, 1L, null);

        // Case 2 (true mirror): Density at PostBoil/BeforeAlcohol bound to FG (incompatible, sorted 1st) and OG (compatible, sorted 2nd);
        // proposed is Fermentation/AlcoholPresent (compatible with FG, incompatible with OG).
        // Must return InvalidData("Selections") with zero writes.
        var uow2 = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow2, version: 5, calcId: null);
        var (m2, r2) = SeedRefractometer(uow2, 13.0m, "Brix", 1.04m, "PostBoil", "BeforeAlcohol");
        SeedSelection(uow2, "FG", m2.Id);
        SeedSelection(uow2, "OG", m2.Id);

        using var db2 = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo2 = CreateRepo(uow2, db2, new UnavailableBrewMeasurementConfirmationContext());
        var proposedFerment = proposedPostBoil with
        {
            Stage = "Fermentation",
            FermentationContext = "AlcoholPresent",
        };
        var res2 = await repo2.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "prio-mirror-fg-incompatible-og-compatible",
                sessionId,
                5,
                m2.Id,
                r2.Id,
                proposedFerment
            )
        );
        Assert.False(res2.IsSuccess);
        Assert.Equal(CommandFailureKind.InvalidData, res2.Error?.Kind);
        Assert.Equal("Selections", res2.Error?.Field);
        AssertUnchangedNoWrites(uow2, m2, r2.Id, 5L, 1L, null);

        // Case 3: All current roles valid, proposed incompatible -> Conflict("Selections"), 0 writes
        var uow3 = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow3, version: 5, calcId: null);
        var (m3, r3) = SeedRefractometer(uow3, 13.0m, "Brix", 1.04m, "PostBoil", "BeforeAlcohol");
        SeedSelection(uow3, "OG", m3.Id);

        using var db3 = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo3 = CreateRepo(uow3, db3, new UnavailableBrewMeasurementConfirmationContext());
        var res3 = await repo3.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "prio-valid-current-bad-proposed",
                sessionId,
                5,
                m3.Id,
                r3.Id,
                proposedFerment
            )
        );
        Assert.False(res3.IsSuccess);
        Assert.Equal(CommandFailureKind.Conflict, res3.Error?.Kind);
        Assert.Equal("Selections", res3.Error?.Field);
        AssertUnchangedNoWrites(uow3, m3, r3.Id, 5L, 1L, null);
    }

    [Fact]
    public async Task Preview_to_confirm_chains_match_actual_FG_Unavailable_precedence_and_preserve_previous_ActualResult()
    {
        // Negative control: exact old unconditional phrases from 88c44e1 must NOT satisfy IsConditionalDependentFgMessage
        Assert.False(
            IsConditionalDependentFgMessage(
                "Newly selected refractometer FG correction will be calculated using the selected OG (or marked Unavailable if the OG correction is unavailable)."
            )
        );
        Assert.False(
            IsConditionalDependentFgMessage(
                "Revised refractometer FG correction will be recalculated using the selected OG (or marked Unavailable if the OG correction is unavailable)."
            )
        );
        Assert.False(
            IsConditionalDependentFgMessage(
                "Selected dependent refractometer FG correction will be recalculated using the revised OG (or marked Unavailable if the revised OG correction is unavailable)."
            )
        );
        Assert.False(
            IsConditionalDependentFgMessage(
                "Selected dependent refractometer FG correction will be recalculated using the newly selected OG (or marked Unavailable if the OG correction is unavailable)."
            )
        );

        // A1. Set FG refractometer AlcoholPresent with raw SG + valid OG -> Unavailable(RefractometerRequiresRawBrix), OriginalExtractRevisionId = null
        var uow = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        var initialCalcId = Guid.NewGuid();
        SeedSession(uow, version: 5, calcId: initialCalcId);
        var (ogM, ogR) = SeedRefractometer(uow, 13.0m, "Brix", 1.04m, "PostBoil", "BeforeAlcohol");
        var (fgOldM, fgOldR) = SeedRefractometer(
            uow,
            6.24m,
            "Brix",
            1.04m,
            "Fermentation",
            "AlcoholPresent"
        );
        var (fgRawSgM, fgRawSgR) = SeedRefractometer(
            uow,
            1.012m,
            "SG",
            1.04m,
            "Fermentation",
            "AlcoholPresent"
        );
        SeedSelection(uow, "OG", ogM.Id);
        SeedSelection(uow, "FG", fgOldM.Id);

        var conf = new TestBrewMeasurementConfirmationContext();
        using var db = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo = CreateRepo(uow, db, conf);

        var selPrev = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "fg-sg-replace",
                sessionId,
                5,
                "FG",
                "Set",
                fgRawSgM.Id,
                fgRawSgR.Id
            )
        );
        Assert.True(selPrev.IsSuccess && !selPrev.Value!.Committed);
        Assert.Contains(
            selPrev.Value.Preview!.Consequences,
            c =>
                c.Contains("using the selected OG", StringComparison.Ordinal)
                && IsConditionalDependentFgMessage(c)
        );
        Assert.Contains(
            selPrev.Value.Preview.Consequences,
            c =>
                c.Contains(initialCalcId.ToString("D"), StringComparison.Ordinal)
                && c.Contains("ActualResult", StringComparison.Ordinal)
        );

        conf.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "fg-sg-replace",
            sessionId,
            fgRawSgM.Id,
            selPrev.Value.Preview.PreviewHash,
            selPrev.Value.Preview.IssuedAtUtc,
            selPrev.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x31, 32).ToArray()
        );
        var selCommit = await repo.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "fg-sg-replace",
                sessionId,
                5,
                "FG",
                "Set",
                fgRawSgM.Id,
                fgRawSgR.Id,
                selPrev.Value.Preview.PreviewHash
            )
        );
        Assert.True(selCommit.IsSuccess && selCommit.Value!.Committed);
        var fgCorr = Assert.Single(selCommit.Value.Corrections);
        Assert.Equal("Unavailable", fgCorr.State);
        Assert.Equal("RefractometerRequiresRawBrix", fgCorr.UnavailableReason);
        Assert.Null(fgCorr.OriginalExtractRevisionId);
        Assert.Null(fgCorr.OriginalExtractBrix);
        var calcAfterSetFg = uow.Sessions[0].CurrentCalculationId;
        Assert.NotNull(calcAfterSetFg);
        Assert.NotEqual(initialCalcId, calcAfterSetFg);
        Assert.Equal("ActualResult", uow.Calculations.Single(c => c.Id == calcAfterSetFg).Scope);
        Assert.Contains(uow.Calculations, c => c.Id == initialCalcId);

        // A2. Revise selected FG (Brix -> 1.012 SG, Refractometer, AlcoholPresent) with valid selected OG
        var uowRevFg = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        var revFgInitCalcId = Guid.NewGuid();
        SeedSession(uowRevFg, version: 5, calcId: revFgInitCalcId);
        var (ogValidM, _) = SeedRefractometer(
            uowRevFg,
            13.0m,
            "Brix",
            1.04m,
            "PostBoil",
            "BeforeAlcohol"
        );
        var (fgRevM, fgRevR1) = SeedRefractometer(
            uowRevFg,
            6.24m,
            "Brix",
            1.04m,
            "Fermentation",
            "AlcoholPresent"
        );
        SeedSelection(uowRevFg, "OG", ogValidM.Id);
        SeedSelection(uowRevFg, "FG", fgRevM.Id);

        var confRevFg = new TestBrewMeasurementConfirmationContext();
        using var dbRevFg = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repoRevFg = CreateRepo(uowRevFg, dbRevFg, confRevFg);
        var revFgToSgObs = new BrewObservationReplacement(
            "Density",
            1.012m,
            observedDate,
            "SG",
            "Refractometer",
            null,
            "UTC",
            null,
            "Fermentation",
            null,
            "AlcoholPresent",
            null,
            null
        );
        var revFgPrev = await repoRevFg.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "fg-rev-to-raw-sg",
                sessionId,
                5,
                fgRevM.Id,
                fgRevR1.Id,
                revFgToSgObs
            )
        );
        Assert.True(revFgPrev.IsSuccess && !revFgPrev.Value!.Committed);
        Assert.Contains(
            revFgPrev.Value.Preview!.Consequences,
            c =>
                c.Contains("using the selected OG", StringComparison.Ordinal)
                && IsConditionalDependentFgMessage(c)
        );
        Assert.Contains(
            revFgPrev.Value.Preview.Consequences,
            c =>
                c.Contains(revFgInitCalcId.ToString("D"), StringComparison.Ordinal)
                && c.Contains("ActualResult", StringComparison.Ordinal)
        );

        confRevFg.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "fg-rev-to-raw-sg",
            sessionId,
            fgRevM.Id,
            revFgPrev.Value.Preview.PreviewHash,
            revFgPrev.Value.Preview.IssuedAtUtc,
            revFgPrev.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x33, 32).ToArray()
        );
        var revFgCommit = await repoRevFg.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "fg-rev-to-raw-sg",
                sessionId,
                5,
                fgRevM.Id,
                fgRevR1.Id,
                revFgToSgObs,
                revFgPrev.Value.Preview.PreviewHash
            )
        );
        Assert.True(revFgCommit.IsSuccess && revFgCommit.Value!.Committed);
        Assert.Equal(2, revFgCommit.Value.RevisionNumber);
        Assert.Equal(revFgCommit.Value.RevisionId, fgRevM.CurrentRevisionId);
        var revFgCorr = uowRevFg.Corrections.Single(c =>
            c.MeasurementRevisionId == revFgCommit.Value.RevisionId
        );
        Assert.Equal("Unavailable", revFgCorr.State);
        Assert.Equal("RefractometerRequiresRawBrix", revFgCorr.UnavailableReason);
        Assert.Null(revFgCorr.OriginalExtractRevisionId);
        Assert.Null(revFgCorr.OriginalExtractBrix);
        var calcAfterRevFg = uowRevFg.Sessions[0].CurrentCalculationId;
        Assert.NotNull(calcAfterRevFg);
        Assert.NotEqual(revFgInitCalcId, calcAfterRevFg);
        Assert.Equal(
            "ActualResult",
            uowRevFg.Calculations.Single(c => c.Id == calcAfterRevFg).Scope
        );
        Assert.Contains(uowRevFg.Calculations, c => c.Id == revFgInitCalcId);

        // B. Revise OG (wcf = null -> Unavailable OG) with selected dependent FG (offsetUnit = "SG")
        // -> FG fails with UnsupportedInstrumentOffsetUnit BEFORE OG, and OG itself is Unavailable
        var uow2 = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow2, version: 5, calcId: null);
        var (badOgM, badOgR) = SeedRefractometer(
            uow2,
            13.0m,
            "Brix",
            wcf: null,
            "PostBoil",
            "BeforeAlcohol"
        );
        var (badOffsetFgM, badOffsetFgR) = SeedRefractometer(
            uow2,
            6.24m,
            "Brix",
            1.04m,
            "Fermentation",
            "AlcoholPresent",
            offsetUnit: "SG"
        );
        SeedSelection(uow2, "OG", badOgM.Id);
        SeedSelection(uow2, "FG", badOffsetFgM.Id);

        var conf2 = new TestBrewMeasurementConfirmationContext();
        using var db2 = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo2 = CreateRepo(uow2, db2, conf2);
        var revOgObs = new BrewObservationReplacement(
            "Density",
            13.2m,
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
        var revPrev = await repo2.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "og-rev-bad-fg-offset",
                sessionId,
                5,
                badOgM.Id,
                badOgR.Id,
                revOgObs
            )
        );
        Assert.True(revPrev.IsSuccess && !revPrev.Value!.Committed);
        Assert.Contains(
            revPrev.Value.Preview!.Consequences,
            c =>
                c.Contains("using the revised OG", StringComparison.Ordinal)
                && IsConditionalDependentFgMessage(c)
        );
        Assert.Contains(
            revPrev.Value.Preview.Consequences,
            c => c.Contains("ActualResult", StringComparison.Ordinal)
        );
        conf2.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementRevise",
            "og-rev-bad-fg-offset",
            sessionId,
            badOgM.Id,
            revPrev.Value.Preview.PreviewHash,
            revPrev.Value.Preview.IssuedAtUtc,
            revPrev.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x32, 32).ToArray()
        );
        var revCommit = await repo2.ReviseAsync(
            ownerId,
            BrewMeasurementWriteRepositoryTests.PrepareRevise(
                "og-rev-bad-fg-offset",
                sessionId,
                5,
                badOgM.Id,
                badOgR.Id,
                revOgObs,
                revPrev.Value.Preview.PreviewHash
            )
        );
        Assert.True(revCommit.IsSuccess && revCommit.Value!.Committed);
        var revOgCorr = uow2.Corrections.Single(c =>
            c.MeasurementRevisionId == revCommit.Value.RevisionId
        );
        Assert.Equal("Unavailable", revOgCorr.State);
        Assert.Equal("MissingWortCorrectionFactor", revOgCorr.UnavailableReason);
        var depFgRow = uow2.Corrections.Single(c => c.MeasurementRevisionId == badOffsetFgR.Id);
        Assert.Equal("Unavailable", depFgRow.State);
        Assert.Equal("UnsupportedInstrumentOffsetUnit", depFgRow.UnavailableReason);
        Assert.Null(depFgRow.OriginalExtractRevisionId);
        Assert.Null(depFgRow.OriginalExtractBrix);
        var calcAfterRevOg = uow2.Sessions[0].CurrentCalculationId;
        Assert.NotNull(calcAfterRevOg);
        Assert.Equal("ActualResult", uow2.Calculations.Single(c => c.Id == calcAfterRevOg).Scope);

        // C. ChangeSelection replacing OG with a valid OG while selected dependent FG has invalid offsetUnit ("SG")
        // -> conditional preview wording + FG still Unavailable(UnsupportedInstrumentOffsetUnit) without OG ref, OG Calculated
        var (goodOgM, goodOgR) = SeedRefractometer(
            uow2,
            13.5m,
            "Brix",
            1.04m,
            "PostBoil",
            "BeforeAlcohol"
        );
        conf2.Current = null;
        var selOgPrev = await repo2.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "og-replace-with-bad-fg-offset",
                sessionId,
                6,
                "OG",
                "Set",
                goodOgM.Id,
                goodOgR.Id
            )
        );
        Assert.True(selOgPrev.IsSuccess && !selOgPrev.Value!.Committed);
        Assert.Contains(
            selOgPrev.Value.Preview!.Consequences,
            c =>
                c.Contains("using the newly selected OG", StringComparison.Ordinal)
                && IsConditionalDependentFgMessage(c)
        );
        Assert.Contains(
            selOgPrev.Value.Preview.Consequences,
            c =>
                c.Contains(calcAfterRevOg.Value.ToString("D"), StringComparison.Ordinal)
                && c.Contains("ActualResult", StringComparison.Ordinal)
        );
        conf2.Current = new BrewMeasurementConfirmation(
            ownerId,
            "BrewMeasurementSelectionChange",
            "og-replace-with-bad-fg-offset",
            sessionId,
            goodOgM.Id,
            selOgPrev.Value.Preview.PreviewHash,
            selOgPrev.Value.Preview.IssuedAtUtc,
            selOgPrev.Value.Preview.ExpiresAtUtc,
            baseNow,
            null,
            Enumerable.Repeat((byte)0x34, 32).ToArray()
        );
        var selOgCommit = await repo2.ChangeSelectionAsync(
            ownerId,
            BrewMeasurementWriteSelectionTests.PrepareSelection(
                "og-replace-with-bad-fg-offset",
                sessionId,
                6,
                "OG",
                "Set",
                goodOgM.Id,
                goodOgR.Id,
                selOgPrev.Value.Preview.PreviewHash
            )
        );
        Assert.True(selOgCommit.IsSuccess && selOgCommit.Value!.Committed);
        Assert.Equal(2, selOgCommit.Value.Corrections.Count);
        var newOgCorr = Assert.Single(
            selOgCommit.Value.Corrections,
            c => c.MeasurementRevisionId == goodOgR.Id
        );
        Assert.Equal("Calculated", newOgCorr.State);
        var depFgAfterOgReplace = Assert.Single(
            selOgCommit.Value.Corrections,
            c => c.MeasurementRevisionId == badOffsetFgR.Id
        );
        Assert.Equal("Unavailable", depFgAfterOgReplace.State);
        Assert.Equal("UnsupportedInstrumentOffsetUnit", depFgAfterOgReplace.UnavailableReason);
        Assert.Null(depFgAfterOgReplace.OriginalExtractRevisionId);
        Assert.Null(depFgAfterOgReplace.OriginalExtractBrix);
        var calcAfterSelOg = uow2.Sessions[0].CurrentCalculationId;
        Assert.NotNull(calcAfterSelOg);
        Assert.NotEqual(calcAfterRevOg, calcAfterSelOg);
        Assert.Equal("ActualResult", uow2.Calculations.Single(c => c.Id == calcAfterSelOg).Scope);

        // Positive control: once FG own inputs are valid, unavailable OG yields UnavailableOriginalGravity
        var uow3 = new BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork();
        SeedSession(uow3, version: 5, calcId: null);
        var (unavailOgM, _) = SeedRefractometer(
            uow3,
            13.0m,
            "Brix",
            wcf: null,
            "PostBoil",
            "BeforeAlcohol"
        );
        var (goodFgM, goodFgR) = SeedRefractometer(
            uow3,
            6.24m,
            "Brix",
            1.04m,
            "Fermentation",
            "AlcoholPresent"
        );
        SeedSelection(uow3, "OG", unavailOgM.Id);
        using var db3 = BrewMeasurementWriteRepositoryTests.CreateDummyDbContext(baseNow);
        var repo3 = CreateRepo(uow3, db3, new UnavailableBrewMeasurementConfirmationContext());
        var corGoodFg = await repo3.CorrectAsync(
            ownerId,
            BrewMeasurementWriteCorrectionTests.PrepareCorrect(
                "cor-good-fg-bad-og",
                sessionId,
                5,
                goodFgM.Id,
                goodFgR.Id
            )
        );
        Assert.True(corGoodFg.IsSuccess);
        Assert.Equal("Unavailable", corGoodFg.Value!.Corrections[0].State);
        Assert.Equal(
            "UnavailableOriginalGravity",
            corGoodFg.Value.Corrections[0].UnavailableReason
        );
    }

    private static BrewMeasurementWriteRepository CreateRepo(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        BrewBotDbContext db,
        IBrewMeasurementConfirmationContext confirmationContext
    )
    {
        var correctionService = new BrewMeasurementCorrectionService(
            new MeasurementCorrectionCalculator(),
            new UnitConversionCalculator()
        );
        var recalc = new BrewActualResultAutoRecalculator(
            uow,
            db,
            new BrewActualResultWriter(
                uow,
                new BrewActualResultCalculator(
                    correctionService,
                    new MeasurementCorrectionCalculator(),
                    new BrewRecipeAndBatchCalculator()
                )
            )
        );
        return new BrewMeasurementWriteRepository(
            uow,
            db,
            confirmationContext,
            correctionService,
            recalc,
            new FixedTimeProvider(baseNow)
        );
    }

    private static void SeedSession(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        long version,
        Guid? calcId
    )
    {
        uow.Plans.Add(
            new BrewPlanRow
            {
                Id = planId,
                UserId = ownerId,
                Name = "Plan",
                Status = "Started",
                CurrentRevisionId = planRevisionId,
                FrozenRevisionId = planRevisionId,
                SchedulePrecision = "Date",
                CreatedAt = baseNow.AddDays(-5),
                UpdatedAt = baseNow.AddDays(-5),
                ConcurrencyVersion = 2L,
            }
        );
        uow.PlanRevisions.Add(
            new BrewPlanRevisionRow
            {
                Id = planRevisionId,
                UserId = ownerId,
                BrewPlanId = planId,
                SourceRecipeVersionId = Guid.NewGuid(),
                RevisionNumber = 1,
                NameSnapshot = "Plan",
                TargetVolumeMl = 20_000m,
                CreatedAt = baseNow.AddDays(-5),
            }
        );
        if (calcId.HasValue)
        {
            uow.Calculations.Add(
                new BrewCalculationRow
                {
                    Id = calcId.Value,
                    UserId = ownerId,
                    BrewPlanId = planId,
                    PlanRevisionId = planRevisionId,
                    BrewSessionId = sessionId,
                    Scope = "ActualResult",
                    PlanVersion = 2L,
                    SessionVersion = version,
                    EngineVersion = "1.0.0",
                    EfficiencySource = "Unknown",
                    MissingInputCodes = [],
                    CreatedAt = baseNow.AddHours(-1),
                }
            );
        }

        uow.Sessions.Add(
            new BrewSessionRow
            {
                Id = sessionId,
                UserId = ownerId,
                BrewPlanId = planId,
                PlanRevisionId = planRevisionId,
                Status = "Brewing",
                CurrentCalculationId = calcId,
                StartedAt = baseNow.AddHours(-2),
                CreatedAt = baseNow.AddHours(-2),
                UpdatedAt = baseNow.AddHours(-1),
                ConcurrencyVersion = version,
            }
        );
    }

    private static (BrewMeasurementRow M, MeasurementRevisionRow R) SeedRefractometer(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        decimal rawValue,
        string rawUnit,
        decimal? wcf,
        string stage,
        string context,
        string? offsetUnit = null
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
            RawValue = rawValue,
            RawUnit = rawUnit,
            Stage = stage,
            Method = "Refractometer",
            WortCorrectionFactor = wcf,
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

    private static void SeedSelection(
        BrewMeasurementWriteRepositoryTests.MeasurementCapturingUnitOfWork uow,
        string role,
        Guid measurementId
    ) =>
        uow.Selections.Add(
            new BrewMeasurementSelectionRow
            {
                Id = Guid.NewGuid(),
                UserId = ownerId,
                BrewSessionId = sessionId,
                Role = role,
                MeasurementId = measurementId,
                OperationId = Guid.NewGuid(),
                CreatedAt = baseNow.AddMinutes(-30),
                UpdatedAt = baseNow.AddMinutes(-30),
                ConcurrencyVersion = 1L,
            }
        );

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
