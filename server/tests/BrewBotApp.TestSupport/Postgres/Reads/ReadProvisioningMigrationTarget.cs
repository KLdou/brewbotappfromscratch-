using BrewBotApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BrewBotApp.TestSupport.Postgres.Reads;

internal sealed record ReadProvisioningMigrationPlan(
    string ProfileId,
    string TargetMigration,
    IReadOnlyList<string> ExpectedMigrations,
    bool HasCustomSeedAction
);

internal static class ReadProvisioningMigrationTarget
{
    public const string LegacyInitialMigrationId = "20261007192548_InitialFullSchema";
    public const string ActualResultInputsMigrationId = "20261215090725_ActualResultInputs";
    public const string SessionReminderStepsMigrationId = "20261229113734_SessionReminderSteps";
    public const string TelegramReplyOutboxMigrationId = "20261230194522_TelegramReplyOutbox";
    public const string AiQuotaReservationMigrationId = "20261231040645_AiQuotaReservation";
    public const string InventoryReceiptJournalMigrationId =
        "20261231085617_InventoryReceiptJournal";
    public const string TelegramReceiptOutboxLinkMigrationId =
        "20261231103857_TelegramReceiptOutboxLink";
    public const string LegacySchemaSha256 =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";

    private static readonly string[] exactTwoMigrationChain =
    [
        LegacyInitialMigrationId,
        ActualResultInputsMigrationId,
    ];

    private static readonly string[] allowedThreeMigrationChain =
    [
        LegacyInitialMigrationId,
        ActualResultInputsMigrationId,
        SessionReminderStepsMigrationId,
    ];

    private static readonly string[] allowedFourMigrationChain =
    [
        LegacyInitialMigrationId,
        ActualResultInputsMigrationId,
        SessionReminderStepsMigrationId,
        TelegramReplyOutboxMigrationId,
    ];

    private static readonly string[] allowedFiveMigrationChain =
    [
        LegacyInitialMigrationId,
        ActualResultInputsMigrationId,
        SessionReminderStepsMigrationId,
        TelegramReplyOutboxMigrationId,
        AiQuotaReservationMigrationId,
    ];

    private static readonly string[] allowedSixMigrationChain =
    [
        LegacyInitialMigrationId,
        ActualResultInputsMigrationId,
        SessionReminderStepsMigrationId,
        TelegramReplyOutboxMigrationId,
        AiQuotaReservationMigrationId,
        InventoryReceiptJournalMigrationId,
    ];

    private static readonly string[] allowedSevenMigrationChain =
    [
        LegacyInitialMigrationId,
        ActualResultInputsMigrationId,
        SessionReminderStepsMigrationId,
        TelegramReplyOutboxMigrationId,
        AiQuotaReservationMigrationId,
        InventoryReceiptJournalMigrationId,
        TelegramReceiptOutboxLinkMigrationId,
    ];

    public static bool IsAllowedAssemblyChainForExpectedMigrations(
        IReadOnlyList<string> normalizedAssemblyMigrations,
        IReadOnlyList<string> normalizedExpectedMigrations
    )
    {
        ArgumentNullException.ThrowIfNull(normalizedAssemblyMigrations);
        ArgumentNullException.ThrowIfNull(normalizedExpectedMigrations);

        if (
            normalizedAssemblyMigrations.SequenceEqual(
                normalizedExpectedMigrations,
                StringComparer.Ordinal
            )
        )
        {
            return true;
        }

        return normalizedExpectedMigrations.SequenceEqual(
                exactTwoMigrationChain,
                StringComparer.Ordinal
            )
            && (
                normalizedAssemblyMigrations.SequenceEqual(
                    allowedThreeMigrationChain,
                    StringComparer.Ordinal
                )
                || normalizedAssemblyMigrations.SequenceEqual(
                    allowedFourMigrationChain,
                    StringComparer.Ordinal
                )
                || normalizedAssemblyMigrations.SequenceEqual(
                    allowedFiveMigrationChain,
                    StringComparer.Ordinal
                )
                || normalizedAssemblyMigrations.SequenceEqual(
                    allowedSixMigrationChain,
                    StringComparer.Ordinal
                )
                || normalizedAssemblyMigrations.SequenceEqual(
                    allowedSevenMigrationChain,
                    StringComparer.Ordinal
                )
            );
    }

