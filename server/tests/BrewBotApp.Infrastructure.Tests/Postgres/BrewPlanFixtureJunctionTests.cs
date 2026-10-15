using System.Diagnostics;
using System.Text;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewPlanFixtureJunctionTests
{
    [Theory]
    [InlineData("ancestor")]
    [InlineData("target")]
    [InlineData("descendant")]
    public async Task Real_junction_is_rejected_before_following_evidence_paths(string location)
    {
        using var paths = new OwnedPaths();
        var link = location switch
        {
            "ancestor" => Path.Combine(paths.RunDirectory, "redirect"),
            "target" => paths.EvidenceDirectory,
            "descendant" => Path.Combine(paths.EvidenceDirectory, "preimages"),
            _ => throw new ArgumentOutOfRangeException(nameof(location)),
        };
        if (location == "descendant")
        {
            Directory.CreateDirectory(paths.EvidenceDirectory);
        }
        await paths.CreateLink(link);
        var evidence =
            location == "ancestor" ? Path.Combine(link, "evidence") : paths.EvidenceDirectory;
        Assert.Throws<InvalidOperationException>(() =>
            BrewPlanFixtureUpdateGuard.ValidateEvidenceDirectory(
                evidence,
                paths.RepositoryRoot,
                true
            )
        );
        Assert.Empty(Directory.EnumerateFileSystemEntries(paths.OutsideDirectory));
    }

    private sealed class OwnedPaths : IDisposable
    {
        private readonly string directory;
        private readonly List<string> links = [];

        public OwnedPaths()
        {
            var root = new DirectoryInfo(AppContext.BaseDirectory);
            while (
                root is not null
                && !File.Exists(Path.Combine(root.FullName, "server", "BrewBotApp.slnx"))
            )
            {
                root = root.Parent;
            }
            this.directory = Path.GetFullPath(
                Path.Combine(
                    root?.FullName ?? throw new InvalidOperationException("Repository missing."),
                    ".artifacts",
                    "brew-plan-fixture-maintenance",
                    "junction-" + Guid.NewGuid().ToString("N")
                )
            );
            this.RepositoryRoot = Path.Combine(this.directory, "repository");
            this.RunDirectory = Path.Combine(
                this.RepositoryRoot,
                ".artifacts",
                "brew-plan-fixtures-01",
                "run"
            );
            this.EvidenceDirectory = Path.Combine(this.RunDirectory, "evidence");
            this.OutsideDirectory = Path.Combine(this.directory, "outside");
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
            }
            else
            {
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
                var command =
                    "New-Item -ItemType Junction -Path $env:BREWBOT_SYNTHETIC_LINK_PATH -Value $env:BREWBOT_SYNTHETIC_LINK_TARGET -ErrorAction Stop | Out-Null";
                start.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(command)));
                start.Environment["BREWBOT_SYNTHETIC_LINK_PATH"] = path;
                start.Environment["BREWBOT_SYNTHETIC_LINK_TARGET"] = this.OutsideDirectory;
                using var process =
                    Process.Start(start)
                    ?? throw new InvalidOperationException("Junction process missing.");
                var output = process.StandardOutput.ReadToEndAsync();
                var error = process.StandardError.ReadToEndAsync();
                await process.WaitForExitAsync();
                if (process.ExitCode != 0)
                {
                    throw new InvalidOperationException(
                        "Junction setup failed (not behavioral RED): " + await output + await error
                    );
                }
                this.links.Add(path);
            }
            Assert.True((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0);
        }

        public void Dispose()
        {
            var allowed = Path.GetFullPath(Path.Combine(this.RepositoryRoot, ".."));
            if (
                allowed != this.directory
                || !Path.GetFileName(this.directory)
                    .StartsWith("junction-", StringComparison.Ordinal)
            )
            {
                throw new InvalidOperationException("Cleanup identity mismatch.");
            }
            foreach (var path in this.links)
            {
                Directory.Delete(path);
            }
            var stack = new Stack<string>();
            stack.Push(this.directory);
            while (stack.TryPop(out var directory))
            {
                foreach (var path in Directory.EnumerateFileSystemEntries(directory))
                {
                    var attributes = File.GetAttributes(path);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        throw new InvalidOperationException("Unexpected junction retained.");
                    }
                    if ((attributes & FileAttributes.Directory) != 0)
                    {
                        stack.Push(path);
                    }
                }
            }
            Directory.Delete(this.directory, true);
        }
    }
}
