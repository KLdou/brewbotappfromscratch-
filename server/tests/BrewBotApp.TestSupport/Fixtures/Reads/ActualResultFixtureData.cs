using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.Infrastructure.Persistence.Models.RecipesPlans;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class ActualResultFixtureData
{
    private static readonly DateTimeOffset tBase = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset tBoilStart = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset tHopAdd = new(2026, 12, 15, 10, 10, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset tHistoricalBoilEnd = new(
        2026,
        12,
        15,
        11,
        0,
        0,
        TimeSpan.Zero
    );
    private static readonly DateTimeOffset tActualBoilEnd = new(
        2026,
        12,
        15,
        11,
        10,
        0,
        TimeSpan.Zero
    );
    private static readonly DateTimeOffset tEditedStepEnd = new(
        2026,
        12,
        15,
        11,
        20,
        0,
        TimeSpan.Zero
    );
    private static readonly DateTimeOffset tPlannedBoilEnd = new(
        2026,
        12,
        15,
        11,
        30,
        0,
        TimeSpan.Zero
    );
    private static readonly DateTimeOffset tTiedCalc = new(2026, 12, 15, 11, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset tEditedStepUpdatedAt = new(
        2026,
        12,
        15,
        11,
        35,
        0,
        TimeSpan.Zero
    );
    private static readonly DateTimeOffset tCurrentCalc = new(
        2026,
        12,
        15,
        11,
        45,
        0,
        TimeSpan.Zero
    );
    private static readonly DateTimeOffset tLaterForecast = new(
        2026,
        12,
        15,
        12,
        0,
        0,
        TimeSpan.Zero
    );
    private static readonly DateOnly brewDate = new(2026, 12, 15);

    public static IReadOnlyList<AppUserRow> CreateUsers() =>
        [
            new AppUserRow
            {
                Id = ActualResultFixtureIds.OwnerC,
                DisplayName = "Actual Results Synthetic Owner C",
                IsAdmin = false,
                CreatedAt = tBase,
                UpdatedAt = tBase,
                ConcurrencyVersion = 1,
                ArchivedAt = null,
            },
        ];

    public static IReadOnlyList<DomainOperationRow> CreateOperations() =>
        [
            Operation(ActualResultFixtureIds.OpRecipe, "ActualResultSeedRecipe", "01", tBase),
            Operation(
                ActualResultFixtureIds.OpPlan,
                "ActualResultSeedPlan",
                "02",
                tBase.AddMinutes(1)
            ),
            Operation(
                ActualResultFixtureIds.OpUsage,
                "ActualResultSeedUsage",
                "03",
                tBase.AddMinutes(2)
            ),
            Operation(
                ActualResultFixtureIds.OpMeasurements,
                "ActualResultSeedMeasurements",
                "04",
                tBase.AddMinutes(3)
            ),
            Operation(
                ActualResultFixtureIds.OpSelections,
                "ActualResultSeedSelections",
                "05",
                tBase.AddMinutes(4)
            ),
            Operation(
                ActualResultFixtureIds.OpCalculations,
                "ActualResultSeedCalculations",
                "06",
                tBase.AddMinutes(5)
            ),
        ];

    public static IReadOnlyList<RecipeRow> CreateRecipes() =>
        [
            new RecipeRow
            {
                Id = ActualResultFixtureIds.OwnerCRecipe,
                UserId = ActualResultFixtureIds.OwnerC,
                Name = "Actual Results Synthetic Pale Ale",
                State = "Saved",
                Visibility = "Private",
                CurrentVersionId = ActualResultFixtureIds.OwnerCRecipeVersion,
                CreatedAt = tBase,
                UpdatedAt = tBase,
                ConcurrencyVersion = 1,
            },
        ];

    public static IReadOnlyList<RecipeVersionRow> CreateRecipeVersions() =>
        [
            new RecipeVersionRow
            {
                Id = ActualResultFixtureIds.OwnerCRecipeVersion,
                UserId = ActualResultFixtureIds.OwnerC,
                RecipeId = ActualResultFixtureIds.OwnerCRecipe,
                RevisionNumber = 1,
                NameSnapshot = "Actual Results Synthetic Pale Ale v1",
                SourceKind = "Dialogue",
                ProposalOperationId = ActualResultFixtureIds.OpRecipe,
                AcceptedAt = tBase,
                CreatedAt = tBase,
            },
        ];

    public static IReadOnlyList<BrewPlanRow> CreateBrewPlans() =>
        [
            Plan(
                ActualResultFixtureIds.MainPlan,
                ActualResultFixtureIds.MainPlanRevision,
                "Actual Results Main Plan",
                "Started"
            ),
            Plan(
                ActualResultFixtureIds.EmptyHistoryPlan,
                ActualResultFixtureIds.EmptyHistoryPlanRevision,
                "Actual Results Empty History Plan",
                "Started"
            ),
            Plan(
                ActualResultFixtureIds.CancelledPlan,
                ActualResultFixtureIds.CancelledPlanRevision,
                "Actual Results Cancelled Plan",
                "Cancelled"
            ),
            Plan(
                ActualResultFixtureIds.ArchivedPlan,
                ActualResultFixtureIds.ArchivedPlanRevision,
                "Actual Results Archived Plan",
                "Completed"
            ),
        ];

    public static IReadOnlyList<BrewPlanRevisionRow> CreateBrewPlanRevisions() =>
        [
            PlanRevision(
                ActualResultFixtureIds.MainPlanRevision,
                ActualResultFixtureIds.MainPlan,
                "Actual Results Main Plan Rev 1"
            ),
            PlanRevision(
                ActualResultFixtureIds.EmptyHistoryPlanRevision,
                ActualResultFixtureIds.EmptyHistoryPlan,
                "Actual Results Empty History Plan Rev 1"
            ),
            PlanRevision(
                ActualResultFixtureIds.CancelledPlanRevision,
                ActualResultFixtureIds.CancelledPlan,
                "Actual Results Cancelled Plan Rev 1"
            ),
            PlanRevision(
                ActualResultFixtureIds.ArchivedPlanRevision,
                ActualResultFixtureIds.ArchivedPlan,
                "Actual Results Archived Plan Rev 1"
            ),
        ];

    public static IReadOnlyList<BrewPlanStepRow> CreateBrewPlanSteps() =>
        [
            new BrewPlanStepRow
            {
                Id = ActualResultFixtureIds.MainPlanBoilStep,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewPlanId = ActualResultFixtureIds.MainPlan,
                PlanRevisionId = ActualResultFixtureIds.MainPlanRevision,
                SourceRecipeVersionId = ActualResultFixtureIds.OwnerCRecipeVersion,
                Kind = "Timed",
                Position = 1,
                Name = "Planned 90 min Boil",
                DurationSeconds = 5400,
                CreatedAt = tBase,
            },
        ];

    public static IReadOnlyList<BrewSessionRow> CreateBrewSessions() =>
        [
            new BrewSessionRow
            {
                Id = ActualResultFixtureIds.MainSession,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewPlanId = ActualResultFixtureIds.MainPlan,
                PlanRevisionId = ActualResultFixtureIds.MainPlanRevision,
                Name = "Actual Results Main Session",
                Status = "Fermenting",
                StartedAt = tBase.AddMinutes(30),
                RemindersEnabled = true,
                CurrentCalculationId = ActualResultFixtureIds.CalcCurrentActualResult,
                BoilStepId = ActualResultFixtureIds.StepCurrentBoil,
                CreatedAt = tBase.AddMinutes(30),
                UpdatedAt = tCurrentCalc,
                ConcurrencyVersion = 3,
            },
            new BrewSessionRow
            {
                Id = ActualResultFixtureIds.EmptyHistorySession,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewPlanId = ActualResultFixtureIds.EmptyHistoryPlan,
                PlanRevisionId = ActualResultFixtureIds.EmptyHistoryPlanRevision,
                Name = "Actual Results Empty History Session",
                Status = "Brewing",
                StartedAt = tBase.AddMinutes(35),
                RemindersEnabled = true,
                CurrentCalculationId = null,
                BoilStepId = null,
                CreatedAt = tBase.AddMinutes(35),
                UpdatedAt = tBase.AddMinutes(35),
                ConcurrencyVersion = 1,
            },
            new BrewSessionRow
            {
                Id = ActualResultFixtureIds.CancelledSession,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewPlanId = ActualResultFixtureIds.CancelledPlan,
                PlanRevisionId = ActualResultFixtureIds.CancelledPlanRevision,
                Name = "Actual Results Cancelled Session",
                Status = "Cancelled",
                StartedAt = tBase.AddMinutes(40),
                CancelledAt = tBase.AddMinutes(90),
                RemindersEnabled = false,
                CurrentCalculationId = ActualResultFixtureIds.CalcCancelledSession,
                BoilStepId = null,
                CreatedAt = tBase.AddMinutes(40),
                UpdatedAt = tBase.AddMinutes(90),
                ConcurrencyVersion = 2,
            },
            new BrewSessionRow
            {
                Id = ActualResultFixtureIds.ArchivedSession,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewPlanId = ActualResultFixtureIds.ArchivedPlan,
                PlanRevisionId = ActualResultFixtureIds.ArchivedPlanRevision,
                Name = "Actual Results Archived Session",
                Status = "Completed",
                StartedAt = tBase.AddMinutes(45),
                CompletedAt = tBase.AddMinutes(120),
                ArchivedAt = tBase.AddHours(4),
                RemindersEnabled = false,
                CurrentCalculationId = ActualResultFixtureIds.CalcArchivedSession,
                BoilStepId = null,
                CreatedAt = tBase.AddMinutes(45),
                UpdatedAt = tBase.AddMinutes(120),
                ConcurrencyVersion = 2,
            },
        ];

    public static IReadOnlyList<BrewSessionStepRow> CreateBrewSessionSteps() =>
        [
            new BrewSessionStepRow
            {
                Id = ActualResultFixtureIds.StepHistoricalBoil,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewSessionId = ActualResultFixtureIds.MainSession,
                BrewPlanId = ActualResultFixtureIds.MainPlan,
                PlanRevisionId = ActualResultFixtureIds.MainPlanRevision,
                PlanStepId = ActualResultFixtureIds.MainPlanBoilStep,
                Kind = "Timed",
                NameSnapshot = "Historical Boil Step",
                Position = 1,
                Status = "Completed",
                EstimatedStartAt = tBoilStart,
                EstimatedEndAt = tPlannedBoilEnd,
                ActualStartAt = tBoilStart,
                ActualEndAt = tEditedStepEnd,
                CreatedAt = tBoilStart,
                UpdatedAt = tEditedStepUpdatedAt,
                ConcurrencyVersion = 2,
            },
            new BrewSessionStepRow
            {
                Id = ActualResultFixtureIds.StepCurrentBoil,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewSessionId = ActualResultFixtureIds.MainSession,
                BrewPlanId = ActualResultFixtureIds.MainPlan,
                PlanRevisionId = ActualResultFixtureIds.MainPlanRevision,
                PlanStepId = ActualResultFixtureIds.MainPlanBoilStep,
                Kind = "Timed",
                NameSnapshot = "Selected Actual Boil Step",
                Position = 2,
                Status = "Completed",
                EstimatedStartAt = tBoilStart,
                EstimatedEndAt = tPlannedBoilEnd,
                ActualStartAt = tBoilStart,
                ActualEndAt = tActualBoilEnd,
                CreatedAt = tBoilStart,
                UpdatedAt = tActualBoilEnd,
                ConcurrencyVersion = 1,
            },
        ];

    public static IReadOnlyList<BrewIngredientUsageRow> CreateUsages() =>
        [
            new BrewIngredientUsageRow
            {
                Id = ActualResultFixtureIds.HopUsage,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewSessionId = ActualResultFixtureIds.MainSession,
                BrewPlanId = ActualResultFixtureIds.MainPlan,
                PlanRevisionId = ActualResultFixtureIds.MainPlanRevision,
                CanonicalIngredientId = ReadFixtureIds.MagnumHop,
                StockMode = "AssumedAvailable",
                CurrentRevisionId = ActualResultFixtureIds.HopUsageRev1,
                CreatedAt = tHopAdd,
                UpdatedAt = tHopAdd,
                ConcurrencyVersion = 1,
            },
        ];

    public static IReadOnlyList<BrewUsageRevisionRow> CreateUsageRevisions() =>
        [
            new BrewUsageRevisionRow
            {
                Id = ActualResultFixtureIds.HopUsageRev1,
                UserId = ActualResultFixtureIds.OwnerC,
                UsageId = ActualResultFixtureIds.HopUsage,
                BrewSessionId = ActualResultFixtureIds.MainSession,
                RevisionNumber = 1,
                OperationId = ActualResultFixtureIds.OpUsage,
                OriginalName = "Whole Leaf Bittering Hop",
                CanonicalAtUseId = ReadFixtureIds.MagnumHop,
                Amount = 30m,
                Unit = "g",
                IngredientKind = "Hop",
                Form = "WholeLeaf",
                AlphaAcidPercent = 12m,
                OccurredAt = tHopAdd,
                IsVoid = false,
                CreatedAt = tHopAdd,
            },
        ];

    public static IReadOnlyList<BrewMeasurementRow> CreateMeasurements() =>
        [
            Measurement(ActualResultFixtureIds.MeasOg, "Density", ActualResultFixtureIds.RevOg1),
            Measurement(ActualResultFixtureIds.MeasFg, "Density", ActualResultFixtureIds.RevFg2),
            Measurement(
                ActualResultFixtureIds.MeasPreBoilGravity,
                "Density",
                ActualResultFixtureIds.RevPreBoil1
            ),
            Measurement(
                ActualResultFixtureIds.MeasPostBoilVolume,
                "Volume",
                ActualResultFixtureIds.RevPostBoilVol1
            ),
            Measurement(
                ActualResultFixtureIds.MeasOldPreBoilGravity,
                "Density",
                ActualResultFixtureIds.RevOldPreBoil1
            ),
            Measurement(
                ActualResultFixtureIds.MeasLegacyUnlabelled,
                "Density",
                ActualResultFixtureIds.RevLegacy1
            ),
        ];

    public static IReadOnlyList<MeasurementRevisionRow> CreateMeasurementRevisions() =>
        [
            MeasurementRevision(
                ActualResultFixtureIds.RevOg1,
                ActualResultFixtureIds.MeasOg,
                1,
                1.050m,
                "SG",
                "PostBoil",
                "Hydrometer",
                "BeforeAlcohol",
                tActualBoilEnd.AddMinutes(5)
            ),
            MeasurementRevision(
                ActualResultFixtureIds.RevFg1,
                ActualResultFixtureIds.MeasFg,
                1,
                1.014m,
                "SG",
                "Fermentation",
                "Hydrometer",
                "AlcoholPresent",
                tTiedCalc.AddMinutes(-5)
            ),
            MeasurementRevision(
                ActualResultFixtureIds.RevFg2,
                ActualResultFixtureIds.MeasFg,
                2,
                1.010m,
                "SG",
                "Fermentation",
                "Hydrometer",
                "AlcoholPresent",
                tCurrentCalc.AddMinutes(-5)
            ),
            MeasurementRevision(
                ActualResultFixtureIds.RevPreBoil1,
                ActualResultFixtureIds.MeasPreBoilGravity,
                1,
                1.050m,
                "SG",
                "PreBoil",
                "Hydrometer",
                "BeforeAlcohol",
                tBoilStart.AddMinutes(-5)
            ),
            MeasurementRevision(
                ActualResultFixtureIds.RevPostBoilVol1,
                ActualResultFixtureIds.MeasPostBoilVolume,
                1,
                20m,
                "L",
                "PostBoil",
                "Volumetric",
                "BeforeAlcohol",
                tActualBoilEnd.AddMinutes(2)
            ),
            MeasurementRevision(
                ActualResultFixtureIds.RevOldPreBoil1,
                ActualResultFixtureIds.MeasOldPreBoilGravity,
                1,
                1.044m,
                "SG",
                "PreBoil",
                "Hydrometer",
                "BeforeAlcohol",
                tBoilStart.AddMinutes(-10)
            ),
            MeasurementRevision(
                ActualResultFixtureIds.RevLegacy1,
                ActualResultFixtureIds.MeasLegacyUnlabelled,
                1,
                1.048m,
                "SG",
                "PostBoil",
                "Hydrometer",
                "BeforeAlcohol",
                tBoilStart.AddMinutes(-15)
            ),
        ];

    public static IReadOnlyList<MeasurementCorrectionRow> CreateMeasurementCorrections() =>
        [
            Correction(
                ActualResultFixtureIds.CorrOg1,
                ActualResultFixtureIds.RevOg1,
                1.050m,
                "SG",
                "hydrometer_temp_lyons",
                "1.0.0",
                tActualBoilEnd.AddMinutes(6)
            ),
            Correction(
                ActualResultFixtureIds.CorrFg1,
                ActualResultFixtureIds.RevFg1,
                1.014m,
                "SG",
                "hydrometer_temp_lyons",
                "1.0.0",
                tTiedCalc.AddMinutes(-4)
            ),
            Correction(
                ActualResultFixtureIds.CorrFg2,
                ActualResultFixtureIds.RevFg2,
                1.010m,
                "SG",
                "hydrometer_temp_lyons",
                "1.0.0",
                tCurrentCalc.AddMinutes(-4)
            ),
            Correction(
                ActualResultFixtureIds.CorrPreBoil1,
                ActualResultFixtureIds.RevPreBoil1,
                1.050m,
                "SG",
                "hydrometer_temp_lyons",
                "1.0.0",
                tBoilStart.AddMinutes(-4)
            ),
            Correction(
                ActualResultFixtureIds.CorrPostBoilVol1,
                ActualResultFixtureIds.RevPostBoilVol1,
                20000m,
                "ml",
                "unit_conversion_volume",
                "1.0.0",
                tActualBoilEnd.AddMinutes(3)
            ),
            Correction(
                ActualResultFixtureIds.CorrOldPreBoil1,
                ActualResultFixtureIds.RevOldPreBoil1,
                1.044m,
                "SG",
                "hydrometer_temp_lyons",
                "1.0.0",
                tBoilStart.AddMinutes(-9)
            ),
        ];

    public static IReadOnlyList<BrewMeasurementSelectionRow> CreateMeasurementSelections() =>
        [
            Selection(ActualResultFixtureIds.SelOg, "OG", ActualResultFixtureIds.MeasOg),
            Selection(ActualResultFixtureIds.SelFg, "FG", ActualResultFixtureIds.MeasFg),
            Selection(
                ActualResultFixtureIds.SelPreBoilGravity,
                "PreBoilGravity",
                ActualResultFixtureIds.MeasPreBoilGravity
            ),
            Selection(
                ActualResultFixtureIds.SelPostBoilVolume,
                "PostBoilVolume",
                ActualResultFixtureIds.MeasPostBoilVolume
            ),
        ];

    public static IReadOnlyList<BrewCalculationRow> CreateCalculations() =>
        [
            new BrewCalculationRow
            {
                Id = ActualResultFixtureIds.CalcPlanScope,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewPlanId = ActualResultFixtureIds.MainPlan,
                PlanRevisionId = ActualResultFixtureIds.MainPlanRevision,
                BrewSessionId = null,
                Scope = "Plan",
                PlanVersion = 1,
                SessionVersion = null,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                MissingInputCodes = [],
                CreatedAt = tBase.AddMinutes(5),
            },
            new BrewCalculationRow
            {
                Id = ActualResultFixtureIds.CalcLegacyUnlabelled,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewPlanId = ActualResultFixtureIds.MainPlan,
                PlanRevisionId = ActualResultFixtureIds.MainPlanRevision,
                BrewSessionId = ActualResultFixtureIds.MainSession,
                Scope = "ActualResult",
                PlanVersion = 1,
                SessionVersion = 1,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                Ibu = null,
                AbvPercent = null,
                MissingInputCodes = ["BOIL_STEP_MISSING", "FG_MISSING"],
                CreatedAt = tTiedCalc,
            },
            new BrewCalculationRow
            {
                Id = ActualResultFixtureIds.CalcHistoricalChanged,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewPlanId = ActualResultFixtureIds.MainPlan,
                PlanRevisionId = ActualResultFixtureIds.MainPlanRevision,
                BrewSessionId = ActualResultFixtureIds.MainSession,
                Scope = "ActualResult",
                PlanVersion = 1,
                SessionVersion = 2,
                EngineVersion = "1.0.0",
                AbvMethod = "asbc_balling_abv",
                AbvFormulaVersion = "1.0.0",
                EfficiencySource = "Unknown",
                AbvPercent = null,
                Ibu = null,
                MissingInputCodes = ["OG_MISSING", "POST_BOIL_VOLUME_MISSING"],
                CreatedAt = tTiedCalc,
                BoilStepId = ActualResultFixtureIds.StepHistoricalBoil,
                BoilStepVersion = 1,
                BoilStepStatus = "Completed",
                BoilStartedAt = tBoilStart,
                BoilEndedAt = tHistoricalBoilEnd,
            },
            new BrewCalculationRow
            {
                Id = ActualResultFixtureIds.CalcCurrentActualResult,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewPlanId = ActualResultFixtureIds.MainPlan,
                PlanRevisionId = ActualResultFixtureIds.MainPlanRevision,
                BrewSessionId = ActualResultFixtureIds.MainSession,
                Scope = "ActualResult",
                PlanVersion = 1,
                SessionVersion = 3,
                EngineVersion = "1.0.0",
                IbuMethod = "tinseth_ibu",
                IbuFormulaVersion = "1.0.0",
                AbvMethod = "asbc_balling_abv",
                AbvFormulaVersion = "1.0.0",
                EfficiencySource = "Unknown",
                PostBoilMl = 20000m,
                OgBrix = 12.39m,
                FgBrix = 2.56m,
                AbvPercent = 5.32m,
                Ibu = 41.52m,
                MissingInputCodes = [],
                CreatedAt = tCurrentCalc,
                BoilStepId = ActualResultFixtureIds.StepCurrentBoil,
                BoilStepVersion = 1,
                BoilStepStatus = "Completed",
                BoilStartedAt = tBoilStart,
                BoilEndedAt = tActualBoilEnd,
            },
            new BrewCalculationRow
            {
                Id = ActualResultFixtureIds.CalcLaterActualForecast,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewPlanId = ActualResultFixtureIds.MainPlan,
                PlanRevisionId = ActualResultFixtureIds.MainPlanRevision,
                BrewSessionId = ActualResultFixtureIds.MainSession,
                Scope = "ActualForecast",
                PlanVersion = 1,
                SessionVersion = 3,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                PredictedIntoFermenterMl = 19500m,
                MissingInputCodes = [],
                CreatedAt = tLaterForecast,
            },
            new BrewCalculationRow
            {
                Id = ActualResultFixtureIds.CalcCancelledSession,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewPlanId = ActualResultFixtureIds.CancelledPlan,
                PlanRevisionId = ActualResultFixtureIds.CancelledPlanRevision,
                BrewSessionId = ActualResultFixtureIds.CancelledSession,
                Scope = "ActualResult",
                PlanVersion = 1,
                SessionVersion = 1,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                MissingInputCodes = ["SESSION_CANCELLED_INCOMPLETE"],
                CreatedAt = tBase.AddMinutes(85),
            },
            new BrewCalculationRow
            {
                Id = ActualResultFixtureIds.CalcArchivedSession,
                UserId = ActualResultFixtureIds.OwnerC,
                BrewPlanId = ActualResultFixtureIds.ArchivedPlan,
                PlanRevisionId = ActualResultFixtureIds.ArchivedPlanRevision,
                BrewSessionId = ActualResultFixtureIds.ArchivedSession,
                Scope = "ActualResult",
                PlanVersion = 1,
                SessionVersion = 1,
                EngineVersion = "1.0.0",
                EfficiencySource = "Unknown",
                MissingInputCodes = ["ARCHIVED_PARTIAL"],
                CreatedAt = tBase.AddMinutes(115),
            },
        ];

    public static IReadOnlyList<CalculationMeasurementInputRow> CreateCalculationMeasurementInputs() =>
        [
            CalcMeasurementInput(
                ActualResultFixtureIds.CalcInputLegacyNullRole,
                ActualResultFixtureIds.CalcLegacyUnlabelled,
                ActualResultFixtureIds.RevOg1,
                null,
                null,
                tTiedCalc
            ),
            CalcMeasurementInput(
                ActualResultFixtureIds.CalcInputHistoricalFg,
                ActualResultFixtureIds.CalcHistoricalChanged,
                ActualResultFixtureIds.RevFg1,
                ActualResultFixtureIds.CorrFg1,
                "FG",
                tTiedCalc
            ),
            CalcMeasurementInput(
                ActualResultFixtureIds.CalcInputHistoricalPreBoil,
                ActualResultFixtureIds.CalcHistoricalChanged,
                ActualResultFixtureIds.RevOldPreBoil1,
                ActualResultFixtureIds.CorrOldPreBoil1,
                "PreBoilGravity",
                tTiedCalc
            ),
            CalcMeasurementInput(
                ActualResultFixtureIds.CalcInputCurrentOg,
                ActualResultFixtureIds.CalcCurrentActualResult,
                ActualResultFixtureIds.RevOg1,
                ActualResultFixtureIds.CorrOg1,
                "OG",
                tCurrentCalc
            ),
            CalcMeasurementInput(
                ActualResultFixtureIds.CalcInputCurrentFg,
                ActualResultFixtureIds.CalcCurrentActualResult,
                ActualResultFixtureIds.RevFg2,
                ActualResultFixtureIds.CorrFg2,
                "FG",
                tCurrentCalc
            ),
            CalcMeasurementInput(
                ActualResultFixtureIds.CalcInputCurrentPreBoil,
                ActualResultFixtureIds.CalcCurrentActualResult,
                ActualResultFixtureIds.RevPreBoil1,
                ActualResultFixtureIds.CorrPreBoil1,
                "PreBoilGravity",
                tCurrentCalc
            ),
            CalcMeasurementInput(
                ActualResultFixtureIds.CalcInputCurrentPostBoilVol,
                ActualResultFixtureIds.CalcCurrentActualResult,
                ActualResultFixtureIds.RevPostBoilVol1,
                ActualResultFixtureIds.CorrPostBoilVol1,
                "PostBoilVolume",
                tCurrentCalc
            ),
        ];

    public static IReadOnlyList<CalculationUsageInputRow> CreateCalculationUsageInputs() =>
        [
            new CalculationUsageInputRow
            {
                Id = ActualResultFixtureIds.CalcUsageInputCurrentHop,
                UserId = ActualResultFixtureIds.OwnerC,
                CalculationId = ActualResultFixtureIds.CalcCurrentActualResult,
                BrewSessionId = ActualResultFixtureIds.MainSession,
                UsageRevisionId = ActualResultFixtureIds.HopUsageRev1,
                CreatedAt = tCurrentCalc,
                CanonicalAtCalculationId = ReadFixtureIds.MagnumHop,
                IngredientReferenceId = null,
                EffectiveExtractAsIsPercent = null,
                EffectiveExtractAsIsPercentSource = "Unknown",
                EffectiveAlphaAcidPercent = 12m,
                EffectiveAlphaAcidPercentSource = "Snapshot",
                EffectiveColorEbc = null,
                EffectiveColorEbcSource = "Unknown",
            },
        ];

    private static DomainOperationRow Operation(
        Guid id,
        string kind,
        string suffix,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = id,
            UserId = ActualResultFixtureIds.OwnerC,
            Kind = kind,
            IdempotencyKey = $"actual-results-v1-{suffix}",
            RequestHash = new string('c', 62) + suffix,
            Status = "Committed",
            CommittedAt = createdAt,
            CreatedAt = createdAt,
            UpdatedAt = createdAt,
            ConcurrencyVersion = 1,
        };

    private static BrewPlanRow Plan(Guid id, Guid revisionId, string name, string status) =>
        new()
        {
            Id = id,
            UserId = ActualResultFixtureIds.OwnerC,
            SourceRecipeVersionId = ActualResultFixtureIds.OwnerCRecipeVersion,
            SourceRecipeName = "Actual Results Synthetic Pale Ale v1",
            Name = name,
            Status = status,
            SchedulePrecision = "Unscheduled",
            CurrentRevisionId = revisionId,
            FrozenRevisionId = revisionId,
            FrozenAt = tBase,
            CreatedAt = tBase,
            UpdatedAt = tBase,
            ConcurrencyVersion = 1,
        };

    private static BrewPlanRevisionRow PlanRevision(Guid id, Guid planId, string nameSnapshot) =>
        new()
        {
            Id = id,
            UserId = ActualResultFixtureIds.OwnerC,
            BrewPlanId = planId,
            SourceRecipeVersionId = ActualResultFixtureIds.OwnerCRecipeVersion,
            RevisionNumber = 1,
            NameSnapshot = nameSnapshot,
            OperationId = ActualResultFixtureIds.OpPlan,
            CreatedAt = tBase,
        };

    private static BrewMeasurementRow Measurement(Guid id, string kind, Guid currentRevisionId) =>
        new()
        {
            Id = id,
            UserId = ActualResultFixtureIds.OwnerC,
            BrewSessionId = ActualResultFixtureIds.MainSession,
            Kind = kind,
            CurrentRevisionId = currentRevisionId,
            CreatedAt = tBoilStart,
            UpdatedAt = tCurrentCalc,
            ConcurrencyVersion = 1,
        };

    private static MeasurementRevisionRow MeasurementRevision(
        Guid id,
        Guid measurementId,
        int revisionNumber,
        decimal rawValue,
        string rawUnit,
        string stage,
        string method,
        string fermentationContext,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = id,
            UserId = ActualResultFixtureIds.OwnerC,
            MeasurementId = measurementId,
            BrewSessionId = ActualResultFixtureIds.MainSession,
            RevisionNumber = revisionNumber,
            OperationId = ActualResultFixtureIds.OpMeasurements,
            RawValue = rawValue,
            RawUnit = rawUnit,
            Stage = stage,
            Method = method,
            TemperatureC = string.Equals(method, "Hydrometer", StringComparison.Ordinal)
                ? 20m
                : null,
            ObservedOn = brewDate,
            ObservedAt = null,
            ObservedTimeZone = "UTC",
            TimePrecision = "Date",
            FermentationContext = fermentationContext,
            InstrumentOffset = null,
            InstrumentOffsetUnit = null,
            CalibrationTemperatureC = string.Equals(method, "Hydrometer", StringComparison.Ordinal)
                ? 20m
                : null,
            IsVoid = false,
            CreatedAt = createdAt,
        };

    private static MeasurementCorrectionRow Correction(
        Guid id,
        Guid revisionId,
        decimal correctedValue,
        string correctedUnit,
        string formulaKey,
        string formulaVersion,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = id,
            UserId = ActualResultFixtureIds.OwnerC,
            MeasurementRevisionId = revisionId,
            BrewSessionId = ActualResultFixtureIds.MainSession,
            FormulaKey = formulaKey,
            FormulaVersion = formulaVersion,
            CorrectedValue = correctedValue,
            CorrectedUnit = correctedUnit,
            State = "Calculated",
            UnavailableReason = null,
            CreatedAt = createdAt,
        };

    private static BrewMeasurementSelectionRow Selection(
        Guid id,
        string role,
        Guid measurementId
    ) =>
        new()
        {
            Id = id,
            UserId = ActualResultFixtureIds.OwnerC,
            BrewSessionId = ActualResultFixtureIds.MainSession,
            Role = role,
            MeasurementId = measurementId,
            OperationId = ActualResultFixtureIds.OpSelections,
            CreatedAt = tCurrentCalc,
            UpdatedAt = tCurrentCalc,
            ConcurrencyVersion = 1,
        };

    private static CalculationMeasurementInputRow CalcMeasurementInput(
        Guid id,
        Guid calculationId,
        Guid revisionId,
        Guid? correctionId,
        string? role,
        DateTimeOffset createdAt
    ) =>
        new()
        {
            Id = id,
            UserId = ActualResultFixtureIds.OwnerC,
            CalculationId = calculationId,
            BrewSessionId = ActualResultFixtureIds.MainSession,
            MeasurementRevisionId = revisionId,
            CorrectionId = correctionId,
            Role = role,
            CreatedAt = createdAt,
        };
}