    public static ReadProvisioningMigrationPlan Resolve(
        string fixtureProfileId,
        ReadDatabaseManifest expectedManifest,
        IEnumerable<string> assemblyMigrations,
        bool hasCustomSeedAction,
        Func<IReadFixtureProfile, ReadDatabaseManifest>? loadTrustedManifest = null
    )
    {
        ArgumentNullException.ThrowIfNull(expectedManifest);
        ArgumentNullException.ThrowIfNull(assemblyMigrations);

        var profile = ReadFixtureProfiles.Resolve(fixtureProfileId);
        var assembly = NormalizeMigrationIds(assemblyMigrations, "assembly");
        var expected = NormalizeMigrationIds(expectedManifest.Migrations, "expected manifest");

        if (!hasCustomSeedAction)
        {
            if (
                !string.Equals(profile.Id, ReadFixtureProfiles.BaselineId, StringComparison.Ordinal)
            )
            {
                throw new InvalidOperationException(
                    $"Default legacy seed requires profile '{ReadFixtureProfiles.BaselineId}', but received '{profile.Id}'."
                );
            }

            if (
                !string.Equals(
                    expectedManifest.SchemaSha256,
                    LegacySchemaSha256,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                throw new InvalidOperationException(
                    $"Legacy baseline provisioning requires structural schema '{LegacySchemaSha256}', but manifest specified '{expectedManifest.SchemaSha256}'."
                );
            }

            if (
                expected.Length != 1
                || !string.Equals(expected[0], LegacyInitialMigrationId, StringComparison.Ordinal)
            )
            {
                throw new InvalidOperationException(
                    $"Legacy baseline provisioning requires exact migration list ['{LegacyInitialMigrationId}']."
                );
            }

            if (
                assembly.Length == 0
                || !string.Equals(assembly[0], LegacyInitialMigrationId, StringComparison.Ordinal)
            )
            {
                throw new InvalidOperationException(
                    $"Assembly migrations do not begin with required legacy baseline migration '{LegacyInitialMigrationId}'."
                );
            }

            return new ReadProvisioningMigrationPlan(
                profile.Id,
                LegacyInitialMigrationId,
                expected,
                HasCustomSeedAction: false
            );
        }

        if (
            !string.Equals(
                profile.Id,
                ReadFixtureProfiles.ActualResultsId,
                StringComparison.Ordinal
            )
            && !string.Equals(
                profile.Id,
                ReadFixtureProfiles.SessionAnalysisId,
                StringComparison.Ordinal
            )
            && !string.Equals(
                profile.Id,
                ReadFixtureProfiles.EquipmentResourcesId,
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                $"Custom seed provisioning requires a current multi-migration profile, but received '{profile.Id}'."
            );
        }

        var manifestLoader = loadTrustedManifest ?? (static p => p.LoadExpectedManifest());
        var trustedManifest = manifestLoader(profile);
        var trustedMigrations = NormalizeMigrationIds(
            trustedManifest.Migrations,
            "trusted profile manifest"
        );

        if (
            !string.Equals(
                expectedManifest.SchemaSha256,
                trustedManifest.SchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Profile '{profile.Id}' requires structural schema '{trustedManifest.SchemaSha256}', but manifest specified '{expectedManifest.SchemaSha256}'."
            );
        }

        if (
            !expected.SequenceEqual(trustedMigrations, StringComparer.Ordinal)
            || !IsAllowedAssemblyChainForExpectedMigrations(assembly, expected)
        )
        {
            throw new ActualResultGetOperationException(
                ActualResultGetCommands.PrepareCommand,
                "verify-migrations",
                "AssemblyMigrationMismatch"
            );
        }

        return new ReadProvisioningMigrationPlan(
            profile.Id,
            expected[^1],
            expected,
            HasCustomSeedAction: true
        );
    }

    public static void EnsureFreshDatabase(IEnumerable<string> existingAppliedMigrations)
    {
        ArgumentNullException.ThrowIfNull(existingAppliedMigrations);
        if (existingAppliedMigrations.Any())
        {
            throw new InvalidOperationException(
                "Fresh generation provisioning requires an unmigrated database; existing applied migrations cannot be downgraded or overwritten."
            );
        }
    }

    public static void VerifyAppliedMigrations(
        ReadProvisioningMigrationPlan plan,
        IEnumerable<string> appliedMigrations
    )
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(appliedMigrations);

        var applied = appliedMigrations.ToArray();
        var hasExactSequence =
            applied.Length == plan.ExpectedMigrations.Count
            && applied
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal)
                .SequenceEqual(plan.ExpectedMigrations, StringComparer.Ordinal);

        if (!hasExactSequence)
        {
            if (plan.HasCustomSeedAction)
            {
                throw new ActualResultGetOperationException(
                    ActualResultGetCommands.PrepareCommand,
                    "verify-migrations",
                    "AppliedMigrationMismatch"
                );
            }

            throw new InvalidOperationException(
                $"Applied migrations for profile '{plan.ProfileId}' did not match the expected migration list."
            );
        }
    }

    public static async Task<ReadProvisioningMigrationPlan> ApplyFreshGenerationAsync(
        BrewBotDbContext context,
        string fixtureProfileId,
        ReadDatabaseManifest expectedManifest,
        bool hasCustomSeedAction,
        CancellationToken cancellationToken = default
    )
    {
        ArgumentNullException.ThrowIfNull(context);

        var plan = Resolve(
            fixtureProfileId,
            expectedManifest,
            context.Database.GetMigrations(),
            hasCustomSeedAction
        );
        EnsureFreshDatabase(await context.Database.GetAppliedMigrationsAsync(cancellationToken));

        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(plan.TargetMigration, cancellationToken);

        VerifyAppliedMigrations(
            plan,
            await context.Database.GetAppliedMigrationsAsync(cancellationToken)
        );
        return plan;
    }

    private static string[] NormalizeMigrationIds(IEnumerable<string> rawMigrations, string label)
    {
        var list = rawMigrations.ToArray();
        if (list.Length == 0 || list.Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidOperationException(
                $"The {label} migration list must be non-empty and contain only non-empty migration IDs."
            );
        }

        var distinctSorted = list.Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        if (distinctSorted.Length != list.Length)
        {
            throw new InvalidOperationException(
                $"The {label} migration list contains duplicate migration IDs."
            );
        }

        return distinctSorted;
    }
}
