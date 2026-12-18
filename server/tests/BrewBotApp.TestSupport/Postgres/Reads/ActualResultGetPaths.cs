using System.Diagnostics;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record ActualResultGetPaths(
    string RepositoryRoot,
    string RegistryDirectory,
    string ActiveSettingsPathA,
    string TargetSettingsPathB,
    string BackupSettingsPathR,
    string AdminEnvFilePath,
    string RecoveryStatePath
)
{
    public static ActualResultGetPaths ForRepositoryRoot(string repositoryRoot)
    {
        if (string.IsNullOrWhiteSpace(repositoryRoot))
        {
            throw new ActualResultGetOperationException(
                "actual-results-get",
                "paths",
                "InvalidRepositoryRoot"
            );
        }

        var root = Path.GetFullPath(repositoryRoot);
        var registryDirectory = Path.GetFullPath(
            Path.Combine(root, ".artifacts", "persistent-get-databases")
        );
        var activeA = Path.GetFullPath(Path.Combine(root, ".env.get-tests.local"));
        var targetB = Path.GetFullPath(
            Path.Combine(registryDirectory, "actual-results-v1", ".env.get-tests.local")
        );
        var backupR = Path.GetFullPath(
            Path.Combine(registryDirectory, "pre-actual-results", ".env.get-tests.local")
        );
        var adminEnv = Path.GetFullPath(Path.Combine(root, ".env"));
        var recoveryState = Path.GetFullPath(
            Path.Combine(registryDirectory, "actual-results-v1", "operation-state.json")
        );

        return new ActualResultGetPaths(
            root,
            registryDirectory,
            activeA,
            targetB,
            backupR,
            adminEnv,
            recoveryState
        );
    }

    public static string FindRepositoryRoot()
    {
        var current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current is not null)
        {
            if (
                Directory.Exists(Path.Combine(current.FullName, ".git"))
                && File.Exists(Path.Combine(current.FullName, "server", "BrewBotApp.slnx"))
            )
            {
                return current.FullName;
            }
            current = current.Parent;
        }

        current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (
                Directory.Exists(Path.Combine(current.FullName, ".git"))
                && File.Exists(Path.Combine(current.FullName, "server", "BrewBotApp.slnx"))
            )
            {
                return current.FullName;
            }
            current = current.Parent;
        }

        throw new ActualResultGetOperationException(
            "actual-results-get",
            "paths",
            "RepositoryRootNotFound"
        );
    }

    public void ValidateAll(
        bool requireAdminEnvExists,
        Action<string, string>? validateGitIgnoredAndUntracked = null
    )
    {
        var root = Path.GetFullPath(this.RepositoryRoot);
        if (
            !Directory.Exists(Path.Combine(root, ".git"))
            || !File.Exists(Path.Combine(root, "server", "BrewBotApp.slnx"))
        )
        {
            throw new ActualResultGetOperationException(
                "actual-results-get",
                "paths",
                "InvalidRepositoryRoot"
            );
        }

        var fullA = Path.GetFullPath(this.ActiveSettingsPathA);
        var fullB = Path.GetFullPath(this.TargetSettingsPathB);
        var fullR = Path.GetFullPath(this.BackupSettingsPathR);
        var fullEnv = Path.GetFullPath(this.AdminEnvFilePath);
        var fullReg = Path.GetFullPath(this.RegistryDirectory);
        var fullRec = Path.GetFullPath(this.RecoveryStatePath);

        var distinct = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            fullA,
            fullB,
            fullR,
            fullEnv,
            fullRec,
        };
        if (distinct.Count != 5)
        {
            throw new ActualResultGetOperationException(
                "actual-results-get",
                "paths",
                "PathCollision"
            );
        }

        var expectedPaths = ForRepositoryRoot(root);
        if (
            !string.Equals(
                fullReg,
                expectedPaths.RegistryDirectory,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                fullA,
                expectedPaths.ActiveSettingsPathA,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                fullB,
                expectedPaths.TargetSettingsPathB,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                fullR,
                expectedPaths.BackupSettingsPathR,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                fullEnv,
                expectedPaths.AdminEnvFilePath,
                StringComparison.OrdinalIgnoreCase
            )
            || !string.Equals(
                fullRec,
                expectedPaths.RecoveryStatePath,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new ActualResultGetOperationException(
                "actual-results-get",
                "paths",
                "UnexpectedPathTarget"
            );
        }

        var gitValidator = validateGitIgnoredAndUntracked ?? ValidateGitIgnoredAndUntracked;
        EnsureNoReparsePoints(root, fullReg);
        EnsureNoReparsePoints(root, fullA);
        EnsureNoReparsePoints(root, fullB);
        EnsureNoReparsePoints(root, fullR);
        EnsureNoReparsePoints(root, fullEnv);
        EnsureNoReparsePoints(root, fullRec);

        gitValidator(fullA, root);
        gitValidator(fullB, root);
        gitValidator(fullR, root);
        gitValidator(fullRec, root);

        if (requireAdminEnvExists)
        {
            if (!File.Exists(fullEnv))
            {
                throw new ActualResultGetOperationException(
                    "actual-results-get",
                    "paths",
                    "MissingAdminEnvFile"
                );
            }
            gitValidator(fullEnv, root);
        }
    }

    public void ValidateAdminEnvPath(
        string requestedEnvPath,
        Action<string, string>? validateGitIgnoredAndUntracked = null
    )
    {
        if (string.IsNullOrWhiteSpace(requestedEnvPath))
        {
            throw new ActualResultGetOperationException(
                ActualResultGetCommands.PrepareCommand,
                "paths",
                "InvalidAdminEnvPath"
            );
        }

        var root = Path.GetFullPath(this.RepositoryRoot);
        var resolved = Path.IsPathRooted(requestedEnvPath)
            ? Path.GetFullPath(requestedEnvPath)
            : Path.GetFullPath(Path.Combine(root, requestedEnvPath));
        var expected = Path.GetFullPath(this.AdminEnvFilePath);

        if (!string.Equals(resolved, expected, StringComparison.OrdinalIgnoreCase))
        {
            throw new ActualResultGetOperationException(
                ActualResultGetCommands.PrepareCommand,
                "paths",
                "InvalidAdminEnvPath"
            );
        }

        EnsureNoReparsePoints(root, resolved);
        if (!File.Exists(resolved))
        {
            throw new ActualResultGetOperationException(
                ActualResultGetCommands.PrepareCommand,
                "paths",
                "MissingAdminEnvFile"
            );
        }

        var gitValidator = validateGitIgnoredAndUntracked ?? ValidateGitIgnoredAndUntracked;
        gitValidator(resolved, root);
    }

    private static void EnsureNoReparsePoints(string repositoryRoot, string fullTargetPath)
    {
        var fullRoot = Path.GetFullPath(repositoryRoot);
        var rootPrefix =
            fullRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (!fullTargetPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new ActualResultGetOperationException(
                "actual-results-get",
                "paths",
                "PathOutsideRepository"
            );
        }

        var current = new DirectoryInfo(fullRoot);
        while (current is not null)
        {
            if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new ActualResultGetOperationException(
                    "actual-results-get",
                    "paths",
                    "ReparsePointDetected"
                );
            }
            current = current.Parent;
        }

        var relative = Path.GetRelativePath(fullRoot, fullTargetPath);
        var cursor = fullRoot;
        foreach (
            var segment in relative.Split(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar
            )
        )
        {
            if (segment is "" or ".")
            {
                continue;
            }
            cursor = Path.Combine(cursor, segment);
            if (
                (Directory.Exists(cursor) || File.Exists(cursor))
                && (File.GetAttributes(cursor) & FileAttributes.ReparsePoint) != 0
            )
            {
                throw new ActualResultGetOperationException(
                    "actual-results-get",
                    "paths",
                    "ReparsePointDetected"
                );
            }
        }
    }

    public static void ValidateGitIgnoredAndUntracked(string fullTargetPath, string repositoryRoot)
    {
        var fullRoot = Path.GetFullPath(repositoryRoot);
        var relativePath = Path.GetRelativePath(fullRoot, fullTargetPath);
        using var checkIgnore =
            Process.Start(
                new ProcessStartInfo(
                    "git",
                    $"check-ignore --quiet --no-index -- \"{relativePath}\""
                )
                {
                    WorkingDirectory = fullRoot,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                }
            )
            ?? throw new ActualResultGetOperationException(
                "actual-results-get",
                "paths",
                "GitCheckFailed"
            );
        checkIgnore.WaitForExit();
        if (checkIgnore.ExitCode != 0)
        {
            throw new ActualResultGetOperationException(
                "actual-results-get",
                "paths",
                "PathNotGitIgnored"
            );
        }

        using var tracked =
            Process.Start(
                new ProcessStartInfo("git", $"ls-files --error-unmatch -- \"{relativePath}\"")
                {
                    WorkingDirectory = fullRoot,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                }
            )
            ?? throw new ActualResultGetOperationException(
                "actual-results-get",
                "paths",
                "GitCheckFailed"
            );
        tracked.WaitForExit();
        if (tracked.ExitCode == 0)
        {
            throw new ActualResultGetOperationException(
                "actual-results-get",
                "paths",
                "PathTrackedInGit"
            );
        }
    }
}
