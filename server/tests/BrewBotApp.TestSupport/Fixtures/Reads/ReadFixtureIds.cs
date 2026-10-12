namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class ReadFixtureIds
{
    // Users
    public static readonly Guid OwnerA = new("00000001-0000-0000-0000-000000000001");
    public static readonly Guid OwnerB = new("00000001-0000-0000-0000-000000000002");

    // Canonical Ingredients
    public static readonly Guid RootMalt = new("00000002-0000-0000-0000-000000000001");
    public static readonly Guid PilsnerMalt = new("00000002-0000-0000-0000-000000000002");
    public static readonly Guid ViennaMalt = new("00000002-0000-0000-0000-000000000003");
    public static readonly Guid InactiveNobleHops = new("00000002-0000-0000-0000-000000000004");
    public static readonly Guid SaazHop = new("00000002-0000-0000-0000-000000000005");
    public static readonly Guid InactiveCascadeHop = new("00000002-0000-0000-0000-000000000006");
    public static readonly Guid MagnumHop = new("00000002-0000-0000-0000-000000000007");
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
}
