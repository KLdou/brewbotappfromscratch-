using BrewBotApp.TestSupport;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

[CollectionDefinition("Inventory history maintenance console", DisableParallelization = true)]
public sealed class InventoryHistoryMaintenanceConsoleCollection;

[Collection("Inventory history maintenance console")]
public sealed class InventoryHistoryMaintenanceWiringTests
{
    private const string legacyCommand = "update-brew-plan-get-fixtures";
    private const string resourcesCommand = "update-brew-plan-resources-get-fixtures";
    private const string sessionDetailCommand = "update-brew-session-detail-get-fixtures";
    private const string measurementCommand = "update-brew-measurement-get-fixtures";
    private const string inventoryHistoryCommand = "update-inventory-history-get-fixtures";

    private static readonly string[] measurementTables =
    [
        "app_user",
        "beer_style",
        "brew_ingredient_usage",
        "brew_measurement",
        "brew_measurement_selection",
        "brew_plan",
        "brew_plan_equipment",
        "brew_plan_ingredient",
        "brew_plan_revision",
        "brew_plan_step",
        "brew_plan_water",
        "brew_plan_water_addition",
        "brew_session",
        "brew_session_step",
        "brew_usage_revision",
        "canonical_ingredient",
        "domain_operation",
        "equipment",
        "equipment_power",
        "inventory_item",
        "inventory_reservation",
        "measurement_correction",
        "measurement_device",
        "measurement_revision",
        "recipe",
        "recipe_ingredient",
        "recipe_step",
        "recipe_version",
        "water_profile",
    ];

    private static readonly string[] addedInventoryHistoryTables = ["inventory_transaction"];

    [Theory]
    [InlineData(legacyCommand)]
    [InlineData(resourcesCommand)]
    [InlineData(sessionDetailCommand)]
    [InlineData(measurementCommand)]
    [InlineData(inventoryHistoryCommand)]
    public async Task Entry_point_recognizes_named_transition_and_refuses_foreign_registry(
        string command
    )
    {
        var args = ValidArgs(command)
            .Concat(["--registry-dir", "foreign-registry-synthetic"])
            .ToArray();

        var exit = await Program.Main(args);

        Assert.Equal(1, exit);
    }

    [Fact]
    public async Task Entry_point_help_documents_inventory_history_command_and_preserves_prior_commands()
    {
        var originalError = Console.Error;
        using var writer = new StringWriter();
        var captured = TextWriter.Synchronized(writer);
        int exit;
        Console.SetError(captured);
        try
        {
            exit = await Program.Main(["--help"]);
            captured.Flush();
        }
        finally
        {
            Console.SetError(originalError);
        }

        var helpText = writer.ToString();
        Assert.Equal(2, exit);
        Assert.Contains(
            "update-brew-plan-get-fixtures --settings-file path --env-file path --evidence-directory path [--registry-dir path] [--recover]",
            helpText,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "update-brew-plan-resources-get-fixtures --settings-file path --env-file path --evidence-directory path [--registry-dir path] [--recover]",
            helpText,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "update-brew-session-detail-get-fixtures --settings-file path --env-file path --evidence-directory path [--registry-dir path] [--recover]",
            helpText,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "update-brew-measurement-get-fixtures --settings-file path --env-file path --evidence-directory path [--registry-dir path] [--recover]",
            helpText,
            StringComparison.Ordinal
        );
        Assert.Contains(
            "update-inventory-history-get-fixtures --settings-file path --env-file path --evidence-directory path [--registry-dir path] [--recover]",
            helpText,
            StringComparison.Ordinal
        );
    }

