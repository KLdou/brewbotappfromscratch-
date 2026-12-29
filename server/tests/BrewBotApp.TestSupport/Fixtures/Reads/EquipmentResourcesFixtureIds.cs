namespace BrewBotApp.TestSupport.Fixtures.Reads;

/// <summary>
/// Deterministic seed IDs for the closed <c>equipment-resources-v1</c> offline read fixture.
/// Supports <c>IAccountQueries</c>, <c>IEquipmentOccupancyQueries</c>,
/// <c>IEquipmentMatchingQueries</c>, and reservation event history.
/// </summary>
public static class EquipmentResourcesFixtureIds
{
    // user_settings
    /// <summary>Owner A settings with default density device (OwnerAEquipmentDeviceRefractometer).</summary>
    public static readonly Guid OwnerAUserSettings = Guid.Parse(
        "00000061-0000-0000-0000-000000000001"
    );

    /// <summary>Owner B settings with default density device (OwnerBEquipmentDeviceMeter).</summary>
    public static readonly Guid OwnerBUserSettings = Guid.Parse(
        "00000061-0000-0000-0000-000000000002"
    );

    // brew_equipment_use
    /// <summary>Owner A active kettle use on Session1 (OwnerAEquipmentKettleA occupied; OwnerAEquipmentKettleUnknown remains free).</summary>
    public static readonly Guid OwnerAActiveKettleUse = Guid.Parse(
        "00000062-0000-0000-0000-000000000001"
    );

    /// <summary>Owner A active fermenter use on Session2 (OwnerAEquipmentFermenter occupied).</summary>
    public static readonly Guid OwnerAActiveFermenterUse = Guid.Parse(
        "00000062-0000-0000-0000-000000000002"
    );

    /// <summary>Owner A released kettle use on Session1 (EndedAt and EndEventId populated; linked to Equipment5 and EventLegacyCorrection).</summary>
    public static readonly Guid OwnerAReleasedKettleUse = Guid.Parse(
        "00000062-0000-0000-0000-000000000003"
    );

    // reservation_event
    /// <summary>Owner A reservation creation event linked to OwnerABoundActiveReservation and OwnerAOperationId.</summary>
    public static readonly Guid OwnerAReservationCreatedEvent = Guid.Parse(
        "00000063-0000-0000-0000-000000000001"
    );

    /// <summary>Owner A reservation fulfillment event linked to OwnerAFulfilledReservation and OwnerAOperationId.</summary>
    public static readonly Guid OwnerAFulfilledReservationEvent = Guid.Parse(
        "00000063-0000-0000-0000-000000000002"
    );

    /// <summary>Owner B reservation creation event linked to OwnerBReservation and OwnerBOperationId.</summary>
    public static readonly Guid OwnerBReservationCreatedEvent = Guid.Parse(
        "00000063-0000-0000-0000-000000000003"
    );
}
