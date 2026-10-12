namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record ReadDatabaseIdentity(
    string Generation,
    string DatabaseName,
    uint DatabaseOid,
    string ReaderRoleName,
    uint ReaderRoleOid,
    string ServerIdentity,
    string OwnershipNonce,
    string SchemaSha256,
    string FixtureSha256
);
