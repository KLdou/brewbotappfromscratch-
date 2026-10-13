namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class ReadFixtureIds
{
    // Users
    public static readonly Guid OwnerA = new("00000001-0000-0000-0000-000000000001");
    public static readonly Guid OwnerB = new("00000001-0000-0000-0000-000000000002");

    // Real Canonical Ingredients from Unified Dictionary
    public static readonly Guid PilsnerMalt = new("71fe8bd8-792c-ef34-8b1e-398a6e562d5e");
    public static readonly Guid MagnumHop = new("a3f8a466-d783-3e31-a227-821451c569c5");
    public static readonly Guid LotusHop = new("46892edc-fff2-3c3d-b22b-92b20b05d945");
    public static readonly Guid SultanaHop = new("e144d03c-95fd-ac33-b555-d6efa9a869c6");
    public static readonly Guid LallemandWit1 = new("61945fea-91fa-d337-937f-09efc9ce4adf");
    public static readonly Guid LallemandWit2 = new("81dfeead-781c-cf3e-9aff-a584b13fa3f1");

    // Synthetic Canonical Ingredients
    public static readonly Guid RootMalt = new("00000002-0000-0000-0000-000000000001");
    public static readonly Guid ViennaMalt = new("00000002-0000-0000-0000-000000000003");
    public static readonly Guid InactiveNobleHops = new("00000002-0000-0000-0000-000000000004");
    public static readonly Guid SaazHop = new("00000002-0000-0000-0000-000000000005");
    public static readonly Guid InactiveCascadeHop = new("00000002-0000-0000-0000-000000000006");
    public static readonly Guid SharedAliasRow = new("00000002-0000-0000-0000-000000000008");
    public static readonly Guid CollisionNameTarget = new("00000002-0000-0000-0000-000000000009");
    public static readonly Guid AliasMatchesNameRow = new("00000002-0000-0000-0000-00000000000a");
    public static readonly Guid DuplicateAliasRow = new("00000002-0000-0000-0000-00000000000b");
    public static readonly Guid PunctuationMalt = new("00000002-0000-0000-0000-00000000000c");
    public static readonly Guid SqlLiteralIngredient = new("00000002-0000-0000-0000-00000000000d");
    public static readonly Guid SiblingMalt1 = new("00000002-0000-0000-0000-000000000010");
    public static readonly Guid SiblingMalt2 = new("00000002-0000-0000-0000-000000000020");
    public static readonly Guid SiblingMalt3 = new("00000002-0000-0000-0000-000000000030");
    public static readonly Guid Us05Yeast = new("00000002-0000-0000-0000-000000000040");

    // Inventory Packages for OwnerA
    public static readonly Guid OwnerAPilsnerPackage1 = new("00000003-0000-0000-0000-000000000001");
    public static readonly Guid OwnerAPilsnerPackage2 = new("00000003-0000-0000-0000-000000000002");
    public static readonly Guid OwnerAViennaPackage = new("00000003-0000-0000-0000-000000000003");
    public static readonly Guid OwnerAMagnumPackage = new("00000003-0000-0000-0000-000000000004");
    public static readonly Guid OwnerAUnmappedPackage = new("00000003-0000-0000-0000-000000000005");
    public static readonly Guid OwnerAEmptyPackage = new("00000003-0000-0000-0000-000000000006");
    public static readonly Guid OwnerAArchivedPackage = new("00000003-0000-0000-0000-000000000007");
    public static readonly Guid OwnerAKindMismatchPackage = new(
        "00000003-0000-0000-0000-000000000008"
    );
    public static readonly Guid OwnerASaazPackage = new("00000003-0000-0000-0000-00000000000a");

    // Inventory Packages for OwnerB
    public static readonly Guid OwnerBPackage = new("00000003-0000-0000-0000-000000000009");

    // Recipes, Plans, Revisions for OwnerA
    public static readonly Guid OwnerARecipe = new("00000004-0000-0000-0000-000000000001");
    public static readonly Guid OwnerARecipeVersion = new("00000004-0000-0000-0000-000000000002");
    public static readonly Guid OwnerABrewPlan = new("00000004-0000-0000-0000-000000000003");
    public static readonly Guid OwnerABrewPlanRevision = new(
        "00000004-0000-0000-0000-000000000004"
    );
    public static readonly Guid OwnerAPlanIngredientMalt = new(
        "00000004-0000-0000-0000-000000000005"
    );
    public static readonly Guid OwnerAPlanIngredientHop = new(
        "00000004-0000-0000-0000-000000000006"
    );
    public static readonly Guid OwnerAPlanIngredientExpired = new(
        "00000004-0000-0000-0000-000000000007"
    );
    public static readonly Guid OwnerAPlanIngredientFulfilled = new(
        "00000004-0000-0000-0000-000000000008"
    );
    public static readonly Guid OwnerAPlanIngredientPlannedKind = new(
        "00000004-0000-0000-0000-000000000009"
    );

    // Recipes, Plans, Revisions for OwnerB
    public static readonly Guid OwnerBRecipe = new("00000004-0000-0000-0000-000000000010");
    public static readonly Guid OwnerBRecipeVersion = new("00000004-0000-0000-0000-000000000011");
    public static readonly Guid OwnerBBrewPlan = new("00000004-0000-0000-0000-000000000012");
    public static readonly Guid OwnerBBrewPlanRevision = new(
        "00000004-0000-0000-0000-000000000013"
    );
    public static readonly Guid OwnerBPlanIngredient = new("00000004-0000-0000-0000-000000000014");

    // Reservations for OwnerA
    public static readonly Guid OwnerABoundActiveReservation = new(
        "00000005-0000-0000-0000-000000000001"
    );
    public static readonly Guid OwnerAUnboundActiveReservation = new(
        "00000005-0000-0000-0000-000000000002"
    );
    public static readonly Guid OwnerAExpiredActiveReservation = new(
        "00000005-0000-0000-0000-000000000003"
    );
    public static readonly Guid OwnerAFulfilledReservation = new(
        "00000005-0000-0000-0000-000000000004"
    );
    public static readonly Guid OwnerAPlannedKindReservation = new(
        "00000005-0000-0000-0000-000000000005"
    );

    // Reservations for OwnerB
    public static readonly Guid OwnerBReservation = new("00000005-0000-0000-0000-000000000010");

    // Beer Styles
    public static readonly Guid BohemianPilsnerStyle = new("00000007-0000-0000-0000-000000000001");
    public static readonly Guid AmericanIpaStyle = new("00000007-0000-0000-0000-000000000002");

    // Recipe Versions
    public static readonly Guid OwnerAOlderAcceptedVersion = new(
        "00000007-0000-0000-0000-000000000010"
    );
    public static readonly Guid OwnerANewerCandidateVersion = new(
        "00000007-0000-0000-0000-000000000012"
    );
    public static readonly Guid OwnerAArchivedRecipeVersion = new(
        "00000007-0000-0000-0000-000000000021"
    );
    public static readonly Guid OwnerAProposedRecipeVersion = new(
        "00000007-0000-0000-0000-000000000031"
    );
    public static readonly Guid OwnerATiedTimeVersion1 = new(
        "00000007-0000-0000-0000-000000000041"
    );
    public static readonly Guid OwnerATiedTimeVersion2 = new(
        "00000007-0000-0000-0000-000000000051"
    );
    public static readonly Guid OwnerAPunctuationVersion = new(
        "00000007-0000-0000-0000-000000000061"
    );
    public static readonly Guid OwnerAUnknownTargetsVersion = new(
        "00000007-0000-0000-0000-000000000071"
    );
    public static readonly Guid OwnerACorruptedCandidateVersion = new(
        "00000007-0000-0000-0000-000000000081"
    );

    // Recipes
    public static readonly Guid OwnerAArchivedRecipe = new("00000007-0000-0000-0000-000000000020");
    public static readonly Guid OwnerAProposedRecipe = new("00000007-0000-0000-0000-000000000030");
    public static readonly Guid OwnerATiedTimeRecipe1 = new("00000007-0000-0000-0000-000000000040");
    public static readonly Guid OwnerATiedTimeRecipe2 = new("00000007-0000-0000-0000-000000000050");
    public static readonly Guid OwnerAPunctuationRecipe = new(
        "00000007-0000-0000-0000-000000000060"
    );
    public static readonly Guid OwnerAUnknownTargetsRecipe = new(
        "00000007-0000-0000-0000-000000000070"
    );
    public static readonly Guid OwnerACorruptedCurrentRecipe = new(
        "00000007-0000-0000-0000-000000000080"
    );

    // Recipe Ingredients
    public static readonly Guid OwnerAIngredient1 = new("00000008-0000-0000-0000-000000000001");
    public static readonly Guid OwnerAIngredient2 = new("00000008-0000-0000-0000-000000000002");
    public static readonly Guid OwnerAIngredient3 = new("00000008-0000-0000-0000-000000000003");
    public static readonly Guid OwnerAIngredient4 = new("00000008-0000-0000-0000-000000000004");
    public static readonly Guid OwnerAOlderIngredient = new("00000008-0000-0000-0000-000000000010");
    public static readonly Guid OwnerBIngredient = new("00000008-0000-0000-0000-000000000020");
    public static readonly Guid OwnerAUnknownTargetsIngredient = new(
        "00000008-0000-0000-0000-000000000030"
    );

    // Recipe Steps
    public static readonly Guid OwnerAStep1 = new("00000009-0000-0000-0000-000000000001");
    public static readonly Guid OwnerAStep2 = new("00000009-0000-0000-0000-000000000002");
    public static readonly Guid OwnerAStep3 = new("00000009-0000-0000-0000-000000000003");
    public static readonly Guid OwnerAStep4 = new("00000009-0000-0000-0000-000000000004");
    public static readonly Guid OwnerAOlderStep = new("00000009-0000-0000-0000-000000000010");
    public static readonly Guid OwnerBStep = new("00000009-0000-0000-0000-000000000020");

    // Equipment Roots
    public static readonly Guid OwnerAEquipmentKettleA = new(
        "0000000c-0000-0000-0000-000000000001"
    );
    public static readonly Guid OwnerAEquipmentKettleUnknown = new(
        "0000000c-0000-0000-0000-000000000002"
    );
    public static readonly Guid OwnerAEquipmentFermenter = new(
        "0000000c-0000-0000-0000-000000000003"
    );
    public static readonly Guid OwnerAEquipmentMill = new("0000000c-0000-0000-0000-000000000004");
    public static readonly Guid OwnerAEquipmentChiller = new(
        "0000000c-0000-0000-0000-000000000005"
    );
    public static readonly Guid OwnerAEquipmentController = new(
        "0000000c-0000-0000-0000-000000000006"
    );
    public static readonly Guid OwnerAEquipmentRefractometer = new(
        "0000000c-0000-0000-0000-000000000007"
    );
    public static readonly Guid OwnerAEquipmentArchivedDevice = new(
        "0000000c-0000-0000-0000-000000000008"
    );
    public static readonly Guid OwnerAEquipmentLiteralOther = new(
        "0000000c-0000-0000-0000-000000000009"
    );
    public static readonly Guid OwnerAEquipmentArchivedKettle = new(
        "0000000c-0000-0000-0000-000000000010"
    );
    public static readonly Guid OwnerBEquipmentKettleA = new(
        "0000000c-0000-0000-0000-000000000011"
    );
    public static readonly Guid OwnerBEquipmentMeter = new("0000000c-0000-0000-0000-000000000012");

    // Equipment Powers
    public static readonly Guid OwnerAEquipmentPower1 = new("0000000d-0000-0000-0000-000000000001");
    public static readonly Guid OwnerAEquipmentPower2 = new("0000000d-0000-0000-0000-000000000002");
    public static readonly Guid OwnerAEquipmentPower3 = new("0000000d-0000-0000-0000-000000000003");
    public static readonly Guid OwnerAEquipmentPower4 = new("0000000d-0000-0000-0000-000000000004");
    public static readonly Guid OwnerAEquipmentPower5 = new("0000000d-0000-0000-0000-000000000005");
    public static readonly Guid OwnerBEquipmentPower1 = new("0000000d-0000-0000-0000-000000000006");

    // Equipment Measurement Devices
    public static readonly Guid OwnerAEquipmentDeviceRefractometer = new(
        "0000000e-0000-0000-0000-000000000001"
    );
    public static readonly Guid OwnerAEquipmentDeviceArchived = new(
        "0000000e-0000-0000-0000-000000000002"
    );
    public static readonly Guid OwnerBEquipmentDeviceMeter = new(
        "0000000e-0000-0000-0000-000000000003"
    );
}
