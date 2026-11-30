using BrewBotApp.TestSupport;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanResourcesMaintenanceWiringTests
{
    private const string legacyCommand = "update-brew-plan-get-fixtures";
    private const string resourcesCommand = "update-brew-plan-resources-get-fixtures";

    private static readonly string[] legacyTables =
    [
        "app_user",
        "beer_style",
        "brew_plan",
        "brew_plan_ingredient",
        "brew_plan_revision",
        "brew_plan_step",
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
    ];

    private static readonly string[] resourcesTables =
    [
        "brew_plan_equipment",
        "brew_plan_water",
        "brew_plan_water_addition",
        "water_profile",
    ];

    [Theory]
    [InlineData(legacyCommand)]
    [InlineData(resourcesCommand)]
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
    [InlineData(resourcesCommand, true)]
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
                var expected =
                    command == legacyCommand
                        ? BrewPlanFixtureTransitionDefinition.Legacy
                        : BrewPlanFixtureTransitionDefinition.Resources;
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
        var args = ValidArgs(resourcesCommand);
        args = defect switch
        {
            "missing" => args[..^1],
            "unknown-flag" => [.. args, "--fixture-profile", "baseline-v1"],
            "duplicate-flag" => [.. args, "--settings-file", "another.env"],
            "duplicate-recover" => [.. args, "--recover", "--recover"],
            "wrong-command" => ["UPDATE-BREW-PLAN-RESOURCES-GET-FIXTURES", .. args.Skip(1)],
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
    public void Resources_composition_uses_exact_disconnected_batch()
    {
        var updater = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Resources
        );
        using var batch = updater.CreateBatch();
        using var accepted = new BrewPlanResourcesFixtureBatchFactory().CreateBatch();

        Assert.Null(batch.Connection);
        Assert.Null(batch.Transaction);
        Assert.False(batch.EnableErrorBarriers);
        Assert.Equal(28, batch.BatchCommands.Count);
        var expectedCommands = accepted.BatchCommands.Cast<NpgsqlBatchCommand>();
        var actualCommands = batch.BatchCommands.Cast<NpgsqlBatchCommand>();
        Assert.Equal(
            expectedCommands.Select(command => command.CommandText),
            actualCommands.Select(command => command.CommandText)
        );
        Assert.Equal(
            expectedCommands.Select(command => command.Parameters[0].Value),
            actualCommands.Select(command => command.Parameters[0].Value)
        );
    }

    [Fact]
    public void Lock_inventory_contains_the_full_target_table_set_for_each_transition()
    {
        var legacy = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Legacy
        );
        var resources = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Resources
        );

        Assert.Equal(legacyTables, legacy.GetTransitionTableNames().Order(StringComparer.Ordinal));
        Assert.Equal(
            legacyTables.Concat(resourcesTables).Order(StringComparer.Ordinal),
            resources.GetTransitionTableNames().Order(StringComparer.Ordinal)
        );
    }

    [Fact]
    public void Grants_are_limited_to_exact_resource_tables_and_pinned_reader()
    {
        var updater = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Resources
        );

        Assert.Equal(
            "GRANT SELECT ON TABLE \"brew\".\"brew_plan_equipment\", \"brew\".\"brew_plan_water\", \"brew\".\"brew_plan_water_addition\", \"brew\".\"water_profile\" TO \"bbgetr_3569b40545ab702eed6149f26a7fb217\"",
            updater.CreateGrantSql()
        );
    }

    [Fact]
    public void Legacy_composition_preserves_its_48_commands_and_two_grants()
    {
        var updater = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Legacy
        );
        using var batch = updater.CreateBatch();

        Assert.Equal(48, batch.BatchCommands.Count);
        Assert.Equal(
            "GRANT SELECT ON TABLE \"brew\".\"brew_plan_step\", \"brew\".\"brew_session\" TO \"bbgetr_3569b40545ab702eed6149f26a7fb217\"",
            updater.CreateGrantSql()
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
}
