namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record EquipmentRollbackReaderSnapshot(
    EquipmentFixtureOwnershipSnapshot Ownership,
    string SessionUser,
    string CurrentUser,
    bool IsSuperuser,
    bool CanCreateDatabase,
    bool CanCreateRole,
    bool CanInherit,
    bool CanReplicate,
    bool CanBypassRls,
    bool CanLogin,
    bool HasMemberships,
    bool OwnsDatabase,
    bool HasUnsafeSchemaPrivileges,
    bool HasMutationPrivileges,
    bool HasSequencePrivileges,
    bool HasRoutinePrivileges,
    bool CanConnect,
    bool CanUseBrewSchema,
    IReadOnlyDictionary<string, long> TableRowCounts,
    IReadOnlySet<string> SelectableTables
);
