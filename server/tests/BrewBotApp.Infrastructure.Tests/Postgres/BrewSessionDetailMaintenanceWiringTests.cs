using BrewBotApp.TestSupport;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewSessionDetailMaintenanceWiringTests
{
    private const string legacyCommand = "update-brew-plan-get-fixtures";
    private const string resourcesCommand = "update-brew-plan-resources-get-fixtures";
    private const string sessionDetailCommand = "update-brew-session-detail-get-fixtures";

    private static readonly string[] resourcesTables =
    [
        "app_user",
        "beer_style",
        "brew_plan",
        "brew_plan_equipment",
        "brew_plan_ingredient",
        "brew_plan_revision",
        "brew_plan_step",
        "brew_plan_water",
        "brew_plan_water_addition",
        "brew_session",
        "canonical_ingredient",
        "domain_operation",
        "equipment",
        "equipment_power",
        "inventory_item",
        "inventory_reservation",
        "measurement_device",
        "recipe",
        "recipe_ingredient",
        "recipe_step",
        "recipe_version",
        "water_profile",
    ];

    private static readonly string[] addedSessionDetailTables =
    [
        "brew_ingredient_usage",
        "brew_session_step",
        "brew_usage_revision",
    ];

    [Theory]
    [InlineData(legacyCommand)]
    [InlineData(resourcesCommand)]
    [InlineData(sessionDetailCommand)]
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

    [Theory]
    [InlineData(legacyCommand, false)]
    [InlineData(resourcesCommand, false)]
    [InlineData(sessionDetailCommand, false)]
    [InlineData(sessionDetailCommand, true)]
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
            "no-args" => [sessionDetailCommand],
            "missing-settings" =>
            [
                sessionDetailCommand,
                "--env-file",
                "synthetic-admin.env",
                "--evidence-directory",
                "synthetic-evidence",
            ],
            "blank-registry-dir" =>
            [
                sessionDetailCommand,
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
        var args = ValidArgs(sessionDetailCommand);
        args = defect switch
        {
            "missing" => args[..^1],
            "unknown-flag" => [.. args, "--fixture-profile", "brew-plan-resources-v1"],
            "duplicate-flag" => [.. args, "--settings-file", "another.env"],
            "duplicate-recover" => [.. args, "--recover", "--recover"],
            "wrong-command" => ["UPDATE-BREW-SESSION-DETAIL-GET-FIXTURES", .. args.Skip(1)],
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
        var args = ValidArgs(sessionDetailCommand);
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
                    Assert.Same(BrewPlanFixtureTransitionDefinition.SessionDetail, definition);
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
    public void Session_detail_composition_uses_exact_disconnected_24_command_batch()
    {
        var updater = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.SessionDetail
        );
        using var batch = updater.CreateBatch();
        IBrewSessionDetailFixtureBatchFactory detailFactory =
            new BrewSessionDetailFixtureBatchFactory();
        var sharedFactory = Assert.IsAssignableFrom<IBrewPlanFixtureBatchFactory>(detailFactory);
        using var accepted = sharedFactory.CreateBatch();

        Assert.Null(batch.Connection);
        Assert.Null(batch.Transaction);
        Assert.False(batch.EnableErrorBarriers);
        Assert.Equal(24, batch.BatchCommands.Count);

        var expectedCommands = accepted.BatchCommands.Cast<NpgsqlBatchCommand>().ToArray();
        var actualCommands = batch.BatchCommands.Cast<NpgsqlBatchCommand>().ToArray();
        Assert.Equal(
            expectedCommands.Select(command => command.CommandText),
            actualCommands.Select(command => command.CommandText)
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
    public void Lock_inventory_contains_the_full_25_target_table_set_and_preserves_predecessors()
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

        Assert.Equal(18, legacy.GetTransitionTableNames().Count);
        Assert.Equal(
            resourcesTables,
            resources.GetTransitionTableNames().Order(StringComparer.Ordinal)
        );
        Assert.Equal(
            resourcesTables.Concat(addedSessionDetailTables).Order(StringComparer.Ordinal),
            sessionDetail.GetTransitionTableNames().Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public void Grants_are_limited_to_exact_three_session_detail_tables_and_pinned_reader()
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
    }

    [Fact]
    public void Strict_acl_checks_are_enabled_for_session_detail_and_preserved_for_prior_transitions()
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

        Assert.False(legacy.UsesResourceGrantChecks);
        Assert.True(resources.UsesResourceGrantChecks);
        Assert.True(sessionDetail.UsesResourceGrantChecks);
    }

    [Fact]
    public async Task Session_detail_updater_rejects_null_options_and_non_default_registry_before_db_access()
    {
        var updater = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.SessionDetail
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