    [Theory]
    [InlineData(legacyCommand, false)]
    [InlineData(resourcesCommand, false)]
    [InlineData(sessionDetailCommand, false)]
    [InlineData(measurementCommand, false)]
    [InlineData(inventoryHistoryCommand, false)]
    [InlineData(inventoryHistoryCommand, true)]
    public async Task Shared_CLI_path_forwards_only_the_named_transition_and_exact_options(
        string command,
        bool recover
    )
    {
        var updater = new RecordingUpdater();
        var args = ValidArgs(command);
        if (recover)
        {
            args = [.. args, "--recover"];
        }

        var exit = await Program.RunBrewPlanMaintenanceAsync(
            args,
            definition =>
            {
                var expected = command switch
                {
                    legacyCommand => BrewPlanFixtureTransitionDefinition.Legacy,
                    resourcesCommand => BrewPlanFixtureTransitionDefinition.Resources,
                    sessionDetailCommand => BrewPlanFixtureTransitionDefinition.SessionDetail,
                    measurementCommand => BrewPlanFixtureTransitionDefinition.Measurement,
                    inventoryHistoryCommand => BrewPlanFixtureTransitionDefinition.InventoryHistory,
                    _ => throw new ArgumentOutOfRangeException(nameof(command)),
                };
                Assert.Same(expected, definition);
                return updater;
            }
        );

        Assert.Equal(0, exit);
        var options = Assert.Single(updater.Calls);
        Assert.Equal(
            new BrewPlanFixtureUpdateOptions(
                "synthetic-settings.env",
                "synthetic-admin.env",
                "synthetic-evidence",
                Path.GetFullPath(ReadDatabaseRegistry.DefaultRegistryDirectory),
                recover
            ),
            options
        );
    }

    [Theory]
    [InlineData("no-args")]
    [InlineData("missing-settings")]
    [InlineData("blank-registry-dir")]
    public async Task Entry_point_returns_usage_failure_before_runtime_for_invalid_arguments(
        string defect
    )
    {
        string[] args = defect switch
        {
            "no-args" => [inventoryHistoryCommand],
            "missing-settings" =>
            [
                inventoryHistoryCommand,
                "--env-file",
                "synthetic-admin.env",
                "--evidence-directory",
                "synthetic-evidence",
            ],
            "blank-registry-dir" =>
            [
                inventoryHistoryCommand,
                "--settings-file",
                "synthetic-settings.env",
                "--env-file",
                "synthetic-admin.env",
                "--evidence-directory",
                "synthetic-evidence",
                "--registry-dir",
                " ",
            ],
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };

        var exit = await Program.Main(args);

        Assert.Equal(2, exit);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("unknown-flag")]
    [InlineData("duplicate-flag")]
    [InlineData("duplicate-recover")]
    [InlineData("wrong-command")]
    [InlineData("blank-value")]
    [InlineData("flag-instead-of-value")]
    public async Task Invalid_arguments_return_usage_failure_before_constructing_an_updater(
        string defect
    )
    {
        var args = ValidArgs(inventoryHistoryCommand);
        args = defect switch
        {
            "missing" => args[..^1],
            "unknown-flag" => [.. args, "--fixture-profile", "brew-measurement-v1"],
            "duplicate-flag" => [.. args, "--settings-file", "another.env"],
            "duplicate-recover" => [.. args, "--recover", "--recover"],
            "wrong-command" => ["UPDATE-INVENTORY-HISTORY-GET-FIXTURES", .. args.Skip(1)],
            "blank-value" => [.. args[..^1], " "],
            "flag-instead-of-value" => [.. args[..^1], "--recover"],
            _ => throw new ArgumentOutOfRangeException(nameof(defect)),
        };
        var factoryCalls = 0;

        var exit = await Program.RunBrewPlanMaintenanceAsync(
            args,
            _ =>
            {
                factoryCalls++;
                return new RecordingUpdater();
            }
        );

        Assert.Equal(2, exit);
        Assert.Equal(0, factoryCalls);
    }

