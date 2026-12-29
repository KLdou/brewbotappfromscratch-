namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record EquipmentResourcesGetPaths(
    string RepositoryRoot,
    string RegistryDirectory,
    string ActiveSettingsPathA,
    string PredecessorRecoveryStatePathA,
    string PredecessorSettingsPathB,
    string PredecessorRecoveryStatePathB,
    string TargetDirectoryC,
    string TargetSettingsPathC,
    string AdminEnvFilePath,
    string RecoveryStatePath
)
{
    public static EquipmentResourcesGetPaths ForRepositoryRoot(string repositoryRoot)
    {
        if (string.IsNullOrWhiteSpace(repositoryRoot))
        {
            throw new ActualResultGetOperationException(
                EquipmentResourcesGetCommands.PrepareCommand,
                "paths",
                "InvalidRepositoryRoot"
            );
        }

        var root = Path.GetFullPath(repositoryRoot);
        var registryDirectory = Path.GetFullPath(
            Path.Combine(root, ".artifacts", "persistent-get-databases")
        );
        var activeA = Path.GetFullPath(Path.Combine(root, ".env.get-tests.local"));
        var predecessorRecA = Path.GetFullPath(
            Path.Combine(registryDirectory, "actual-results-v1", "operation-state.json")
        );
        var predecessorDirB = Path.GetFullPath(
            Path.Combine(registryDirectory, "session-analysis-v1")
        );
        var predecessorB = Path.GetFullPath(Path.Combine(predecessorDirB, ".env.get-tests.local"));
        var predecessorRecB = Path.GetFullPath(
            Path.Combine(predecessorDirB, "operation-state.json")
        );
        var targetDirC = Path.GetFullPath(
            Path.Combine(registryDirectory, "equipment-resources-v1")
        );
        var targetC = Path.GetFullPath(Path.Combine(targetDirC, ".env.get-tests.local"));
        var adminEnv = Path.GetFullPath(Path.Combine(root, ".env"));
        var recoveryState = Path.GetFullPath(Path.Combine(targetDirC, "operation-state.json"));

        return new EquipmentResourcesGetPaths(
            root,
            registryDirectory,
            activeA,
            predecessorRecA,
            predecessorB,
            predecessorRecB,
            targetDirC,
            targetC,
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
                EquipmentResourcesGetCommands.PrepareCommand,
                "paths",
                "InvalidRepositoryRoot"
            );
        }

        var fullReg = Path.GetFullPath(this.RegistryDirectory);
        var fullA = Path.GetFullPath(this.ActiveSettingsPathA);
        var fullPredRecA = Path.GetFullPath(this.PredecessorRecoveryStatePathA);
        var fullB = Path.GetFullPath(this.PredecessorSettingsPathB);
        var fullPredRecB = Path.GetFullPath(this.PredecessorRecoveryStatePathB);
        var fullTargetDirC = Path.GetFullPath(this.TargetDirectoryC);
        var fullC = Path.GetFullPath(this.TargetSettingsPathC);
        var fullEnv = Path.GetFullPath(this.AdminEnvFilePath);
        var fullRec = Path.GetFullPath(this.RecoveryStatePath);

        var distinctFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            fullA,
            fullPredRecA,
            fullB,
            fullPredRecB,
            fullC,
            fullEnv,
            fullRec,
        };
        if (distinctFiles.Count != 7)
        {
            throw new ActualResultGetOperationException(
                EquipmentResourcesGetCommands.PrepareCommand,
                "paths",
                "PathCollision"
            );
        }

        var expected = ForRepositoryRoot(root);
        if (
            !PathEquals(fullReg, expected.RegistryDirectory)
            || !PathEquals(fullA, expected.ActiveSettingsPathA)
            || !PathEquals(fullPredRecA, expected.PredecessorRecoveryStatePathA)
            || !PathEquals(fullB, expected.PredecessorSettingsPathB)
            || !PathEquals(fullPredRecB, expected.PredecessorRecoveryStatePathB)
            || !PathEquals(fullTargetDirC, expected.TargetDirectoryC)
            || !PathEquals(fullC, expected.TargetSettingsPathC)
            || !PathEquals(fullEnv, expected.AdminEnvFilePath)
            || !PathEquals(fullRec, expected.RecoveryStatePath)
        )
        {
            throw new ActualResultGetOperationException(
                EquipmentResourcesGetCommands.PrepareCommand,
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
        EnsureNoReparsePoints(root, fullPredRecA);
        EnsureNoReparsePoints(root, fullB);
        EnsureNoReparsePoints(root, fullPredRecB);
        EnsureNoReparsePoints(root, fullTargetDirC);
        EnsureNoReparsePoints(root, fullC);
        EnsureNoReparsePoints(root, fullEnv);
        EnsureNoReparsePoints(root, fullRec);

        var gitValidator =
            validateGitIgnoredAndUntracked ?? ActualResultGetPaths.ValidateGitIgnoredAndUntracked;
        gitValidator(fullA, root);
        gitValidator(fullPredRecA, root);
        gitValidator(fullB, root);
        gitValidator(fullPredRecB, root);
        gitValidator(fullC, root);
        gitValidator(fullRec, root);
        gitValidator(fullLock, root);
        gitValidator(fullRegistry, root);

        if (requireAdminEnvExists)
        {
            if (!File.Exists(fullEnv))
            {
                throw new ActualResultGetOperationException(
                    EquipmentResourcesGetCommands.PrepareCommand,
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
                EquipmentResourcesGetCommands.PrepareCommand,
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
                EquipmentResourcesGetCommands.PrepareCommand,
                "paths",
                "InvalidAdminEnvPath"
            );
        }

        EnsureNoReparsePoints(root, resolved);
        if (!File.Exists(resolved))
        {
            throw new ActualResultGetOperationException(
                EquipmentResourcesGetCommands.PrepareCommand,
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
        var fullTargetDir = Path.GetFullPath(this.TargetDirectoryC);
        if (File.Exists(fullTargetDir))
        {
            throw new ActualResultGetOperationException(
                EquipmentResourcesGetCommands.PrepareCommand,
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
                EquipmentResourcesGetCommands.PrepareCommand,
                "target-dir",
                "UnexpectedTargetDirectoryFile"
            );
        }

        var allowed = new HashSet<string>(StringComparer.Ordinal)
        {
            Path.GetFileName(this.TargetSettingsPathC),
            Path.GetFileName(this.RecoveryStatePath),
        };

        foreach (var file in Directory.EnumerateFiles(fullTargetDir))
        {
            if (!allowed.Contains(Path.GetFileName(file)))
            {
                throw new ActualResultGetOperationException(
                    EquipmentResourcesGetCommands.PrepareCommand,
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
                EquipmentResourcesGetCommands.PrepareCommand,
                "paths",
                "PathOutsideRepositoryRoot"
            );
        }

        var relative = Path.GetRelativePath(fullRoot, fullTargetPath);
        var current = fullRoot;
        if (
            Directory.Exists(current)
            && File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint)
        )
        {
            throw new ActualResultGetOperationException(
                EquipmentResourcesGetCommands.PrepareCommand,
                "paths",
                "ReparsePointRejected"
            );
        }

        var segments = relative.Split(
            [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
            StringSplitOptions.RemoveEmptyEntries
        );
        foreach (var segment in segments)
        {
            current = Path.Combine(current, segment);
            if (Directory.Exists(current) || File.Exists(current))
            {
                var attrs = File.GetAttributes(current);
                if (attrs.HasFlag(FileAttributes.ReparsePoint))
                {
                    throw new ActualResultGetOperationException(
                        EquipmentResourcesGetCommands.PrepareCommand,
                        "paths",
                        "ReparsePointRejected"
                    );
                }
            }
        }
    }
}
