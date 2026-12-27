namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record SessionAnalysisGetPaths(
    string RepositoryRoot,
    string RegistryDirectory,
    string ActiveSettingsPathA,
    string PredecessorRecoveryStatePath,
    string TargetDirectoryB,
    string TargetSettingsPathB,
    string AdminEnvFilePath,
    string RecoveryStatePath
)
{
    public static SessionAnalysisGetPaths ForRepositoryRoot(string repositoryRoot)
    {
        if (string.IsNullOrWhiteSpace(repositoryRoot))
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "paths",
                "InvalidRepositoryRoot"
            );
        }

        var root = Path.GetFullPath(repositoryRoot);
        var registryDirectory = Path.GetFullPath(
            Path.Combine(root, ".artifacts", "persistent-get-databases")
        );
        var activeA = Path.GetFullPath(Path.Combine(root, ".env.get-tests.local"));
        var predecessorRec = Path.GetFullPath(
            Path.Combine(registryDirectory, "actual-results-v1", "operation-state.json")
        );
        var targetDirB = Path.GetFullPath(Path.Combine(registryDirectory, "session-analysis-v1"));
        var targetB = Path.GetFullPath(Path.Combine(targetDirB, ".env.get-tests.local"));
        var adminEnv = Path.GetFullPath(Path.Combine(root, ".env"));
        var recoveryState = Path.GetFullPath(Path.Combine(targetDirB, "operation-state.json"));

        return new SessionAnalysisGetPaths(
            root,
            registryDirectory,
            activeA,
            predecessorRec,
            targetDirB,
            targetB,
            adminEnv,
            recoveryState
        );
    }

    public static string FindRepositoryRoot() => ActualResultGetPaths.FindRepositoryRoot();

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
                SessionAnalysisGetCommands.PrepareCommand,
                "paths",
                "InvalidRepositoryRoot"
            );
        }

        var fullReg = Path.GetFullPath(this.RegistryDirectory);
        var fullA = Path.GetFullPath(this.ActiveSettingsPathA);
        var fullPredRec = Path.GetFullPath(this.PredecessorRecoveryStatePath);
        var fullTargetDirB = Path.GetFullPath(this.TargetDirectoryB);
        var fullB = Path.GetFullPath(this.TargetSettingsPathB);
        var fullEnv = Path.GetFullPath(this.AdminEnvFilePath);
        var fullRec = Path.GetFullPath(this.RecoveryStatePath);

        var distinctFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            fullA,
            fullPredRec,
            fullB,
            fullEnv,
            fullRec,
        };
        if (distinctFiles.Count != 5)
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "paths",
                "PathCollision"
            );
        }

        var expected = ForRepositoryRoot(root);
        if (
            !PathEquals(fullReg, expected.RegistryDirectory)
            || !PathEquals(fullA, expected.ActiveSettingsPathA)
            || !PathEquals(fullPredRec, expected.PredecessorRecoveryStatePath)
            || !PathEquals(fullTargetDirB, expected.TargetDirectoryB)
            || !PathEquals(fullB, expected.TargetSettingsPathB)
            || !PathEquals(fullEnv, expected.AdminEnvFilePath)
            || !PathEquals(fullRec, expected.RecoveryStatePath)
        )
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "paths",
                "UnexpectedPathTarget"
            );
        }

        var fullLock = Path.GetFullPath(Path.Combine(fullReg, "lifecycle.lock"));
        var fullRegistry = Path.GetFullPath(Path.Combine(fullReg, "registry.json"));

        EnsureNoReparsePoints(root, fullReg);
        EnsureNoReparsePoints(root, fullLock);
        EnsureNoReparsePoints(root, fullRegistry);
        EnsureNoReparsePoints(root, fullA);
        EnsureNoReparsePoints(root, fullPredRec);
        EnsureNoReparsePoints(root, fullTargetDirB);
        EnsureNoReparsePoints(root, fullB);
        EnsureNoReparsePoints(root, fullEnv);
        EnsureNoReparsePoints(root, fullRec);

        var gitValidator =
            validateGitIgnoredAndUntracked ?? ActualResultGetPaths.ValidateGitIgnoredAndUntracked;
        gitValidator(fullA, root);
        gitValidator(fullPredRec, root);
        gitValidator(fullB, root);
        gitValidator(fullRec, root);
        gitValidator(fullLock, root);
        gitValidator(fullRegistry, root);

        if (requireAdminEnvExists)
        {
            if (!File.Exists(fullEnv))
            {
                throw new ActualResultGetOperationException(
                    SessionAnalysisGetCommands.PrepareCommand,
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
                SessionAnalysisGetCommands.PrepareCommand,
                "paths",
                "InvalidAdminEnvPath"
            );
        }

        var root = Path.GetFullPath(this.RepositoryRoot);
        var resolved = Path.IsPathRooted(requestedEnvPath)
            ? Path.GetFullPath(requestedEnvPath)
            : Path.GetFullPath(Path.Combine(root, requestedEnvPath));
        var expected = Path.GetFullPath(this.AdminEnvFilePath);

        if (!PathEquals(resolved, expected))
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "paths",
                "InvalidAdminEnvPath"
            );
        }

        EnsureNoReparsePoints(root, resolved);
        if (!File.Exists(resolved))
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "paths",
                "MissingAdminEnvFile"
            );
        }

        var gitValidator =
            validateGitIgnoredAndUntracked ?? ActualResultGetPaths.ValidateGitIgnoredAndUntracked;
        gitValidator(resolved, root);
    }

    public void EnsureNoUnexpectedFilesInTargetDirectory()
    {
        var fullTargetDir = Path.GetFullPath(this.TargetDirectoryB);
        if (File.Exists(fullTargetDir))
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "target-dir",
                "UnexpectedTargetDirectoryFile"
            );
        }

        if (!Directory.Exists(fullTargetDir))
        {
            return;
        }

        if (Directory.EnumerateDirectories(fullTargetDir).Any())
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
                "target-dir",
                "UnexpectedTargetDirectoryFile"
            );
        }

        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            Path.GetFileName(this.TargetSettingsPathB),
            Path.GetFileName(this.RecoveryStatePath),
        };

        foreach (var file in Directory.EnumerateFiles(fullTargetDir))
        {
            if (!allowed.Contains(Path.GetFileName(file)))
            {
                throw new ActualResultGetOperationException(
                    SessionAnalysisGetCommands.PrepareCommand,
                    "target-dir",
                    "UnexpectedTargetDirectoryFile"
                );
            }
        }
    }

    private static bool PathEquals(string left, string right) =>
        string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static void EnsureNoReparsePoints(string repositoryRoot, string fullTargetPath)
    {
        var fullRoot = Path.GetFullPath(repositoryRoot);
        var rootPrefix =
            fullRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            + Path.DirectorySeparatorChar;
        if (!fullTargetPath.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            throw new ActualResultGetOperationException(
                SessionAnalysisGetCommands.PrepareCommand,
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
                    SessionAnalysisGetCommands.PrepareCommand,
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
                    SessionAnalysisGetCommands.PrepareCommand,
                    "paths",
                    "ReparsePointDetected"
                );
            }
        }
    }
}
