using Npgsql;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public static class ActualResultGetSnapshot
{
    public const string PredecessorProfileId = ReadFixtureProfiles.InventoryHistoryId;
    public const string PredecessorSchemaSha256 =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";
    public const string PredecessorFixtureSha256 =
        "164d7721ea8c6dd623640c89492f5d7eac2ede49a95a8b9121c967f52a7d63df";
    public const int PredecessorTableCount = 30;
    public static readonly IReadOnlyList<string> PredecessorMigrations =
    [
        "20261007192548_InitialFullSchema",
    ];

    public const string TargetProfileId = ReadFixtureProfiles.ActualResultsId;
    public const string TargetSchemaSha256 =
        "3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8";
    public const string TargetFixtureSha256 =
        "7d4e8badfb5d3c5b3c045c8ee4709c8efc5d6660975c9a7d21685da463a2a8f7";
    public const int TargetTableCount = 33;
    public static readonly IReadOnlyList<string> TargetMigrations =
    [
        "20261007192548_InitialFullSchema",
        "20261215090725_ActualResultInputs",
    ];

    public const int ExpectedOwnerCCalculations = 7;
    public const int ExpectedOwnerCMeasurementInputs = 7;
    public const int ExpectedOwnerCUsageInputs = 1;

    public static ReadDatabaseManifest LoadAndVerifyPredecessorManifest() =>
        LoadAndVerifyManifest(
            PredecessorProfileId,
            PredecessorSchemaSha256,
            PredecessorFixtureSha256,
            PredecessorTableCount,
            PredecessorMigrations,
            "verify-predecessor-manifest"
        );

    public static ReadDatabaseManifest LoadAndVerifyTargetManifest() =>
        LoadAndVerifyManifest(
            TargetProfileId,
            TargetSchemaSha256,
            TargetFixtureSha256,
            TargetTableCount,
            TargetMigrations,
            "verify-target-manifest"
        );

    private static ReadDatabaseManifest LoadAndVerifyManifest(
        string profileId,
        string expectedSchemaSha,
        string expectedFixtureSha,
        int expectedTableCount,
        IReadOnlyList<string> expectedMigrations,
        string stage
    )
    {
        var manifest = ReadFixtureProfiles.Resolve(profileId).LoadExpectedManifest();

        if (
            !string.Equals(
                manifest.SchemaSha256,
                expectedSchemaSha,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                manifest.FixtureSha256,
                expectedFixtureSha,
                StringComparison.OrdinalIgnoreCase
            )
            || manifest.Tables.Count != expectedTableCount
            || !manifest.Migrations.SequenceEqual(expectedMigrations, StringComparer.Ordinal)
        )
        {
            throw new ActualResultGetOperationException(
                "actual-results-get",
                stage,
                "PinnedManifestMismatch"
            );
        }

        return manifest;
    }
}

public static class ActualResultGetCompensationOutcomes
{
    public const string Restored = "Restored";
    public const string SkippedExternalA = "SkippedExternalA";
    public const string WriteFailed = "WriteFailed";
    public const string Unconfirmed = "Unconfirmed";

    private static readonly HashSet<string> allowed = new(StringComparer.Ordinal)
    {
        Restored,
        SkippedExternalA,
        WriteFailed,
        Unconfirmed,
    };

    private static readonly HashSet<string> allowedAuxiliaryConflicts = new(StringComparer.Ordinal)
    {
        "BackupChangedDuringVerification",
        "TargetChangedDuringVerification",
    };

    public static string? ValidateOptional(string? value)
    {
        if (value is null)
        {
            return null;
        }

        if (!allowed.Contains(value))
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                "Compensation outcome must be an allowlisted token."
            );
        }

        return value;
    }

    public static string? ValidateOptionalAuxiliaryConflict(string? value)
    {
        if (value is null)
        {
            return null;
        }

        if (!allowedAuxiliaryConflicts.Contains(value))
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                "Auxiliary conflict must be an allowlisted token."
            );
        }

        return value;
    }
}

public sealed class ActualResultGetOperationException : InvalidOperationException
{
    public ActualResultGetOperationException(
        string operation,
        string stage,
        string failureKind,
        string? sqlState = null,
        Exception? innerException = null,
        string? compensationOutcome = null,
        string? auxiliaryConflict = null
    )
        : base(
            FormatSafeDiagnostic(
                operation,
                stage,
                failureKind,
                sqlState,
                compensationOutcome,
                auxiliaryConflict
            ),
            innerException
        )
    {
        this.Operation = operation;
        this.Stage = stage;
        this.FailureKind = failureKind;
        this.SqlState = sqlState;
        this.CompensationOutcome = ActualResultGetCompensationOutcomes.ValidateOptional(
            compensationOutcome
        );
        this.AuxiliaryConflict =
            ActualResultGetCompensationOutcomes.ValidateOptionalAuxiliaryConflict(
                auxiliaryConflict
            );
    }

    public string Operation { get; }

    public string Stage { get; }

    public string FailureKind { get; }

    public string? SqlState { get; }

    public string? CompensationOutcome { get; }

    public string? AuxiliaryConflict { get; }

    public static string FormatSafeDiagnostic(
        string operation,
        string stage,
        string failureKind,
        string? sqlState = null,
        string? compensationOutcome = null,
        string? auxiliaryConflict = null
    )
    {
        var validatedOutcome = ActualResultGetCompensationOutcomes.ValidateOptional(
            compensationOutcome
        );
        var validatedAux = ActualResultGetCompensationOutcomes.ValidateOptionalAuxiliaryConflict(
            auxiliaryConflict
        );
        var diag =
            $"operation={operation} stage={stage} failure={failureKind} sqlstate={(string.IsNullOrWhiteSpace(sqlState) ? "none" : sqlState)}";
        if (validatedOutcome is not null)
        {
            diag = $"{diag} compensation={validatedOutcome}";
        }

        if (
            validatedAux is not null
            && !string.Equals(validatedAux, failureKind, StringComparison.Ordinal)
        )
        {
            diag = $"{diag} auxiliary={validatedAux}";
        }

        return diag;
    }

    public static string? TryExtractSqlState(Exception exception)
    {
        var current = exception;
        while (current is not null)
        {
            if (current is PostgresException pg && !string.IsNullOrWhiteSpace(pg.SqlState))
            {
                return pg.SqlState;
            }
            current = current.InnerException;
        }
        return null;
    }
}

public sealed record ActualResultGetValidatedReader(
    ReadTestDatabaseSettings Settings,
    ReadDatabaseRegistryEntry RegistryEntry,
    ReadDatabaseIdentity LiveIdentity,
    byte[] FileBytes,
    string FileSha256
);

public sealed record ActualResultGetPrepareResult(
    string DatabaseName,
    string Generation,
    string ReaderRoleName,
    string SchemaSha256,
    string FixtureSha256,
    bool ReusedExisting
);

public sealed record ActualResultGetSelectionResult(
    string Action,
    string ActiveGeneration,
    string BackupGeneration,
    bool AlreadyInDesiredState,
    bool TargetBAvailabilityVerified
);