    [Fact]
    public async Task Shared_CLI_path_returns_one_and_redacts_runtime_exception_messages()
    {
        var args = ValidArgs(inventoryHistoryCommand);
        var originalError = Console.Error;
        using var writer = new StringWriter();
        var captured = TextWriter.Synchronized(writer);
        int exit;
        Console.SetError(captured);
        try
        {
            exit = await Program.RunBrewPlanMaintenanceAsync(
                args,
                definition =>
                {
                    Assert.Same(BrewPlanFixtureTransitionDefinition.InventoryHistory, definition);
                    return new FailingUpdater();
                }
            );
            captured.Flush();
        }
        finally
        {
            Console.SetError(originalError);
        }

        var errorText = writer.ToString();
        Assert.Equal(1, exit);
        Assert.Contains(
            "BrewPlan maintenance failed (InvalidOperationException): Operation rejected or could not be completed; inspect protected local evidence.",
            errorText,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("do-not-leak", errorText, StringComparison.Ordinal);
        Assert.DoesNotContain("Host=secret", errorText, StringComparison.Ordinal);
    }

    [Fact]
    public void Inventory_history_composition_uses_exact_disconnected_12_command_batch()
    {
        var updater = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.InventoryHistory
        );
        using var batch = updater.CreateBatch();
        IInventoryHistoryFixtureBatchFactory inventoryFactory =
            new InventoryHistoryFixtureBatchFactory();
        var sharedFactory = Assert.IsAssignableFrom<IBrewPlanFixtureBatchFactory>(inventoryFactory);
        using var accepted = sharedFactory.CreateBatch();

        Assert.Null(batch.Connection);
        Assert.Null(batch.Transaction);
        Assert.False(batch.EnableErrorBarriers);
        Assert.Equal(12, batch.BatchCommands.Count);

        var expectedCommands = accepted.BatchCommands.Cast<NpgsqlBatchCommand>().ToArray();
        var actualCommands = batch.BatchCommands.Cast<NpgsqlBatchCommand>().ToArray();
        Assert.Equal(
            expectedCommands.Select(command => command.CommandText),
            actualCommands.Select(command => command.CommandText)
        );
        Assert.Equal(
            6,
            actualCommands
                .Take(6)
                .Count(c =>
                    c.CommandText.StartsWith(
                        "INSERT INTO brew.domain_operation",
                        StringComparison.Ordinal
                    )
                )
        );
        Assert.Equal(
            6,
            actualCommands
                .Skip(6)
                .Take(6)
                .Count(c =>
                    c.CommandText.StartsWith(
                        "INSERT INTO brew.inventory_transaction",
                        StringComparison.Ordinal
                    )
                )
        );

        for (var i = 0; i < expectedCommands.Length; i++)
        {
            Assert.Equal(expectedCommands[i].Parameters.Count, actualCommands[i].Parameters.Count);
            for (var p = 0; p < expectedCommands[i].Parameters.Count; p++)
            {
                Assert.Equal(
                    expectedCommands[i].Parameters[p].ParameterName,
                    actualCommands[i].Parameters[p].ParameterName
                );
                Assert.Equal(
                    expectedCommands[i].Parameters[p].NpgsqlDbType,
                    actualCommands[i].Parameters[p].NpgsqlDbType
                );
                Assert.Equal(
                    expectedCommands[i].Parameters[p].Value,
                    actualCommands[i].Parameters[p].Value
                );
            }
        }
    }

