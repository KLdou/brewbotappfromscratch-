using System.Diagnostics;

namespace BrewBotApp.TestSupport.Postgres.Reads;

internal enum ReadGitPathCheckOutcome
{
    IgnoredAndUntracked,
    NotIgnored,
    Tracked,
    GitCheckFailed,
}

internal readonly record struct ReadGitProcessResult(
    int ExitCode,
    string StandardOutput,
    string StandardError
);

internal delegate ReadGitProcessResult ReadGitProcessRunner(
    string workingDirectory,
    IReadOnlyList<string> arguments
);

internal static class ReadGitPathGuard
{
    internal static ReadGitPathCheckOutcome CheckIgnoredAndUntracked(
        string fullTargetPath,
        string repositoryRoot,
        ReadGitProcessRunner? processRunner = null
    )
    {
        var fullRoot = Path.GetFullPath(repositoryRoot);
        var relativePath = Path.GetRelativePath(fullRoot, Path.GetFullPath(fullTargetPath));
        if (Path.DirectorySeparatorChar != '/')
        {
            relativePath = relativePath.Replace(Path.DirectorySeparatorChar, '/');
        }
        var runner = processRunner ?? RunDefaultGitProcess;

        ReadGitProcessResult ignoreResult;
        try
        {
            ignoreResult = runner(
                fullRoot,
                ["check-ignore", "--quiet", "--no-index", "--", relativePath]
            );
        }
        catch
        {
            return ReadGitPathCheckOutcome.GitCheckFailed;
        }

        if (ignoreResult.ExitCode == 1)
        {
            return ReadGitPathCheckOutcome.NotIgnored;
        }

        if (ignoreResult.ExitCode != 0)
        {
            return ReadGitPathCheckOutcome.GitCheckFailed;
        }

        ReadGitProcessResult trackedResult;
        try
        {
            trackedResult = runner(
                fullRoot,
                ["--literal-pathspecs", "ls-files", "--cached", "--", relativePath]
            );
        }
        catch
        {
            return ReadGitPathCheckOutcome.GitCheckFailed;
        }

        if (trackedResult.ExitCode != 0)
        {
            return ReadGitPathCheckOutcome.GitCheckFailed;
        }

        return string.IsNullOrEmpty(trackedResult.StandardOutput)
            ? ReadGitPathCheckOutcome.IgnoredAndUntracked
            : ReadGitPathCheckOutcome.Tracked;
    }

    internal static ProcessStartInfo CreateGitProcessStartInfo(
        string workingDirectory,
        IReadOnlyList<string> arguments,
        IReadOnlyDictionary<string, string?>? simulatedInheritedEnvironment = null,
        bool rejectInheritedIndexOverride = false
    )
    {
        var startInfo = new ProcessStartInfo("git")
        {
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in arguments)
        {
            startInfo.ArgumentList.Add(arg);
        }

        if (simulatedInheritedEnvironment is not null)
        {
            foreach (var pair in simulatedInheritedEnvironment)
            {
                startInfo.Environment[pair.Key] = pair.Value;
            }
        }

        if (
            rejectInheritedIndexOverride
            && startInfo.Environment.Any(pair =>
                string.Equals(pair.Key, "GIT_INDEX_FILE", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(pair.Value)
            )
        )
        {
            throw new InvalidOperationException(
                "Inherited GIT_INDEX_FILE override is not allowed for Git path verification."
            );
        }

        StripInheritedGitOverrides(startInfo.Environment);
        return startInfo;
    }

    private static readonly HashSet<string> strippedGitEnvironmentVariables = new(
        StringComparer.OrdinalIgnoreCase
    )
    {
        "GIT_DIR",
        "GIT_WORK_TREE",
        "GIT_INDEX_FILE",
        "GIT_OBJECT_DIRECTORY",
        "GIT_ALTERNATE_OBJECT_DIRECTORIES",
        "GIT_COMMON_DIR",
        "GIT_CONFIG",
        "GIT_CONFIG_GLOBAL",
        "GIT_CONFIG_SYSTEM",
        "GIT_CONFIG_NOSYSTEM",
        "GIT_CONFIG_PARAMETERS",
        "GIT_CONFIG_COUNT",
    };

    private static void StripInheritedGitOverrides(IDictionary<string, string?> environment)
    {
        var keysToRemove = environment
            .Keys.Where(key =>
                strippedGitEnvironmentVariables.Contains(key)
                || key.StartsWith("GIT_CONFIG_KEY_", StringComparison.OrdinalIgnoreCase)
                || key.StartsWith("GIT_CONFIG_VALUE_", StringComparison.OrdinalIgnoreCase)
            )
            .ToArray();

        foreach (var key in keysToRemove)
        {
            environment.Remove(key);
        }
    }

    private static ReadGitProcessResult RunDefaultGitProcess(
        string workingDirectory,
        IReadOnlyList<string> arguments
    )
    {
        var startInfo = CreateGitProcessStartInfo(
            workingDirectory,
            arguments,
            simulatedInheritedEnvironment: null,
            rejectInheritedIndexOverride: true
        );
        using var process =
            Process.Start(startInfo)
            ?? throw new InvalidOperationException("Git process failed to start.");
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        var stdout = stdoutTask.GetAwaiter().GetResult();
        var stderr = stderrTask.GetAwaiter().GetResult();
        return new ReadGitProcessResult(process.ExitCode, stdout, stderr);
    }
}
