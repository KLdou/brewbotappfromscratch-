using System.Diagnostics;
using System.Text;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class EquipmentEvidencePathSafetyTests
{
    [Theory]
    [InlineData("ancestor")]
    [InlineData("target")]
    [InlineData("preimages")]
    public async Task Evidence_guard_rejects_reparse_points_before_following_owned_paths(
        string location
    )
    {
        using var paths = new OwnedPaths();
        var link = location switch
        {
            "ancestor" => Path.Combine(paths.RunDirectory, "redirect"),
            "target" => paths.EvidenceDirectory,
            "preimages" => Path.Combine(paths.EvidenceDirectory, "preimages"),
            _ => throw new ArgumentException("Unknown test location.", nameof(location)),
        };
        if (location == "preimages")
        {
            Directory.CreateDirectory(paths.EvidenceDirectory);
        }
        await paths.CreateLink(link);
        var evidence =
            location == "ancestor"
                ? Path.Combine(link, "nonexistent-evidence")
                : paths.EvidenceDirectory;
        Assert.Throws<InvalidOperationException>(() =>
            EquipmentFixtureUpdateGuard.ValidateEvidenceDirectory(evidence, paths.RepositoryRoot)
        );
        Assert.Empty(Directory.EnumerateFileSystemEntries(paths.OutsideDirectory));
    }

    [Fact]
    public void Ordinary_owned_fresh_and_existing_evidence_paths_remain_valid_without_writes()
    {
        using var paths = new OwnedPaths();
        EquipmentFixtureUpdateGuard.ValidateEvidenceDirectory(
            paths.EvidenceDirectory,
            paths.RepositoryRoot
        );
        Assert.False(Directory.Exists(paths.EvidenceDirectory));
        Directory.CreateDirectory(Path.Combine(paths.EvidenceDirectory, "preimages"));
        File.WriteAllText(
            Path.Combine(paths.EvidenceDirectory, "preimages", "owned.json"),
            "synthetic marker"
        );
        EquipmentFixtureUpdateGuard.ValidateEvidenceDirectory(
            paths.EvidenceDirectory,
            paths.RepositoryRoot
        );
        Assert.Equal(
            "synthetic marker",
            File.ReadAllText(Path.Combine(paths.EvidenceDirectory, "preimages", "owned.json"))
        );
        Assert.Empty(Directory.EnumerateFileSystemEntries(paths.OutsideDirectory));
    }

    private sealed class OwnedPaths : IDisposable
    {
        private readonly string directory;
        private readonly List<string> links = [];

        public OwnedPaths()
        {
            var cursor = new DirectoryInfo(AppContext.BaseDirectory);
            while (
                cursor is not null
                && !File.Exists(Path.Combine(cursor.FullName, "server/BrewBotApp.slnx"))
            )
            {
                cursor = cursor.Parent;
            }
            var root =
                cursor?.FullName ?? throw new InvalidOperationException("Repository root missing.");
            this.directory = Path.Combine(
                root,
                ".artifacts/equipment-evidence-safety",
                Guid.NewGuid().ToString("N")
            );
            this.RepositoryRoot = Path.Combine(this.directory, "repository");
            this.RunDirectory = Path.Combine(
                this.RepositoryRoot,
                ".artifacts/equipment-fixtures-01/run"
            );
            this.EvidenceDirectory = Path.Combine(this.RunDirectory, "evidence");
            this.OutsideDirectory = Path.Combine(this.directory, "outside-allowed-evidence");
            Directory.CreateDirectory(this.RunDirectory);
            Directory.CreateDirectory(this.OutsideDirectory);
        }

        public string RepositoryRoot { get; }
        public string RunDirectory { get; }
        public string EvidenceDirectory { get; }
        public string OutsideDirectory { get; }

        public async Task CreateLink(string path)
        {
            if (!OperatingSystem.IsWindows())
            {
                Directory.CreateSymbolicLink(path, this.OutsideDirectory);
                this.links.Add(path);
                return;
            }
            var command =
                "New-Item -ItemType Junction -Path $env:BREWBOT_SYNTHETIC_LINK_PATH -Value $env:BREWBOT_SYNTHETIC_LINK_TARGET -ErrorAction Stop | Out-Null";
            var start = new ProcessStartInfo("powershell")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            start.ArgumentList.Add("-NoProfile");
            start.ArgumentList.Add("-NonInteractive");
            start.ArgumentList.Add("-EncodedCommand");
            start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(command)));
            start.Environment["BREWBOT_SYNTHETIC_LINK_PATH"] = path;
            start.Environment["BREWBOT_SYNTHETIC_LINK_TARGET"] = this.OutsideDirectory;
            using var process =
                Process.Start(start)
                ?? throw new InvalidOperationException("Could not create isolated junction.");
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEndAsync();
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    "Synthetic junction setup failed; not behavioral RED: "
                        + await output
                        + await error
                );
            }
            this.links.Add(path);
            Assert.True((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0);
        }

        public void Dispose()
        {
            foreach (var path in this.links)
            {
                Directory.Delete(path);
            }
            if (
                Directory
                    .EnumerateFileSystemEntries(this.directory, "*", SearchOption.AllDirectories)
                    .Any(path => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            )
            {
                throw new InvalidOperationException(
                    "Unexpected link remained in owned test resources."
                );
            }
            var root = Path.GetFullPath(this.directory);
            if (
                !root.Contains(
                    Path.DirectorySeparatorChar
                        + "equipment-evidence-safety"
                        + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal
                )
            )
            {
                throw new InvalidOperationException(
                    "Cleanup target is not an owned test resource."
                );
            }
            Directory.Delete(root, recursive: true);
        }
    }
}