    [Fact]
    public void Lock_inventory_contains_the_full_30_target_table_set_and_preserves_predecessors()
    {
        var legacy = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Legacy
        );
        var resources = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Resources
        );
        var sessionDetail = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.SessionDetail
        );
        var measurement = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Measurement
        );
        var inventoryHistory = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.InventoryHistory
        );

        Assert.Equal(18, legacy.GetTransitionTableNames().Count);
        Assert.Equal(22, resources.GetTransitionTableNames().Count);
        Assert.Equal(25, sessionDetail.GetTransitionTableNames().Count);
        Assert.Equal(
            measurementTables,
            measurement.GetTransitionTableNames().Order(StringComparer.Ordinal)
        );
        Assert.Equal(
            measurementTables.Concat(addedInventoryHistoryTables).Order(StringComparer.Ordinal),
            inventoryHistory.GetTransitionTableNames().Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public void Grants_are_limited_to_exact_one_inventory_transaction_table_and_pinned_reader()
    {
        var legacy = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Legacy
        );
        var resources = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Resources
        );
        var sessionDetail = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.SessionDetail
        );
        var measurement = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Measurement
        );
        var inventoryHistory = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.InventoryHistory
        );

        Assert.Equal(
            "GRANT SELECT ON TABLE \"brew\".\"brew_plan_step\", \"brew\".\"brew_session\" TO \"bbgetr_3569b40545ab702eed6149f26a7fb217\"",
            legacy.CreateGrantSql()
        );
        Assert.Equal(
            "GRANT SELECT ON TABLE \"brew\".\"brew_plan_equipment\", \"brew\".\"brew_plan_water\", \"brew\".\"brew_plan_water_addition\", \"brew\".\"water_profile\" TO \"bbgetr_3569b40545ab702eed6149f26a7fb217\"",
            resources.CreateGrantSql()
        );
        Assert.Equal(
            "GRANT SELECT ON TABLE \"brew\".\"brew_ingredient_usage\", \"brew\".\"brew_session_step\", \"brew\".\"brew_usage_revision\" TO \"bbgetr_3569b40545ab702eed6149f26a7fb217\"",
            sessionDetail.CreateGrantSql()
        );
        Assert.Equal(
            "GRANT SELECT ON TABLE \"brew\".\"brew_measurement\", \"brew\".\"brew_measurement_selection\", \"brew\".\"measurement_correction\", \"brew\".\"measurement_revision\" TO \"bbgetr_3569b40545ab702eed6149f26a7fb217\"",
            measurement.CreateGrantSql()
        );
        Assert.Equal(
            "GRANT SELECT ON TABLE \"brew\".\"inventory_transaction\" TO \"bbgetr_3569b40545ab702eed6149f26a7fb217\"",
            inventoryHistory.CreateGrantSql()
        );
    }

    [Fact]
    public void Strict_acl_checks_are_enabled_for_inventory_history_and_preserved_for_prior_transitions()
    {
        var legacy = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Legacy
        );
        var resources = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Resources
        );
        var sessionDetail = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.SessionDetail
        );
        var measurement = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Measurement
        );
        var inventoryHistory = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.InventoryHistory
        );

        Assert.False(legacy.UsesResourceGrantChecks);
        Assert.True(resources.UsesResourceGrantChecks);
        Assert.True(sessionDetail.UsesResourceGrantChecks);
        Assert.True(measurement.UsesResourceGrantChecks);
        Assert.True(inventoryHistory.UsesResourceGrantChecks);
        Assert.False(legacy.VerifiesCandidateReaderAddedGrants);
        Assert.False(resources.VerifiesCandidateReaderAddedGrants);
        Assert.True(sessionDetail.VerifiesCandidateReaderAddedGrants);
        Assert.True(measurement.VerifiesCandidateReaderAddedGrants);
        Assert.True(inventoryHistory.VerifiesCandidateReaderAddedGrants);
    }

    [Fact]
    public async Task Inventory_history_updater_rejects_null_options_and_non_default_registry_before_db_access()
    {
        var updater = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.InventoryHistory
        );

        await Assert.ThrowsAsync<ArgumentNullException>(() => updater.UpdateAsync(null!));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            updater.UpdateAsync(
                new BrewPlanFixtureUpdateOptions(
                    "synthetic-settings.env",
                    "synthetic-admin.env",
                    ".artifacts/brew-plan-fixtures-01/non-existent-run",
                    "foreign-registry-synthetic",
                    Recover: false
                )
            )
        );
    }

    private static string[] ValidArgs(string command) =>
        [
            command,
            "--settings-file",
            "synthetic-settings.env",
            "--env-file",
            "synthetic-admin.env",
            "--evidence-directory",
            "synthetic-evidence",
        ];

    private sealed class RecordingUpdater : IBrewPlanReadFixtureUpdater
    {
        public List<BrewPlanFixtureUpdateOptions> Calls { get; } = [];

        public Task<BrewPlanFixtureUpdateResult> UpdateAsync(
            BrewPlanFixtureUpdateOptions options,
            CancellationToken cancellationToken = default
        )
        {
            this.Calls.Add(options);
            return Task.FromResult(
                new BrewPlanFixtureUpdateResult(
                    "synthetic-db",
                    "synthetic-generation",
                    "synthetic-reader",
                    "synthetic-hash",
                    options.Recover
                )
            );
        }
    }

    private sealed class FailingUpdater : IBrewPlanReadFixtureUpdater
    {
        public Task<BrewPlanFixtureUpdateResult> UpdateAsync(
            BrewPlanFixtureUpdateOptions options,
            CancellationToken cancellationToken = default
        ) =>
            throw new InvalidOperationException(
                "Synthetic failure with Host=secret;Password=do-not-leak."
            );
    }
}
