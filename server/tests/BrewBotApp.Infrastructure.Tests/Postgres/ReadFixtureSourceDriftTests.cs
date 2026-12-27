using System.Diagnostics;
using BrewBotApp.TestSupport;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ReadFixtureSourceDriftTests
{
    [Theory]
    [InlineData("baseline", "fixture", "brew-plan-v1")]
    [InlineData("candidate", "fixture", "brew-plan-v1")]
    [InlineData("migration", "migration", "brew-plan-v1")]
    [InlineData("actual-result-migration", "migration", "brew-plan-v1")]
    [InlineData("model-snapshot", "migration", "brew-plan-v1")]
    [InlineData("resources", "fixture", "brew-plan-resources-v1")]
    [InlineData("resource-query", "fixture", "brew-plan-resources-v1")]
    [InlineData("detail-encoder", "fixture", "brew-session-detail-v1")]
    [InlineData("detail-query", "fixture", "brew-session-detail-v1")]
    [InlineData("measurement-encoder", "fixture", "brew-measurement-v1")]
    [InlineData("measurement-query", "fixture", "brew-measurement-v1")]
    [InlineData("history-data", "fixture", "inventory-history-v1")]
    [InlineData("history-encoder", "fixture", "inventory-history-v1")]
    [InlineData("history-profile-data", "fixture", "inventory-history-v1")]
    [InlineData("history-query", "fixture", "inventory-history-v1")]
    [InlineData("history-profile", "fixture", "inventory-history-v1")]
    [InlineData("actual-session-query", "fixture", "actual-results-v1")]
    [InlineData("actual-session-encoder", "fixture", "actual-results-v1")]
    [InlineData("actual-ids", "fixture", "actual-results-v1")]
    [InlineData("actual-data", "fixture", "actual-results-v1")]
    [InlineData("actual-encoder", "fixture", "actual-results-v1")]
    [InlineData("actual-profile-data", "fixture", "actual-results-v1")]
    [InlineData("actual-query", "fixture", "actual-results-v1")]
    [InlineData("actual-profile", "fixture", "actual-results-v1")]
    [InlineData("analysis-ids", "fixture", "session-analysis-v1")]
    [InlineData("analysis-data", "fixture", "session-analysis-v1")]
    [InlineData("analysis-encoder", "fixture", "session-analysis-v1")]
    [InlineData("analysis-profile-data", "fixture", "session-analysis-v1")]
    [InlineData("analysis-query", "fixture", "session-analysis-v1")]
    [InlineData("analysis-profile", "fixture", "session-analysis-v1")]
    public async Task Candidate_generation_detects_source_drift_without_changing_fixture_data(
        string source,
        string fingerprint,
        string profileId
    )
    {
        using var mirror = new SourceMirror();
        var fileName = profileId switch
        {
            "brew-plan-resources-v1" => "brew-plan-resources-fixtures.manifest.json",
            "brew-session-detail-v1" => "brew-session-detail-fixtures.manifest.json",
            "brew-measurement-v1" => "brew-measurement-fixtures.manifest.json",
            "inventory-history-v1" => "inventory-history-fixtures.manifest.json",
            "actual-results-v1" => "actual-results-fixtures.manifest.json",
            "session-analysis-v1" => "session-analysis-fixtures.manifest.json",
            _ => "brew-plan-fixtures.manifest.json",
        };
        var target = Path.Combine(mirror.Directory, fileName);
        var initial = await mirror.Generate(target, profileId);
        Assert.Equal(0, initial.ExitCode);
        var before = ReadDatabaseManifest.FromJson(File.ReadAllText(target));
        var changedPath = source switch
        {
            "baseline" => Path.Combine(mirror.SupportRoot, "Fixtures/Reads/ReadFixtureData.cs"),
            "candidate" => Path.Combine(
                mirror.SupportRoot,
                "Postgres/Reads/BrewPlanFixtureQueries.cs"
            ),
            "migration" => System.IO.Directory.GetFiles(mirror.MigrationsRoot, "*.cs")[0],
            "actual-result-migration" => Path.Combine(
                mirror.MigrationsRoot,
                "20261215090725_ActualResultInputs.cs"
            ),
            "model-snapshot" => Path.Combine(
                mirror.MigrationsRoot,
                "BrewBotDbContextModelSnapshot.cs"
            ),
            "resources" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/BrewPlanResourcesFixtureData.cs"
            ),
            "resource-query" => Path.Combine(
                mirror.SupportRoot,
                "Postgres/Reads/BrewPlanResourcesFixtureQueries.cs"
            ),
            "detail-encoder" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/BrewSessionDetailFixtureEncoder.cs"
            ),
            "detail-query" => Path.Combine(
                mirror.SupportRoot,
                "Postgres/Reads/BrewSessionDetailFixtureQueries.cs"
            ),
            "measurement-encoder" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/BrewMeasurementFixtureEncoder.cs"
            ),
            "measurement-query" => Path.Combine(
                mirror.SupportRoot,
                "Postgres/Reads/BrewMeasurementFixtureQueries.cs"
            ),
            "history-data" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/InventoryHistoryFixtureData.cs"
            ),
            "history-encoder" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/InventoryHistoryFixtureEncoder.cs"
            ),
            "history-profile-data" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/InventoryHistoryFixtureProfileData.cs"
            ),
            "history-query" => Path.Combine(
                mirror.SupportRoot,
                "Postgres/Reads/InventoryHistoryFixtureQueries.cs"
            ),
            "history-profile" => Path.Combine(
                mirror.SupportRoot,
                "Postgres/Reads/InventoryHistoryReadFixtureProfile.cs"
            ),
            "actual-session-query" => Path.Combine(
                mirror.SupportRoot,
                "Postgres/Reads/ActualResultSessionFixtureQueries.cs"
            ),
            "actual-session-encoder" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/ActualResultSessionFixtureEncoder.cs"
            ),
            "actual-ids" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/ActualResultFixtureIds.cs"
            ),
            "actual-data" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/ActualResultFixtureData.cs"
            ),
            "actual-encoder" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/ActualResultFixtureEncoder.cs"
            ),
            "actual-profile-data" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/ActualResultFixtureProfileData.cs"
            ),
            "actual-query" => Path.Combine(
                mirror.SupportRoot,
                "Postgres/Reads/ActualResultFixtureQueries.cs"
            ),
            "actual-profile" => Path.Combine(
                mirror.SupportRoot,
                "Postgres/Reads/ActualResultReadFixtureProfile.cs"
            ),
            "analysis-ids" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/SessionAnalysisFixtureIds.cs"
            ),
            "analysis-data" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/SessionAnalysisFixtureData.cs"
            ),
            "analysis-encoder" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/SessionAnalysisFixtureEncoder.cs"
            ),
            "analysis-profile-data" => Path.Combine(
                mirror.SupportRoot,
                "Fixtures/Reads/SessionAnalysisFixtureProfileData.cs"
            ),
            "analysis-query" => Path.Combine(
                mirror.SupportRoot,
                "Postgres/Reads/SessionAnalysisFixtureQueries.cs"
            ),
            "analysis-profile" => Path.Combine(
                mirror.SupportRoot,
                "Postgres/Reads/SessionAnalysisReadFixtureProfile.cs"
            ),
            _ => throw new ArgumentException("Unknown test source.", nameof(source)),
        };
        File.AppendAllText(changedPath, "\n// isolated behavioral source-drift probe\n");
        var changed = await mirror.Generate(target, profileId);
        Assert.Equal(0, changed.ExitCode);
        var after = ReadDatabaseManifest.FromJson(File.ReadAllText(target));
        Assert.Equal(before.FixtureSha256, after.FixtureSha256);
        Assert.Equal(before.Tables, after.Tables);
        Assert.Equal(before.SchemaSha256, after.SchemaSha256);
        Assert.Equal(before.Migrations, after.Migrations);
        if (fingerprint == "migration")
        {
            Assert.NotEqual(before.MigrationSourceSha256, after.MigrationSourceSha256);
            Assert.Equal(before.FixtureSourceSha256, after.FixtureSourceSha256);
        }
        else
        {
            Assert.NotEqual(before.FixtureSourceSha256, after.FixtureSourceSha256);
            Assert.Equal(before.MigrationSourceSha256, after.MigrationSourceSha256);
        }
    }

    [Fact]
    public async Task Baseline_generator_preserves_legacy_explicit_output_path()
    {
        using var mirror = new SourceMirror();
        var target = Path.Combine(mirror.Directory, "legacy-custom-manifest.json");
        var result = await mirror.Generate(target, ReadFixtureProfiles.BaselineId);
        Assert.Equal(0, result.ExitCode);
        Assert.Equal(16, ReadDatabaseManifest.FromJson(File.ReadAllText(target)).Tables.Count);
    }

    [Fact]
    public async Task Generate_manifest_cli_smoke_refuses_protected_target_and_preserves_marker()
    {
        using var mirror = new SourceMirror();
        var target = Path.Combine(mirror.Directory, "brew-plan-fixtures.manifest.json");
        const string marker = "owned cli smoke protected marker";
        File.WriteAllText(target, marker);

        var result = await mirror.Generate(target, ReadFixtureProfiles.BaselineId);

        Assert.Equal(1, result.ExitCode);
        Assert.Contains(
            "PostgreSQL test-support command failed (InvalidOperationException).",
            result.Output,
            StringComparison.Ordinal
        );
        Assert.Equal(marker, File.ReadAllText(target));
    }

    [Fact]
    public void In_process_manifest_generator_preserves_command_forms_relative_paths_encoding_and_argument_errors()
    {
        using var workDir = new IsolatedWorkingDirectory();

        // Both command forms with relative path against workingDirectory (no CWD mutation)
        var baselineResult = ManifestGenerationCommand.Execute(
            [
                "--generate-manifest",
                "custom-relative.json",
                "--fixture-profile",
                ReadFixtureProfiles.BaselineId,
            ],
            workDir.Directory
        );
        Assert.Equal(0, baselineResult.ExitCode);
        var baselinePath = Path.Combine(workDir.Directory, "custom-relative.json");
        Assert.Equal($"Manifest generated: {baselinePath}", baselineResult.StandardOutput);
        Assert.Equal(string.Empty, baselineResult.StandardError);
        Assert.Equal(
            16,
            ReadDatabaseManifest.FromJson(File.ReadAllText(baselinePath)).Tables.Count
        );

        // CRLF + UTF-8 without BOM for ActualResults profile
        var actualResult = ManifestGenerationCommand.Execute(
            [
                "generate-manifest",
                "actual-results-fixtures.manifest.json",
                "--fixture-profile",
                ReadFixtureProfiles.ActualResultsId,
            ],
            workDir.Directory
        );
        Assert.Equal(0, actualResult.ExitCode);
        var actualPath = Path.Combine(workDir.Directory, "actual-results-fixtures.manifest.json");
        var actualBytes = File.ReadAllBytes(actualPath);
        Assert.False(
            actualBytes.Length >= 3
                && actualBytes[0] == 0xEF
                && actualBytes[1] == 0xBB
                && actualBytes[2] == 0xBF
        );
        var actualText = File.ReadAllText(actualPath);
        Assert.Contains("\r\n", actualText, StringComparison.Ordinal);

        // Invalid argument forms fail closed without creating files
        var badArgs = ManifestGenerationCommand.Execute(
            ["generate-manifest", "--unknown-flag"],
            workDir.Directory
        );
        Assert.Equal(1, badArgs.ExitCode);
        Assert.Equal(string.Empty, badArgs.StandardOutput);
        Assert.Equal(
            "PostgreSQL test-support command failed (InvalidOperationException).",
            badArgs.StandardError
        );
        Assert.Equal(
            [Path.GetFullPath(actualPath), Path.GetFullPath(baselinePath)],
            Directory.GetFiles(workDir.Directory).OrderBy(p => p, StringComparer.Ordinal).ToArray()
        );
    }

    [Theory]
    [InlineData("brew-plan-v1", "arbitrary-manifest.json")]
    [InlineData("brew-plan-v1", "BREW-PLAN-FIXTURES.MANIFEST.JSON")]
    [InlineData("brew-plan-resources-v1", "arbitrary-manifest.json")]
    [InlineData("brew-plan-resources-v1", "BREW-PLAN-RESOURCES-FIXTURES.MANIFEST.JSON")]
    [InlineData("brew-session-detail-v1", "arbitrary-manifest.json")]
    [InlineData("brew-session-detail-v1", "BREW-SESSION-DETAIL-FIXTURES.MANIFEST.JSON")]
    [InlineData("brew-session-detail-v1", "brew-measurement-fixtures.manifest.json")]
    [InlineData("brew-session-detail-v1", "BREW-MEASUREMENT-FIXTURES.MANIFEST.JSON")]
    [InlineData(
        "brew-session-detail-v1",
        "brew-session-detail-fixtures.pre-measurement.manifest.json"
    )]
    [InlineData(
        "brew-session-detail-v1",
        "BREW-SESSION-DETAIL-FIXTURES.PRE-MEASUREMENT.MANIFEST.JSON"
    )]
    [InlineData("brew-plan-v1", "brew-measurement-fixtures.manifest.json")]
    [InlineData("brew-plan-v1", "brew-session-detail-fixtures.pre-measurement.manifest.json")]
    [InlineData("brew-plan-resources-v1", "brew-measurement-fixtures.manifest.json")]
    [InlineData(
        "brew-plan-resources-v1",
        "brew-session-detail-fixtures.pre-measurement.manifest.json"
    )]
    [InlineData("brew-measurement-v1", "arbitrary-manifest.json")]
    [InlineData("brew-measurement-v1", "BREW-MEASUREMENT-FIXTURES.MANIFEST.JSON")]
    [InlineData(
        "brew-measurement-v1",
        "brew-session-detail-fixtures.pre-measurement.manifest.json"
    )]
    [InlineData("brew-measurement-v1", "brew-session-detail-fixtures.manifest.json")]
    [InlineData("brew-measurement-v1", "inventory-history-fixtures.manifest.json")]
    [InlineData(
        "brew-measurement-v1",
        "brew-measurement-fixtures.pre-inventory-history.manifest.json"
    )]
    [InlineData("inventory-history-v1", "arbitrary-manifest.json")]
    [InlineData("inventory-history-v1", "INVENTORY-HISTORY-FIXTURES.MANIFEST.JSON")]
    [InlineData(
        "inventory-history-v1",
        "brew-measurement-fixtures.pre-inventory-history.manifest.json"
    )]
    [InlineData("inventory-history-v1", "brew-measurement-fixtures.manifest.json")]
    [InlineData("inventory-history-v1", "actual-results-fixtures.manifest.json")]
    [InlineData("actual-results-v1", "arbitrary-manifest.json")]
    [InlineData("actual-results-v1", "ACTUAL-RESULTS-FIXTURES.MANIFEST.JSON")]
    [InlineData("actual-results-v1", "inventory-history-fixtures.manifest.json")]
    [InlineData("session-analysis-v1", "arbitrary-manifest.json")]
    [InlineData("session-analysis-v1", "SESSION-ANALYSIS-FIXTURES.MANIFEST.JSON")]
    [InlineData("session-analysis-v1", "actual-results-fixtures.manifest.json")]
    public void Nonbaseline_generator_requires_exact_selected_profile_filename(
        string profileId,
        string fileName
    )
    {
        using var workDir = new IsolatedWorkingDirectory();
        var target = Path.Combine(workDir.Directory, fileName);
        File.WriteAllText(target, "owned explicit output marker");
        var result = ManifestGenerationCommand.Execute(
            ["generate-manifest", target, "--fixture-profile", profileId],
            workDir.Directory
        );
        Assert.Equal(1, result.ExitCode);
        Assert.Equal("owned explicit output marker", File.ReadAllText(target));
        Assert.Equal([Path.GetFullPath(target)], Directory.GetFiles(workDir.Directory));
    }

    [Theory]
    [InlineData("brew-plan-fixtures.manifest.json")]
    [InlineData("BREW-PLAN-FIXTURES.MANIFEST.JSON")]
    [InlineData("equipment-fixtures.predecessor.manifest.json")]
    [InlineData("EQUIPMENT-FIXTURES.PREDECESSOR.MANIFEST.JSON")]
    [InlineData("BREW-PLAN-RESOURCES-FIXTURES.MANIFEST.JSON")]
    [InlineData("BREW-PLAN-FIXTURES.PRE-RESOURCES.MANIFEST.JSON")]
    [InlineData("brew-session-detail-fixtures.manifest.json")]
    [InlineData("BREW-SESSION-DETAIL-FIXTURES.MANIFEST.JSON")]
    [InlineData("BREW-PLAN-RESOURCES-FIXTURES.PRE-SESSION-DETAIL.MANIFEST.JSON")]
    [InlineData("brew-measurement-fixtures.manifest.json")]
    [InlineData("BREW-MEASUREMENT-FIXTURES.MANIFEST.JSON")]
    [InlineData("brew-session-detail-fixtures.pre-measurement.manifest.json")]
    [InlineData("BREW-SESSION-DETAIL-FIXTURES.PRE-MEASUREMENT.MANIFEST.JSON")]
    [InlineData("inventory-history-fixtures.manifest.json")]
    [InlineData("INVENTORY-HISTORY-FIXTURES.MANIFEST.JSON")]
    [InlineData("brew-measurement-fixtures.pre-inventory-history.manifest.json")]
    [InlineData("BREW-MEASUREMENT-FIXTURES.PRE-INVENTORY-HISTORY.MANIFEST.JSON")]
    [InlineData("actual-results-fixtures.manifest.json")]
    [InlineData("ACTUAL-RESULTS-FIXTURES.MANIFEST.JSON")]
    [InlineData("session-analysis-fixtures.manifest.json")]
    [InlineData("SESSION-ANALYSIS-FIXTURES.MANIFEST.JSON")]
    public void Baseline_generator_cannot_overwrite_protected_assets_using_filename_casing(
        string fileName
    )
    {
        using var workDir = new IsolatedWorkingDirectory();
        var target = Path.Combine(workDir.Directory, fileName);
        File.WriteAllText(target, "owned protected asset marker");
        var result = ManifestGenerationCommand.Execute(
            ["generate-manifest", target, "--fixture-profile", ReadFixtureProfiles.BaselineId],
            workDir.Directory
        );
        Assert.Equal(1, result.ExitCode);
        Assert.Equal("owned protected asset marker", File.ReadAllText(target));
        Assert.Equal([Path.GetFullPath(target)], Directory.GetFiles(workDir.Directory));
    }

    [Theory]
    [InlineData(
        "brew-measurement-fixtures.manifest.json",
        "brew-measurement-fixtures.manifest.json"
    )]
    [InlineData(
        "brew-measurement-fixtures.manifest.json",
        "brew-measurement-fixtures.manifest.json."
    )]
    [InlineData(
        "brew-measurement-fixtures.manifest.json",
        "brew-measurement-fixtures.manifest.json "
    )]
    [InlineData(
        "brew-measurement-fixtures.manifest.json",
        "BREW-MEASUREMENT-FIXTURES.MANIFEST.JSON."
    )]
    [InlineData(
        "brew-measurement-fixtures.manifest.json",
        "BREW-MEASUREMENT-FIXTURES.MANIFEST.JSON "
    )]
    [InlineData(
        "brew-session-detail-fixtures.pre-measurement.manifest.json",
        "brew-session-detail-fixtures.pre-measurement.manifest.json"
    )]
    [InlineData(
        "brew-session-detail-fixtures.pre-measurement.manifest.json",
        "brew-session-detail-fixtures.pre-measurement.manifest.json."
    )]
    [InlineData(
        "brew-session-detail-fixtures.pre-measurement.manifest.json",
        "brew-session-detail-fixtures.pre-measurement.manifest.json "
    )]
    [InlineData(
        "brew-session-detail-fixtures.pre-measurement.manifest.json",
        "BREW-SESSION-DETAIL-FIXTURES.PRE-MEASUREMENT.MANIFEST.JSON."
    )]
    [InlineData(
        "brew-session-detail-fixtures.pre-measurement.manifest.json",
        "BREW-SESSION-DETAIL-FIXTURES.PRE-MEASUREMENT.MANIFEST.JSON "
    )]
    [InlineData(
        "inventory-history-fixtures.manifest.json",
        "inventory-history-fixtures.manifest.json"
    )]
    [InlineData(
        "inventory-history-fixtures.manifest.json",
        "inventory-history-fixtures.manifest.json."
    )]
    [InlineData(
        "inventory-history-fixtures.manifest.json",
        "inventory-history-fixtures.manifest.json "
    )]
    [InlineData(
        "inventory-history-fixtures.manifest.json",
        "INVENTORY-HISTORY-FIXTURES.MANIFEST.JSON."
    )]
    [InlineData(
        "inventory-history-fixtures.manifest.json",
        "INVENTORY-HISTORY-FIXTURES.MANIFEST.JSON "
    )]
    [InlineData(
        "brew-measurement-fixtures.pre-inventory-history.manifest.json",
        "brew-measurement-fixtures.pre-inventory-history.manifest.json"
    )]
    [InlineData(
        "brew-measurement-fixtures.pre-inventory-history.manifest.json",
        "brew-measurement-fixtures.pre-inventory-history.manifest.json."
    )]
    [InlineData(
        "brew-measurement-fixtures.pre-inventory-history.manifest.json",
        "brew-measurement-fixtures.pre-inventory-history.manifest.json "
    )]
    [InlineData(
        "brew-measurement-fixtures.pre-inventory-history.manifest.json",
        "BREW-MEASUREMENT-FIXTURES.PRE-INVENTORY-HISTORY.MANIFEST.JSON."
    )]
    [InlineData(
        "brew-measurement-fixtures.pre-inventory-history.manifest.json",
        "BREW-MEASUREMENT-FIXTURES.PRE-INVENTORY-HISTORY.MANIFEST.JSON "
    )]
    [InlineData("actual-results-fixtures.manifest.json", "actual-results-fixtures.manifest.json")]
    [InlineData("actual-results-fixtures.manifest.json", "actual-results-fixtures.manifest.json.")]
    [InlineData("actual-results-fixtures.manifest.json", "actual-results-fixtures.manifest.json ")]
    [InlineData("actual-results-fixtures.manifest.json", "ACTUAL-RESULTS-FIXTURES.MANIFEST.JSON.")]
    [InlineData("actual-results-fixtures.manifest.json", "ACTUAL-RESULTS-FIXTURES.MANIFEST.JSON ")]
    [InlineData(
        "session-analysis-fixtures.manifest.json",
        "session-analysis-fixtures.manifest.json"
    )]
    [InlineData(
        "session-analysis-fixtures.manifest.json",
        "session-analysis-fixtures.manifest.json."
    )]
    [InlineData(
        "session-analysis-fixtures.manifest.json",
        "session-analysis-fixtures.manifest.json "
    )]
    [InlineData(
        "session-analysis-fixtures.manifest.json",
        "SESSION-ANALYSIS-FIXTURES.MANIFEST.JSON."
    )]
    [InlineData(
        "session-analysis-fixtures.manifest.json",
        "SESSION-ANALYSIS-FIXTURES.MANIFEST.JSON "
    )]
    public void Baseline_generator_refuses_canonical_and_windows_normalized_protected_targets(
        string canonicalFileName,
        string requestedFileName
    )
    {
        using var workDir = new IsolatedWorkingDirectory();
        var canonicalPath = Path.Combine(workDir.Directory, canonicalFileName);
        var requestedPath = Path.Combine(workDir.Directory, requestedFileName);
        var markerBytes = "owned protected asset marker\n"u8.ToArray();
        File.WriteAllBytes(canonicalPath, markerBytes);

        var result = ManifestGenerationCommand.Execute(
            [
                "generate-manifest",
                requestedPath,
                "--fixture-profile",
                ReadFixtureProfiles.BaselineId,
            ],
            workDir.Directory
        );

        if (OperatingSystem.IsWindows() || requestedFileName == canonicalFileName)
        {
            Assert.Equal(1, result.ExitCode);
            Assert.Equal([Path.GetFullPath(canonicalPath)], Directory.GetFiles(workDir.Directory));
        }
        else
        {
            Assert.Equal(0, result.ExitCode);
            Assert.Equal(
                16,
                ReadDatabaseManifest.FromJson(File.ReadAllText(requestedPath)).Tables.Count
            );
        }

        Assert.Equal(markerBytes, File.ReadAllBytes(canonicalPath));
    }

    [Theory]
    [InlineData("brew-measurement-v1", "brew-measurement-fixtures.manifest.json.")]
    [InlineData("brew-measurement-v1", "brew-measurement-fixtures.manifest.json ")]
    [InlineData("brew-measurement-v1", "BREW-MEASUREMENT-FIXTURES.MANIFEST.JSON.")]
    [InlineData("inventory-history-v1", "inventory-history-fixtures.manifest.json.")]
    [InlineData("inventory-history-v1", "inventory-history-fixtures.manifest.json ")]
    [InlineData("inventory-history-v1", "INVENTORY-HISTORY-FIXTURES.MANIFEST.JSON.")]
    [InlineData("actual-results-v1", "actual-results-fixtures.manifest.json.")]
    [InlineData("actual-results-v1", "actual-results-fixtures.manifest.json ")]
    [InlineData("actual-results-v1", "ACTUAL-RESULTS-FIXTURES.MANIFEST.JSON.")]
    [InlineData("session-analysis-v1", "session-analysis-fixtures.manifest.json.")]
    [InlineData("session-analysis-v1", "session-analysis-fixtures.manifest.json ")]
    [InlineData("session-analysis-v1", "SESSION-ANALYSIS-FIXTURES.MANIFEST.JSON.")]
    public void Candidate_generator_refuses_windows_normalized_target_and_preserves_canonical_file(
        string profileId,
        string requestedFileName
    )
    {
        using var workDir = new IsolatedWorkingDirectory();
        var canonicalPath = Path.Combine(
            workDir.Directory,
            ReadFixtureProfiles.GetManifestFileName(profileId)
        );
        var requestedPath = Path.Combine(workDir.Directory, requestedFileName);
        var markerBytes = "owned candidate asset marker\n"u8.ToArray();
        File.WriteAllBytes(canonicalPath, markerBytes);

        var result = ManifestGenerationCommand.Execute(
            ["generate-manifest", requestedPath, "--fixture-profile", profileId],
            workDir.Directory
        );

        Assert.Equal(1, result.ExitCode);
        Assert.Equal(markerBytes, File.ReadAllBytes(canonicalPath));
        Assert.Equal([Path.GetFullPath(canonicalPath)], Directory.GetFiles(workDir.Directory));
    }

    [Theory]
    [InlineData("measurement-encoder", "Fixtures/Reads/BrewMeasurementFixtureEncoder.cs")]
    [InlineData("measurement-query", "Postgres/Reads/BrewMeasurementFixtureQueries.cs")]
    public async Task Measurement_profile_loader_accepts_fresh_asset_and_refuses_unchanged_asset_after_source_drift(
        string _,
        string relativeSourcePath
    )
    {
        using var mirror = new SourceMirror();
        const string filter =
            "FullyQualifiedName=BrewBotApp.Infrastructure.Tests.Postgres.BrewMeasurementReadFixtureProfileTests.Current_manifest_preserves_observed_drift_and_requires_explicit_inputs";

        var fresh = await mirror.RunFilteredInfrastructureTest(filter);
        Assert.Equal(0, fresh.ExitCode);
        Assert.Contains("Total tests: 1", fresh.Output, StringComparison.Ordinal);
        Assert.Contains("Passed: 1", fresh.Output, StringComparison.Ordinal);

        var changedPath = Path.Combine(
            mirror.SupportRoot,
            relativeSourcePath.Replace('/', Path.DirectorySeparatorChar)
        );
        File.AppendAllText(changedPath, "\n// isolated behavioral stale-loader probe\n");

        var stale = await mirror.RunFilteredInfrastructureTest(filter);
        Assert.NotEqual(0, stale.ExitCode);
        Assert.Contains("Total tests: 1", stale.Output, StringComparison.Ordinal);
        Assert.Contains("Failed: 1", stale.Output, StringComparison.Ordinal);
        Assert.Contains(
            "The BrewMeasurement fixture snapshot is stale.",
            stale.Output,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("FileNotFoundException", stale.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("unsupported", stale.Output, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("history-encoder", "Fixtures/Reads/InventoryHistoryFixtureEncoder.cs")]
    [InlineData("history-query", "Postgres/Reads/InventoryHistoryFixtureQueries.cs")]
    public async Task Inventory_history_profile_loader_accepts_fresh_asset_and_refuses_unchanged_asset_after_source_drift(
        string _,
        string relativeSourcePath
    )
    {
        using var mirror = new SourceMirror();
        const string filter =
            "FullyQualifiedName=BrewBotApp.Infrastructure.Tests.Postgres.InventoryHistoryReadFixtureProfileTests.Current_manifest_preserves_observed_drift_and_requires_explicit_inputs";

        var fresh = await mirror.RunFilteredInfrastructureTest(filter);
        Assert.Equal(0, fresh.ExitCode);
        Assert.Contains("Total tests: 1", fresh.Output, StringComparison.Ordinal);
        Assert.Contains("Passed: 1", fresh.Output, StringComparison.Ordinal);

        var changedPath = Path.Combine(
            mirror.SupportRoot,
            relativeSourcePath.Replace('/', Path.DirectorySeparatorChar)
        );
        File.AppendAllText(changedPath, "\n// isolated behavioral stale-loader probe\n");

        var stale = await mirror.RunFilteredInfrastructureTest(filter);
        Assert.NotEqual(0, stale.ExitCode);
        Assert.Contains("Total tests: 1", stale.Output, StringComparison.Ordinal);
        Assert.Contains("Failed: 1", stale.Output, StringComparison.Ordinal);
        Assert.Contains(
            "The InventoryHistory fixture snapshot is stale.",
            stale.Output,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("FileNotFoundException", stale.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("unsupported", stale.Output, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("actual-encoder", "Fixtures/Reads/ActualResultFixtureEncoder.cs")]
    [InlineData("actual-query", "Postgres/Reads/ActualResultFixtureQueries.cs")]
    public async Task Actual_results_profile_loader_accepts_fresh_asset_and_refuses_unchanged_asset_after_source_drift(
        string _,
        string relativeSourcePath
    )
    {
        using var mirror = new SourceMirror();
        const string filter =
            "FullyQualifiedName=BrewBotApp.Infrastructure.Tests.Postgres.ActualResultReadFixtureProfileTests.Current_manifest_preserves_observed_drift_and_requires_explicit_inputs";

        var fresh = await mirror.RunFilteredInfrastructureTest(filter);
        Assert.Equal(0, fresh.ExitCode);
        Assert.Contains("Total tests: 1", fresh.Output, StringComparison.Ordinal);
        Assert.Contains("Passed: 1", fresh.Output, StringComparison.Ordinal);

        var changedPath = Path.Combine(
            mirror.SupportRoot,
            relativeSourcePath.Replace('/', Path.DirectorySeparatorChar)
        );
        File.AppendAllText(changedPath, "\n// isolated behavioral stale-loader probe\n");

        var stale = await mirror.RunFilteredInfrastructureTest(filter);
        Assert.NotEqual(0, stale.ExitCode);
        Assert.Contains("Total tests: 1", stale.Output, StringComparison.Ordinal);
        Assert.Contains("Failed: 1", stale.Output, StringComparison.Ordinal);
        Assert.Contains(
            "The ActualResult fixture snapshot is stale.",
            stale.Output,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("FileNotFoundException", stale.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("unsupported", stale.Output, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("analysis-encoder", "Fixtures/Reads/SessionAnalysisFixtureEncoder.cs")]
    [InlineData("analysis-query", "Postgres/Reads/SessionAnalysisFixtureQueries.cs")]
    public async Task Session_analysis_profile_loader_accepts_fresh_asset_and_refuses_unchanged_asset_after_source_drift(
        string _,
        string relativeSourcePath
    )
    {
        using var mirror = new SourceMirror();
        const string filter =
            "FullyQualifiedName=BrewBotApp.Infrastructure.Tests.Postgres.SessionAnalysisReadFixtureProfileTests.Checked_in_manifest_matches_generated_snapshot_and_fails_closed_when_stale";

        var fresh = await mirror.RunFilteredInfrastructureTest(filter);
        Assert.Equal(0, fresh.ExitCode);
        Assert.Contains("Total tests: 1", fresh.Output, StringComparison.Ordinal);
        Assert.Contains("Passed: 1", fresh.Output, StringComparison.Ordinal);

        var changedPath = Path.Combine(
            mirror.SupportRoot,
            relativeSourcePath.Replace('/', Path.DirectorySeparatorChar)
        );
        File.AppendAllText(changedPath, "\n// isolated behavioral stale-loader probe\n");

        var stale = await mirror.RunFilteredInfrastructureTest(filter);
        Assert.NotEqual(0, stale.ExitCode);
        Assert.Contains("Total tests: 1", stale.Output, StringComparison.Ordinal);
        Assert.Contains("Failed: 1", stale.Output, StringComparison.Ordinal);
        Assert.Contains(
            "The SessionAnalysis fixture snapshot is stale.",
            stale.Output,
            StringComparison.Ordinal
        );
        Assert.DoesNotContain("FileNotFoundException", stale.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("unsupported", stale.Output, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class IsolatedWorkingDirectory : IDisposable
    {
        public IsolatedWorkingDirectory()
        {
            var root = FindRepositoryRoot();
            this.Directory = Path.GetFullPath(
                Path.Combine(
                    root,
                    ".artifacts",
                    "read-fixture-profiles",
                    "codex-regressions",
                    Guid.NewGuid().ToString("N")
                )
            );
            System.IO.Directory.CreateDirectory(this.Directory);
        }

        public string Directory { get; }

        public void Dispose()
        {
            var expectedParent = Path.Combine(
                FindRepositoryRoot(),
                ".artifacts/read-fixture-profiles/codex-regressions"
            );
            var actual = Path.GetFullPath(this.Directory);
            if (
                !actual.StartsWith(
                    Path.GetFullPath(expectedParent) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                throw new InvalidOperationException(
                    "Cleanup path is outside the owned regression directory."
                );
            }

            if (
                System
                    .IO.Directory.EnumerateFileSystemEntries(
                        actual,
                        "*",
                        SearchOption.AllDirectories
                    )
                    .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            )
            {
                throw new InvalidOperationException(
                    "Owned regression directory contains an unexpected reparse point."
                );
            }

            System.IO.Directory.Delete(actual, recursive: true);
        }
    }

    private static string FindRepositoryRoot()
    {
        var cursor = new DirectoryInfo(AppContext.BaseDirectory);
        while (cursor is not null)
        {
            if (File.Exists(Path.Combine(cursor.FullName, "server/BrewBotApp.slnx")))
            {
                return cursor.FullName;
            }

            cursor = cursor.Parent;
        }

        throw new InvalidOperationException("Repository root missing.");
    }

    private sealed class SourceMirror : IDisposable
    {
        private readonly string executable;
        private readonly string testAssembly;

        public SourceMirror()
        {
            var root = FindRepositoryRoot();
            this.Directory = Path.Combine(
                root,
                ".artifacts/read-fixture-profiles/codex-regressions",
                Guid.NewGuid().ToString("N")
            );
            var mirrorRoot = Path.Combine(this.Directory, "mirror");
            this.SupportRoot = Path.Combine(mirrorRoot, "server/tests/BrewBotApp.TestSupport");
            this.MigrationsRoot = Path.Combine(
                mirrorRoot,
                "server/src/BrewBotApp.Infrastructure/Persistence/Migrations"
            );
            System.IO.Directory.CreateDirectory(Path.Combine(mirrorRoot, "server"));
            File.Copy(
                Path.Combine(root, "server/BrewBotApp.slnx"),
                Path.Combine(mirrorRoot, "server/BrewBotApp.slnx")
            );
            CopyDirectory(
                Path.Combine(root, "server/tests/BrewBotApp.TestSupport/Fixtures/Reads"),
                Path.Combine(this.SupportRoot, "Fixtures/Reads")
            );
            CopyDirectory(
                Path.Combine(root, "server/tests/BrewBotApp.TestSupport/Postgres/Reads"),
                Path.Combine(this.SupportRoot, "Postgres/Reads")
            );
            CopyDirectory(
                Path.Combine(root, "server/src/BrewBotApp.Infrastructure/Persistence/Migrations"),
                this.MigrationsRoot
            );
            var binaryRoot = Path.Combine(this.SupportRoot, "bin");
            CopyDirectory(AppContext.BaseDirectory, binaryRoot);
            this.executable = Path.Combine(binaryRoot, "BrewBotApp.TestSupport.dll");
            this.testAssembly = Path.Combine(binaryRoot, "BrewBotApp.Infrastructure.Tests.dll");
        }

        public string Directory { get; }
        public string SupportRoot { get; }
        public string MigrationsRoot { get; }

        public async Task<(int ExitCode, string Output)> Generate(string target, string profile)
        {
            var start = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = this.Directory,
            };
            start.ArgumentList.Add(this.executable);
            start.ArgumentList.Add("generate-manifest");
            start.ArgumentList.Add(target);
            start.ArgumentList.Add("--fixture-profile");
            start.ArgumentList.Add(profile);
            return await RunDotnetAsync(start, TimeSpan.FromSeconds(30), "pure manifest generator");
        }

        public async Task<(int ExitCode, string Output)> RunFilteredInfrastructureTest(
            string filter
        )
        {
            var resultsDirectory = Path.Combine(this.Directory, "test-results");
            var start = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = this.Directory,
            };
            start.ArgumentList.Add("test");
            start.ArgumentList.Add(this.testAssembly);
            start.ArgumentList.Add("--filter");
            start.ArgumentList.Add(filter);
            start.ArgumentList.Add("--results-directory");
            start.ArgumentList.Add(resultsDirectory);
            start.ArgumentList.Add("--logger");
            start.ArgumentList.Add("console;verbosity=normal");
            return await RunDotnetAsync(start, TimeSpan.FromSeconds(60), "filtered test host");
        }

        private static async Task<(int ExitCode, string Output)> RunDotnetAsync(
            ProcessStartInfo start,
            TimeSpan timeout,
            string label
        )
        {
            using var process =
                Process.Start(start)
                ?? throw new InvalidOperationException($"Could not start {label}.");
            try
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                using var deadline = new CancellationTokenSource(timeout);
                await process.WaitForExitAsync(deadline.Token);
                return (process.ExitCode, await output + await error);
            }
            finally
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    await process.WaitForExitAsync();
                }
            }
        }

        public void Dispose()
        {
            var expectedParent = Path.Combine(
                FindRepositoryRoot(),
                ".artifacts/read-fixture-profiles/codex-regressions"
            );
            var actual = Path.GetFullPath(this.Directory);
            if (
                !actual.StartsWith(
                    Path.GetFullPath(expectedParent) + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                throw new InvalidOperationException(
                    "Cleanup path is outside the owned regression directory."
                );
            }
            if (
                System
                    .IO.Directory.EnumerateFileSystemEntries(
                        actual,
                        "*",
                        SearchOption.AllDirectories
                    )
                    .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            )
            {
                throw new InvalidOperationException(
                    "Owned regression directory contains an unexpected reparse point."
                );
            }
            System.IO.Directory.Delete(actual, recursive: true);
        }

        private static void CopyDirectory(string source, string destination)
        {
            System.IO.Directory.CreateDirectory(destination);
            foreach (var file in System.IO.Directory.EnumerateFiles(source))
            {
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
            }
            foreach (var directory in System.IO.Directory.EnumerateDirectories(source))
            {
                var name = Path.GetFileName(directory);
                if (string.Equals(name, ".artifacts", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }
                CopyDirectory(directory, Path.Combine(destination, name));
            }
        }
    }
}
