using System.Diagnostics;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class ReadFixtureSourceDriftTests
{
    [Theory]
    [InlineData("baseline", "fixture", "brew-plan-v1")]
    [InlineData("candidate", "fixture", "brew-plan-v1")]
    [InlineData("migration", "migration", "brew-plan-v1")]
    [InlineData("resources", "fixture", "brew-plan-resources-v1")]
    [InlineData("resource-query", "fixture", "brew-plan-resources-v1")]
    [InlineData("detail-encoder", "fixture", "brew-session-detail-v1")]
    [InlineData("detail-query", "fixture", "brew-session-detail-v1")]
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

    [Theory]
    [InlineData("brew-plan-v1", "arbitrary-manifest.json")]
    [InlineData("brew-plan-v1", "BREW-PLAN-FIXTURES.MANIFEST.JSON")]
    [InlineData("brew-plan-resources-v1", "arbitrary-manifest.json")]
    [InlineData("brew-plan-resources-v1", "BREW-PLAN-RESOURCES-FIXTURES.MANIFEST.JSON")]
    [InlineData("brew-session-detail-v1", "arbitrary-manifest.json")]
    [InlineData("brew-session-detail-v1", "BREW-SESSION-DETAIL-FIXTURES.MANIFEST.JSON")]
    public async Task Nonbaseline_generator_requires_exact_selected_profile_filename(
        string profileId,
        string fileName
    )
    {
        using var mirror = new SourceMirror();
        var target = Path.Combine(mirror.Directory, fileName);
        File.WriteAllText(target, "owned explicit output marker");
        var result = await mirror.Generate(target, profileId);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal("owned explicit output marker", File.ReadAllText(target));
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
    public async Task Baseline_generator_cannot_overwrite_protected_assets_using_filename_casing(
        string fileName
    )
    {
        using var mirror = new SourceMirror();
        var target = Path.Combine(mirror.Directory, fileName);
        File.WriteAllText(target, "owned protected asset marker");
        var result = await mirror.Generate(target, ReadFixtureProfiles.BaselineId);
        Assert.NotEqual(0, result.ExitCode);
        Assert.Equal("owned protected asset marker", File.ReadAllText(target));
    }

    private sealed class SourceMirror : IDisposable
    {
        private readonly string executable;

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
            using var process =
                Process.Start(start)
                ?? throw new InvalidOperationException("Could not start pure manifest generator.");
            try
            {
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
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

        private static void CopyDirectory(string source, string destination)
        {
            System.IO.Directory.CreateDirectory(destination);
            foreach (var file in System.IO.Directory.EnumerateFiles(source))
            {
                File.Copy(file, Path.Combine(destination, Path.GetFileName(file)));
            }
            foreach (var directory in System.IO.Directory.EnumerateDirectories(source))
            {
                CopyDirectory(directory, Path.Combine(destination, Path.GetFileName(directory)));
            }
        }
    }
}
