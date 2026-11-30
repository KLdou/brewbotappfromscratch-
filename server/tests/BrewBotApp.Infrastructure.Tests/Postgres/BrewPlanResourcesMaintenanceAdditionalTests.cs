using BrewBotApp.TestSupport;
using BrewBotApp.TestSupport.Postgres.Reads;
using Npgsql;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanResourcesMaintenanceAdditionalTests
{
    private const string resourcesCommand = "update-brew-plan-resources-get-fixtures";

    [Theory]
    [InlineData("no-args")]
    [InlineData("missing-settings")]
    [InlineData("blank-registry-dir")]
    public async Task Entry_point_returns_usage_code_before_runtime_for_invalid_arguments(
        string defect
    )
    {
        string[] args = defect switch
        {
            "no-args" => [resourcesCommand],
            "missing-settings" =>
            [
                resourcesCommand,
                "--env-file",
                "synthetic-admin.env",
                "--evidence-directory",
                "synthetic-evidence",
            ],
            "blank-registry-dir" =>
            [
                resourcesCommand,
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

    [Fact]
    public async Task Shared_CLI_path_returns_one_without_rethrowing_when_updater_fails()
    {
        string[] args =
        [
            resourcesCommand,
            "--settings-file",
            "synthetic-settings.env",
            "--env-file",
            "synthetic-admin.env",
            "--evidence-directory",
            "synthetic-evidence",
        ];

        var exit = await Program.RunBrewPlanMaintenanceAsync(
            args,
            definition =>
            {
                Assert.Same(BrewPlanFixtureTransitionDefinition.Resources, definition);
                return new FailingUpdater();
            }
        );

        Assert.Equal(1, exit);
    }

    [Fact]
    public void Public_updater_constructor_preserves_legacy_defaults_and_resources_factory_supports_both_interfaces()
    {
        var legacyFromCtor = new BrewPlanReadFixtureUpdater(
            new BrewPlanFixtureRecoveryStore(),
            new BrewPlanFixtureBatchFactory()
        );
        IBrewPlanResourcesFixtureBatchFactory resourcesTyped =
            new BrewPlanResourcesFixtureBatchFactory();
        IBrewPlanFixtureBatchFactory baseTyped = (IBrewPlanFixtureBatchFactory)resourcesTyped;

        using var legacyBatch = legacyFromCtor.CreateBatch();
        using var resourceBatch = baseTyped.CreateBatch();

        Assert.Equal(18, legacyFromCtor.GetTransitionTableNames().Count);
        Assert.Equal(48, legacyBatch.BatchCommands.Count);
        Assert.Equal(28, resourceBatch.BatchCommands.Count);
        Assert.Equal(
            "GRANT SELECT ON TABLE \"brew\".\"brew_plan_step\", \"brew\".\"brew_session\" TO \"bbgetr_3569b40545ab702eed6149f26a7fb217\"",
            legacyFromCtor.CreateGrantSql()
        );
    }

    [Fact]
    public async Task Resources_updater_rejects_null_options_and_non_default_registry_before_db_access()
    {
        var updater = BrewPlanReadFixtureUpdater.CreateForTransition(
            BrewPlanFixtureTransitionDefinition.Resources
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

    private sealed class FailingUpdater : IBrewPlanReadFixtureUpdater
    {
        public Task<BrewPlanFixtureUpdateResult> UpdateAsync(
            BrewPlanFixtureUpdateOptions options,
            CancellationToken cancellationToken = default
        ) => throw new InvalidOperationException("Synthetic failure with Password=do-not-leak.");
    }
}
