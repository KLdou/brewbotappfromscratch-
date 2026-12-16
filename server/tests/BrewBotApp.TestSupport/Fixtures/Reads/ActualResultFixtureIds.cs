namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class ActualResultFixtureIds
{
    // Synthetic Owner C
    public static readonly Guid OwnerC = new("00000040-0000-0000-0000-000000000001");

    // Operations
    public static readonly Guid OpRecipe = new("00000041-0000-0000-0000-000000000001");
    public static readonly Guid OpPlan = new("00000041-0000-0000-0000-000000000002");
    public static readonly Guid OpUsage = new("00000041-0000-0000-0000-000000000003");
    public static readonly Guid OpMeasurements = new("00000041-0000-0000-0000-000000000004");
    public static readonly Guid OpSelections = new("00000041-0000-0000-0000-000000000005");
    public static readonly Guid OpCalculations = new("00000041-0000-0000-0000-000000000006");

    // Recipe & Version
    public static readonly Guid OwnerCRecipe = new("00000042-0000-0000-0000-000000000001");
    public static readonly Guid OwnerCRecipeVersion = new("00000042-0000-0000-0000-000000000002");

    // Plans, Revisions & Steps
    public static readonly Guid MainPlan = new("00000043-0000-0000-0000-000000000001");
    public static readonly Guid EmptyHistoryPlan = new("00000043-0000-0000-0000-000000000002");
    public static readonly Guid CancelledPlan = new("00000043-0000-0000-0000-000000000003");
    public static readonly Guid ArchivedPlan = new("00000043-0000-0000-0000-000000000004");

    public static readonly Guid MainPlanRevision = new("00000043-0000-0000-0000-000000000011");
    public static readonly Guid EmptyHistoryPlanRevision = new(
        "00000043-0000-0000-0000-000000000012"
    );
    public static readonly Guid CancelledPlanRevision = new("00000043-0000-0000-0000-000000000013");
    public static readonly Guid ArchivedPlanRevision = new("00000043-0000-0000-0000-000000000014");

    public static readonly Guid MainPlanBoilStep = new("00000043-0000-0000-0000-000000000021");

    // Sessions & Steps
    public static readonly Guid MainSession = new("00000044-0000-0000-0000-000000000001");
    public static readonly Guid EmptyHistorySession = new("00000044-0000-0000-0000-000000000002");
    public static readonly Guid CancelledSession = new("00000044-0000-0000-0000-000000000003");
    public static readonly Guid ArchivedSession = new("00000044-0000-0000-0000-000000000004");

    public static readonly Guid StepHistoricalBoil = new("00000045-0000-0000-0000-000000000001");
    public static readonly Guid StepCurrentBoil = new("00000045-0000-0000-0000-000000000002");

    // Usages & Revisions
    public static readonly Guid HopUsage = new("00000046-0000-0000-0000-000000000001");
    public static readonly Guid HopUsageRev1 = new("00000046-0000-0000-0000-000000000011");

    // Measurements
    public static readonly Guid MeasOg = new("00000047-0000-0000-0000-000000000001");
    public static readonly Guid MeasFg = new("00000047-0000-0000-0000-000000000002");
    public static readonly Guid MeasPreBoilGravity = new("00000047-0000-0000-0000-000000000003");
    public static readonly Guid MeasPostBoilVolume = new("00000047-0000-0000-0000-000000000004");
    public static readonly Guid MeasOldPreBoilGravity = new("00000047-0000-0000-0000-000000000005");
    public static readonly Guid MeasLegacyUnlabelled = new("00000047-0000-0000-0000-000000000006");

    // Measurement Revisions
    public static readonly Guid RevOg1 = new("00000048-0000-0000-0000-000000000001");
    public static readonly Guid RevFg1 = new("00000048-0000-0000-0000-000000000002");
    public static readonly Guid RevFg2 = new("00000048-0000-0000-0000-000000000003");
    public static readonly Guid RevPreBoil1 = new("00000048-0000-0000-0000-000000000004");
    public static readonly Guid RevPostBoilVol1 = new("00000048-0000-0000-0000-000000000005");
    public static readonly Guid RevOldPreBoil1 = new("00000048-0000-0000-0000-000000000006");
    public static readonly Guid RevLegacy1 = new("00000048-0000-0000-0000-000000000007");

    // Measurement Corrections
    public static readonly Guid CorrOg1 = new("00000049-0000-0000-0000-000000000001");
    public static readonly Guid CorrFg1 = new("00000049-0000-0000-0000-000000000002");
    public static readonly Guid CorrFg2 = new("00000049-0000-0000-0000-000000000003");
    public static readonly Guid CorrPreBoil1 = new("00000049-0000-0000-0000-000000000004");
    public static readonly Guid CorrPostBoilVol1 = new("00000049-0000-0000-0000-000000000005");
    public static readonly Guid CorrOldPreBoil1 = new("00000049-0000-0000-0000-000000000006");

    // Selections
    public static readonly Guid SelOg = new("0000004a-0000-0000-0000-000000000001");
    public static readonly Guid SelFg = new("0000004a-0000-0000-0000-000000000002");
    public static readonly Guid SelPreBoilGravity = new("0000004a-0000-0000-0000-000000000003");
    public static readonly Guid SelPostBoilVolume = new("0000004a-0000-0000-0000-000000000004");

    // Calculations
    public static readonly Guid CalcPlanScope = new("0000004b-0000-0000-0000-000000000001");
    public static readonly Guid CalcLegacyUnlabelled = new("0000004b-0000-0000-0000-000000000002");
    public static readonly Guid CalcHistoricalChanged = new("0000004b-0000-0000-0000-000000000003");
    public static readonly Guid CalcCurrentActualResult = new(
        "0000004b-0000-0000-0000-000000000004"
    );
    public static readonly Guid CalcLaterActualForecast = new(
        "0000004b-0000-0000-0000-000000000005"
    );
    public static readonly Guid CalcCancelledSession = new("0000004b-0000-0000-0000-000000000006");
    public static readonly Guid CalcArchivedSession = new("0000004b-0000-0000-0000-000000000007");

    // Calculation Measurement Inputs
    public static readonly Guid CalcInputLegacyNullRole = new(
        "0000004c-0000-0000-0000-000000000001"
    );
    public static readonly Guid CalcInputHistoricalFg = new("0000004c-0000-0000-0000-000000000002");
    public static readonly Guid CalcInputHistoricalPreBoil = new(
        "0000004c-0000-0000-0000-000000000003"
    );
    public static readonly Guid CalcInputCurrentOg = new("0000004c-0000-0000-0000-000000000004");
    public static readonly Guid CalcInputCurrentFg = new("0000004c-0000-0000-0000-000000000005");
    public static readonly Guid CalcInputCurrentPreBoil = new(
        "0000004c-0000-0000-0000-000000000006"
    );
    public static readonly Guid CalcInputCurrentPostBoilVol = new(
        "0000004c-0000-0000-0000-000000000007"
    );

    // Calculation Usage Inputs
    public static readonly Guid CalcUsageInputCurrentHop = new(
        "0000004d-0000-0000-0000-000000000001"
    );
}
