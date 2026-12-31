using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ReadProvisioningMigrationTargetTests
{
    private const string initialMigrationId = "20261007192548_InitialFullSchema";
    private const string actualResultInputsMigrationId = "20261215090725_ActualResultInputs";
    private const string sessionReminderStepsMigrationId = "20261229113734_SessionReminderSteps";
    private const string telegramReplyOutboxMigrationId = "20261230194522_TelegramReplyOutbox";
    private const string aiQuotaReservationMigrationId = "20261231040645_AiQuotaReservation";
    private const string inventoryReceiptJournalMigrationId =
        "20261231085617_InventoryReceiptJournal";
    private const string telegramReceiptOutboxLinkMigrationId =
        "20261231103857_TelegramReceiptOutboxLink";
    private const string legacySchemaSha256 =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";
    private const string currentSchemaSha256 =
        "3cce0145666383339f90eefd5e4266f2b385e8a3d33473395fb3e5e1f7a07ba8";

    [Fact]
    public void Legacy_manifest_and_fallback_resolve_to_exact_InitialFullSchema_target_and_exclude_second_migration_sql()
    {
        using var context = CreateDesignTimeContext();
        var assemblyMigrations = context.Database.GetMigrations().ToArray();
        var manifest = ReadDatabaseManifest.LoadDefault();
        var fallback = ReadFixtureData.BuildExpectedManifest(
            legacySchemaSha256,
            [initialMigrationId]
        );

        foreach (var candidate in new[] { manifest, fallback })
        {
            var plan = ReadProvisioningMigrationTarget.Resolve(
                ReadFixtureProfiles.BaselineId,
                candidate,
                assemblyMigrations,
                hasCustomSeedAction: false
            );

            Assert.Equal(ReadFixtureProfiles.BaselineId, plan.ProfileId);
            Assert.Equal(initialMigrationId, plan.TargetMigration);
            Assert.Equal([initialMigrationId], plan.ExpectedMigrations);
            Assert.False(plan.HasCustomSeedAction);

            var script = context
                .GetService<IMigrator>()
                .GenerateScript(fromMigration: null, toMigration: plan.TargetMigration);

            Assert.Contains(initialMigrationId, script, StringComparison.Ordinal);
            Assert.DoesNotContain(actualResultInputsMigrationId, script, StringComparison.Ordinal);
            Assert.DoesNotContain("boil_step_id", script, StringComparison.Ordinal);
            Assert.DoesNotContain("boil_step_version", script, StringComparison.Ordinal);
            Assert.DoesNotContain("PreBoilGravity", script, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Legacy_fallback_resolves_without_loading_manifest_file_from_disk()
    {
        var fallback = ReadFixtureData.BuildExpectedManifest(
            legacySchemaSha256,
            [initialMigrationId]
        );
        var assemblyMigrations = new[] { initialMigrationId, actualResultInputsMigrationId };

        var plan = ReadProvisioningMigrationTarget.Resolve(
            ReadFixtureProfiles.BaselineId,
            fallback,
            assemblyMigrations,
            hasCustomSeedAction: false,
            loadTrustedManifest: _ =>
                throw new FileNotFoundException(
                    "Simulated missing default read-fixtures.manifest.json."
                )
        );

        Assert.Equal(ReadFixtureProfiles.BaselineId, plan.ProfileId);
        Assert.Equal(initialMigrationId, plan.TargetMigration);
        Assert.Equal([initialMigrationId], plan.ExpectedMigrations);
        Assert.False(plan.HasCustomSeedAction);
    }

    [Theory]
    [InlineData(ReadFixtureProfiles.ActualResultsId)]
    [InlineData(ReadFixtureProfiles.SessionAnalysisId)]
    public void Current_custom_profiles_require_full_assembly_chain_and_include_second_migration_sql(
        string profileId
    )
    {
        using var context = CreateDesignTimeContext();
        var assemblyMigrations = context.Database.GetMigrations().ToArray();
        var manifest = ReadFixtureProfiles.Resolve(profileId).LoadExpectedManifest();

        var plan = ReadProvisioningMigrationTarget.Resolve(
            profileId,
            manifest,
            assemblyMigrations,
            hasCustomSeedAction: true
        );

        Assert.Equal(profileId, plan.ProfileId);
        Assert.Equal(actualResultInputsMigrationId, plan.TargetMigration);
        Assert.Equal([initialMigrationId, actualResultInputsMigrationId], plan.ExpectedMigrations);
        Assert.True(plan.HasCustomSeedAction);

        var script = context
            .GetService<IMigrator>()
            .GenerateScript(fromMigration: null, toMigration: plan.TargetMigration);

        Assert.Contains(initialMigrationId, script, StringComparison.Ordinal);
        Assert.Contains(actualResultInputsMigrationId, script, StringComparison.Ordinal);
        Assert.Contains("boil_step_id", script, StringComparison.Ordinal);
        Assert.Contains("boil_step_version", script, StringComparison.Ordinal);
        Assert.Contains("PreBoilGravity", script, StringComparison.Ordinal);
        Assert.DoesNotContain(sessionReminderStepsMigrationId, script, StringComparison.Ordinal);
        Assert.DoesNotContain("mash_in_step_id", script, StringComparison.Ordinal);
        Assert.DoesNotContain("mash_out_step_id", script, StringComparison.Ordinal);
        Assert.DoesNotContain("gravity_check_step_id", script, StringComparison.Ordinal);
        Assert.DoesNotContain("WaterSalts", script, StringComparison.Ordinal);
        Assert.DoesNotContain(
            "ck_notification_checkpoint_target",
            script,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain(telegramReplyOutboxMigrationId, script, StringComparison.Ordinal);
        Assert.DoesNotContain("telegram_reply_outbox", script, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(ReadFixtureProfiles.ActualResultsId)]
    [InlineData(ReadFixtureProfiles.SessionAnalysisId)]
    [InlineData(ReadFixtureProfiles.EquipmentResourcesId)]
    public void Current_custom_profiles_accept_exact_two_three_and_known_four_chains_but_reject_arbitrary_extras_or_gaps(
        string profileId
    )
    {
        var manifest = ReadFixtureProfiles.Resolve(profileId).LoadExpectedManifest();

        var exactTwoPlan = ReadProvisioningMigrationTarget.Resolve(
            profileId,
            manifest,
            [initialMigrationId, actualResultInputsMigrationId],
            hasCustomSeedAction: true
        );
        Assert.Equal(actualResultInputsMigrationId, exactTwoPlan.TargetMigration);
        Assert.Equal(
            [initialMigrationId, actualResultInputsMigrationId],
            exactTwoPlan.ExpectedMigrations
        );

        var knownThreePlan = ReadProvisioningMigrationTarget.Resolve(
            profileId,
            manifest,
            [initialMigrationId, actualResultInputsMigrationId, sessionReminderStepsMigrationId],
            hasCustomSeedAction: true
        );
        Assert.Equal(actualResultInputsMigrationId, knownThreePlan.TargetMigration);
        Assert.Equal(
            [initialMigrationId, actualResultInputsMigrationId],
            knownThreePlan.ExpectedMigrations
        );

        var knownFourPlan = ReadProvisioningMigrationTarget.Resolve(
            profileId,
            manifest,
            [
                initialMigrationId,
                actualResultInputsMigrationId,
                sessionReminderStepsMigrationId,
                telegramReplyOutboxMigrationId,
            ],
            hasCustomSeedAction: true
        );
        Assert.Equal(actualResultInputsMigrationId, knownFourPlan.TargetMigration);
        Assert.Equal(
            [initialMigrationId, actualResultInputsMigrationId],
            knownFourPlan.ExpectedMigrations
        );

        // Live database with 3 or 4 applied migrations must still be rejected for 2-migration profile
        var appliedThreeMismatch = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.VerifyAppliedMigrations(
                knownThreePlan,
                [initialMigrationId, actualResultInputsMigrationId, sessionReminderStepsMigrationId]
            )
        );
        Assert.Equal("AppliedMigrationMismatch", appliedThreeMismatch.FailureKind);

        var appliedFourMismatch = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.VerifyAppliedMigrations(
                knownFourPlan,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    telegramReplyOutboxMigrationId,
                ]
            )
        );
        Assert.Equal("AppliedMigrationMismatch", appliedFourMismatch.FailureKind);

        var knownFivePlan = ReadProvisioningMigrationTarget.Resolve(
            profileId,
            manifest,
            [
                initialMigrationId,
                actualResultInputsMigrationId,
                sessionReminderStepsMigrationId,
                telegramReplyOutboxMigrationId,
                aiQuotaReservationMigrationId,
            ],
            hasCustomSeedAction: true
        );
        Assert.Equal(actualResultInputsMigrationId, knownFivePlan.TargetMigration);
        Assert.Equal(
            [initialMigrationId, actualResultInputsMigrationId],
            knownFivePlan.ExpectedMigrations
        );

        var appliedFiveMismatch = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.VerifyAppliedMigrations(
                knownFivePlan,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    telegramReplyOutboxMigrationId,
                    aiQuotaReservationMigrationId,
                ]
            )
        );
        Assert.Equal("AppliedMigrationMismatch", appliedFiveMismatch.FailureKind);

        var knownSixPlan = ReadProvisioningMigrationTarget.Resolve(
            profileId,
            manifest,
            [
                initialMigrationId,
                actualResultInputsMigrationId,
                sessionReminderStepsMigrationId,
                telegramReplyOutboxMigrationId,
                aiQuotaReservationMigrationId,
                inventoryReceiptJournalMigrationId,
            ],
            hasCustomSeedAction: true
        );
        Assert.Equal(actualResultInputsMigrationId, knownSixPlan.TargetMigration);
        Assert.Equal(
            [initialMigrationId, actualResultInputsMigrationId],
            knownSixPlan.ExpectedMigrations
        );

        var appliedSixMismatch = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.VerifyAppliedMigrations(
                knownSixPlan,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    telegramReplyOutboxMigrationId,
                    aiQuotaReservationMigrationId,
                    inventoryReceiptJournalMigrationId,
                ]
            )
        );
        Assert.Equal("AppliedMigrationMismatch", appliedSixMismatch.FailureKind);

        var knownSevenPlan = ReadProvisioningMigrationTarget.Resolve(
            profileId,
            manifest,
            [
                initialMigrationId,
                actualResultInputsMigrationId,
                sessionReminderStepsMigrationId,
                telegramReplyOutboxMigrationId,
                aiQuotaReservationMigrationId,
                inventoryReceiptJournalMigrationId,
                telegramReceiptOutboxLinkMigrationId,
            ],
            hasCustomSeedAction: true
        );
        Assert.Equal(actualResultInputsMigrationId, knownSevenPlan.TargetMigration);
        Assert.Equal(
            [initialMigrationId, actualResultInputsMigrationId],
            knownSevenPlan.ExpectedMigrations
        );

        var appliedSevenMismatch = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.VerifyAppliedMigrations(
                knownSevenPlan,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    telegramReplyOutboxMigrationId,
                    aiQuotaReservationMigrationId,
                    inventoryReceiptJournalMigrationId,
                    telegramReceiptOutboxLinkMigrationId,
                ]
            )
        );
        Assert.Equal("AppliedMigrationMismatch", appliedSevenMismatch.FailureKind);

        var extraEighth = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    telegramReplyOutboxMigrationId,
                    aiQuotaReservationMigrationId,
                    inventoryReceiptJournalMigrationId,
                    telegramReceiptOutboxLinkMigrationId,
                    "20270101000002_ExtraEighth",
                ],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", extraEighth.FailureKind);

        var missingSixth = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    telegramReplyOutboxMigrationId,
                    aiQuotaReservationMigrationId,
                    telegramReceiptOutboxLinkMigrationId,
                ],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", missingSixth.FailureKind);

        var reorderedSeventh = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    telegramReplyOutboxMigrationId,
                    aiQuotaReservationMigrationId,
                    "20261231085617_TelegramReceiptOutboxLink",
                    "20261231103857_InventoryReceiptJournal",
                ],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", reorderedSeventh.FailureKind);

        // Arbitrary third migration rejected
        var arbitraryThird = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    "20261230000000_ArbitraryExtra",
                ],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", arbitraryThird.FailureKind);

        // Unknown fourth suffix after known third rejected
        var extraFourth = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    "20261230000001_ExtraFourth",
                ],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", extraFourth.FailureKind);

        // Unknown fifth suffix after known fourth rejected
        var extraFifth = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    telegramReplyOutboxMigrationId,
                    "20261231000000_ExtraFifth",
                ],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", extraFifth.FailureKind);

        // Extra seventh migration after known sixth rejected
        var extraSeventh = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    telegramReplyOutboxMigrationId,
                    aiQuotaReservationMigrationId,
                    inventoryReceiptJournalMigrationId,
                    "20270101000001_ExtraSeventh",
                ],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", extraSeventh.FailureKind);

        // Missing fifth before known sixth rejected
        var missingFifth = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    telegramReplyOutboxMigrationId,
                    inventoryReceiptJournalMigrationId,
                ],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", missingFifth.FailureKind);

        // Extra sixth migration after known fifth rejected
        var extraSixth = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    telegramReplyOutboxMigrationId,
                    aiQuotaReservationMigrationId,
                    "20270101000000_ExtraSixth",
                ],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", extraSixth.FailureKind);

        // Gaps (missing second, third, or fourth) rejected
        var missingSecond = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [initialMigrationId, sessionReminderStepsMigrationId],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", missingSecond.FailureKind);

        var missingThird = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [initialMigrationId, actualResultInputsMigrationId, telegramReplyOutboxMigrationId],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", missingThird.FailureKind);

        var missingFourth = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    aiQuotaReservationMigrationId,
                ],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", missingFourth.FailureKind);

        // Reordered known IDs (swapped timestamps / non-canonical IDs) rejected
        var reordered = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    "20261229113734_TelegramReplyOutbox",
                    "20261230194522_SessionReminderSteps",
                ],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", reordered.FailureKind);

        var reorderedTail = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    "20261230194522_AiQuotaReservation",
                    "20261231040645_TelegramReplyOutbox",
                ],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", reorderedTail.FailureKind);

        var reorderedSixth = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                profileId,
                manifest,
                [
                    initialMigrationId,
                    actualResultInputsMigrationId,
                    sessionReminderStepsMigrationId,
                    telegramReplyOutboxMigrationId,
                    "20261231040645_InventoryReceiptJournal",
                    "20261231085617_AiQuotaReservation",
                ],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", reorderedSixth.FailureKind);
    }

    [Fact]
    public void Legacy_route_rejects_mixed_migrations_mismatched_schema_non_baseline_profiles_and_arbitrary_targets()
    {
        var assemblyMigrations = new[] { initialMigrationId, actualResultInputsMigrationId };
        var legacyManifest = ReadDatabaseManifest.LoadDefault();

        Assert.Throws<InvalidOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                ReadFixtureProfiles.BaselineId,
                legacyManifest with
                {
                    Migrations = [initialMigrationId, actualResultInputsMigrationId],
                },
                assemblyMigrations,
                hasCustomSeedAction: false
            )
        );

        Assert.Throws<InvalidOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                ReadFixtureProfiles.BaselineId,
                legacyManifest with
                {
                    SchemaSha256 = currentSchemaSha256,
                },
                assemblyMigrations,
                hasCustomSeedAction: false
            )
        );

        Assert.Throws<InvalidOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                ReadFixtureProfiles.BaselineId,
                legacyManifest with
                {
                    Migrations = ["20261299000000_ArbitraryMigration"],
                },
                assemblyMigrations,
                hasCustomSeedAction: false
            )
        );

        Assert.Throws<InvalidOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                ReadFixtureProfiles.ActualResultsId,
                legacyManifest,
                assemblyMigrations,
                hasCustomSeedAction: false
            )
        );

        Assert.Throws<InvalidOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                ReadFixtureProfiles.BrewPlanId,
                legacyManifest,
                assemblyMigrations,
                hasCustomSeedAction: false
            )
        );

        Assert.Throws<InvalidOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                ReadFixtureProfiles.BaselineId,
                legacyManifest,
                [actualResultInputsMigrationId],
                hasCustomSeedAction: false
            )
        );
    }

    [Fact]
    public void Current_custom_route_rejects_mismatched_assembly_chain_legacy_profile_and_legacy_schema()
    {
        var assemblyMigrations = new[] { initialMigrationId, actualResultInputsMigrationId };
        var actualResultsManifest = ReadFixtureProfiles
            .Resolve(ReadFixtureProfiles.ActualResultsId)
            .LoadExpectedManifest();

        var assemblyMismatch = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                ReadFixtureProfiles.ActualResultsId,
                actualResultsManifest,
                [initialMigrationId],
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", assemblyMismatch.FailureKind);

        var expectedMismatch = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                ReadFixtureProfiles.ActualResultsId,
                actualResultsManifest with
                {
                    Migrations = [initialMigrationId],
                },
                assemblyMigrations,
                hasCustomSeedAction: true
            )
        );
        Assert.Equal("AssemblyMigrationMismatch", expectedMismatch.FailureKind);

        Assert.Throws<InvalidOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                ReadFixtureProfiles.ActualResultsId,
                actualResultsManifest with
                {
                    SchemaSha256 = legacySchemaSha256,
                },
                assemblyMigrations,
                hasCustomSeedAction: true
            )
        );

        Assert.Throws<InvalidOperationException>(() =>
            ReadProvisioningMigrationTarget.Resolve(
                ReadFixtureProfiles.BaselineId,
                ReadDatabaseManifest.LoadDefault(),
                assemblyMigrations,
                hasCustomSeedAction: true
            )
        );
    }

    [Fact]
    public void Fresh_generation_guard_rejects_already_migrated_databases_and_verifies_applied_lists_on_both_routes()
    {
        Assert.Throws<InvalidOperationException>(() =>
            ReadProvisioningMigrationTarget.EnsureFreshDatabase([initialMigrationId])
        );
        Assert.Throws<InvalidOperationException>(() =>
            ReadProvisioningMigrationTarget.EnsureFreshDatabase([
                initialMigrationId,
                actualResultInputsMigrationId,
            ])
        );
        ReadProvisioningMigrationTarget.EnsureFreshDatabase([]);

        var legacyPlan = new ReadProvisioningMigrationPlan(
            ReadFixtureProfiles.BaselineId,
            initialMigrationId,
            [initialMigrationId],
            HasCustomSeedAction: false
        );
        ReadProvisioningMigrationTarget.VerifyAppliedMigrations(legacyPlan, [initialMigrationId]);
        Assert.Throws<InvalidOperationException>(() =>
            ReadProvisioningMigrationTarget.VerifyAppliedMigrations(
                legacyPlan,
                [initialMigrationId, actualResultInputsMigrationId]
            )
        );
        Assert.Throws<InvalidOperationException>(() =>
            ReadProvisioningMigrationTarget.VerifyAppliedMigrations(legacyPlan, [])
        );

        var currentPlan = new ReadProvisioningMigrationPlan(
            ReadFixtureProfiles.ActualResultsId,
            actualResultInputsMigrationId,
            [initialMigrationId, actualResultInputsMigrationId],
            HasCustomSeedAction: true
        );
        ReadProvisioningMigrationTarget.VerifyAppliedMigrations(
            currentPlan,
            [initialMigrationId, actualResultInputsMigrationId]
        );
        var appliedMismatch = Assert.Throws<ActualResultGetOperationException>(() =>
            ReadProvisioningMigrationTarget.VerifyAppliedMigrations(
                currentPlan,
                [initialMigrationId]
            )
        );
        Assert.Equal("AppliedMigrationMismatch", appliedMismatch.FailureKind);
    }

    [Fact]
    public void Legacy_ReadFixtureData_seed_touches_only_legacy_tables_and_columns()
    {
        using var context = CreateDesignTimeContext();
        var seededTables = ReadFixtureData
            .ComputeTableManifests()
            .Select(table => table.TableName)
            .ToHashSet(StringComparer.Ordinal);

        Assert.NotEmpty(seededTables);

        var secondMigrationTables = new[]
        {
            "brew_session",
            "brew_calculation",
            "calculation_measurement_input",
            "brew_measurement_selection",
        };
        foreach (var table in secondMigrationTables)
        {
            Assert.DoesNotContain(table, seededTables);
        }

        var secondMigrationColumns = new HashSet<string>(StringComparer.Ordinal)
        {
            "boil_step_id",
            "boil_step_version",
            "boil_step_status",
            "boil_started_at",
            "boil_ended_at",
        };

        var seededEntityTypes = context
            .Model.GetEntityTypes()
            .Where(entityType =>
                entityType.GetTableName() is { } tableName && seededTables.Contains(tableName)
            )
            .ToArray();

        Assert.Equal(seededTables.Count, seededEntityTypes.Length);
        foreach (var entityType in seededEntityTypes)
        {
            foreach (var property in entityType.GetProperties())
            {
                var columnName = property.GetColumnName();
                Assert.DoesNotContain(columnName, secondMigrationColumns);
            }
        }
    }

    private static BrewBotDbContext CreateDesignTimeContext()
    {
        var options = new DbContextOptionsBuilder<BrewBotDbContext>()
            .UseNpgsql(
                "Host=localhost;Database=brewbot_offline_design;Username=postgres;Password=unused",
                npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public")
            )
            .Options;
        return new BrewBotDbContext(options);
    }
}
