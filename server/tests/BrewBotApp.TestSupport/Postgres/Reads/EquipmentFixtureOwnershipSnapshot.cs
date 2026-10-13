namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record EquipmentFixtureOwnershipSnapshot(
    string DatabaseName,
    uint DatabaseOid,
    string ReaderRoleName,
    uint ReaderRoleOid,
    string ServerIdentity,
    string? DatabaseMarker,
    string? ReaderRoleMarker
);
