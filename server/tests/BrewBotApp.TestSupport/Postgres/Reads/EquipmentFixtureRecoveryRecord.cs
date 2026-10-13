namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record EquipmentFixtureRecoveryRecord(
    string Generation,
    string DatabaseName,
    uint DatabaseOid,
    string ReaderRoleName,
    uint ReaderRoleOid,
    string ServerIdentity,
    string OwnershipNonce,
    string PreviousFixtureSha256,
    string NewFixtureSha256,
    bool OriginalReaderCanLogin,
    string Stage,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? CompletedAtUtc = null,
    string? EvidenceDirectory = null,
    string? StagePreimageHash = null,
    string? RegistryPreimageHash = null,
    string? StagePostimageHash = null,
    string? RegistryPostimageHash = null
);
