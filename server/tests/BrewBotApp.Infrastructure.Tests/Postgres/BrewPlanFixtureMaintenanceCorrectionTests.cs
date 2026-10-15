using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanFixtureMaintenanceCorrectionTests
{
    [Fact]
    public void Existing_root_reader_settings_are_valid_without_reading_credentials()
    {
        var root = FindRoot();
        var path = Path.Combine(root, ".env.get-tests.local");
        Assert.True(File.Exists(path));
        BrewPlanFixtureUpdateGuard.ValidateSettingsPath(path, root);
    }

    [Theory]
    [InlineData(".env")]
    [InlineData(".artifacts/other-settings.env")]
    [InlineData("../.env.get-tests.local")]
    public void A_different_settings_target_is_refused(string relative)
    {
        var root = FindRoot();
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateSettingsPath(Path.Combine(root, relative), root)
        );
    }

    [Theory]
    [InlineData("normal-own")]
    [InlineData("normal-equipment")]
    [InlineData("normal-equipment-uppercase")]
    [InlineData("recovery-other")]
    [InlineData("recovery-missing")]
    public void Other_unfinished_maintenance_cannot_be_ignored(string scenario)
    {
        using var files = new RegistryFiles();
        if (scenario is "normal-own" or "recovery-other")
        {
            File.WriteAllText(files.Own, "synthetic");
        }
        if (scenario is "normal-equipment" or "recovery-other")
        {
            File.WriteAllText(files.Other, "synthetic");
        }
        if (scenario == "normal-equipment-uppercase")
        {
            File.WriteAllText(files.UppercaseOther, "synthetic");
        }
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateRecoveryMarkers(
                files.DirectoryPath,
                scenario.StartsWith("recovery")
            )
        );
    }

    [Fact]
    public void A_matching_own_marker_is_allowed_only_in_recovery()
    {
        using var files = new RegistryFiles();
        BrewPlanFixtureUpdateGuard.ValidateRecoveryMarkers(files.DirectoryPath, false);
        File.WriteAllText(files.Own, "synthetic");
        BrewPlanFixtureUpdateGuard.ValidateRecoveryMarkers(files.DirectoryPath, true);
    }

    private static string FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (
            directory is not null
            && !File.Exists(Path.Combine(directory.FullName, "server", "BrewBotApp.slnx"))
        )
        {
            directory = directory.Parent;
        }
        return directory?.FullName ?? throw new InvalidOperationException("Repository missing.");
    }

    private sealed class RegistryFiles : IDisposable
    {
        public string DirectoryPath { get; } =
            Path.Combine(
                FindRoot(),
                ".artifacts",
                "brew-plan-fixture-maintenance",
                "marker-test-" + Guid.NewGuid().ToString("N")
            );
        public string Own =>
            Path.Combine(
                this.DirectoryPath,
                BrewPlanFixtureMaintenanceGuardTests.Generation + ".brew-plan-recovery.marker"
            );
        public string Other =>
            Path.Combine(
                this.DirectoryPath,
                BrewPlanFixtureMaintenanceGuardTests.Generation + ".equipment-recovery.marker"
            );
        public string UppercaseOther =>
            Path.Combine(this.DirectoryPath, Path.GetFileName(this.Other).ToUpperInvariant());

        public RegistryFiles() => Directory.CreateDirectory(this.DirectoryPath);

        public void Dispose()
        {
            foreach (var path in new[] { this.Own, this.Other, this.UppercaseOther })
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            Directory.Delete(this.DirectoryPath);
        }
    }
}
