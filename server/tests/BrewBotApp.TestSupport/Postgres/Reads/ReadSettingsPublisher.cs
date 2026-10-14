using System.Diagnostics;
using System.Text;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public static class ReadSettingsPublisher
{
    public static void ValidateRegistryDirectory(string registryDirectory, string repositoryRoot)
    {
        var expected = Path.GetFullPath(
            Path.Combine(repositoryRoot, ".artifacts", "persistent-get-databases")
        );
        ValidateRegistryDirectoryTarget(
            registryDirectory,
            repositoryRoot,
            IsReparsePoint(registryDirectory)
        );
    }

    public static void ValidateRegistryDirectoryTarget(
        string registryDirectory,
        string repositoryRoot,
        bool targetIsReparsePoint
    )
    {
        var expected = Path.GetFullPath(
            Path.Combine(repositoryRoot, ".artifacts", "persistent-get-databases")
        );
        if (
            !string.Equals(
                Path.GetFullPath(registryDirectory),
                expected,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                "Persistent GET registry must use the repository-owned .artifacts location."
            );
        }
        if (targetIsReparsePoint)
        {
            throw new InvalidOperationException(
                "Registry directory cannot itself be a reparse point."
            );
        }
        ValidateNoReparseEscape(expected, Path.GetFullPath(repositoryRoot));
    }

    public static void ValidateTargetFilePath(string settingsFilePath, string repositoryRoot)
    {
        var fullSettingsPath = Path.GetFullPath(settingsFilePath);
        var fullRepoRoot = Path.GetFullPath(repositoryRoot);

        if (
            !fullSettingsPath.StartsWith(
                fullRepoRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                    + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                $"Target settings path '{settingsFilePath}' must be contained within the repository root '{repositoryRoot}'."
            );
        }

        if (
            !string.Equals(
                Path.GetFileName(fullSettingsPath),
                ".env.get-tests.local",
                StringComparison.Ordinal
            )
        )
        {
            throw new InvalidOperationException(
                "Settings may only be published to the dedicated .env.get-tests.local file."
            );
        }

        var relativePath = Path.GetRelativePath(fullRepoRoot, fullSettingsPath);
        using var git =
            Process.Start(
                new ProcessStartInfo(
                    "git",
                    $"check-ignore --quiet --no-index -- \"{relativePath}\""
                )
                {
                    WorkingDirectory = fullRepoRoot,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                }
            )
            ?? throw new InvalidOperationException(
                "Could not verify the settings file ignore rule."
            );
        git.WaitForExit();
        if (git.ExitCode != 0)
        {
            throw new InvalidOperationException("Settings path is not ignored by Git.");
        }
        using var tracked =
            Process.Start(
                new ProcessStartInfo("git", $"ls-files --error-unmatch -- \"{relativePath}\"")
                {
                    WorkingDirectory = fullRepoRoot,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                }
            ) ?? throw new InvalidOperationException("Could not verify settings file tracking.");
        tracked.WaitForExit();
        if (tracked.ExitCode == 0)
        {
            throw new InvalidOperationException("Tracked settings files cannot be replaced.");
        }

        ValidateNoReparseEscape(fullSettingsPath, fullRepoRoot);
        if (
            File.Exists(fullSettingsPath)
            && (File.GetAttributes(fullSettingsPath) & FileAttributes.ReparsePoint) != 0
        )
        {
            throw new InvalidOperationException("Settings file cannot be a reparse point.");
        }

        // If file already exists, ensure it is recognized as an environment file
        if (File.Exists(fullSettingsPath))
        {
            var content = File.ReadAllText(fullSettingsPath);
            if (!string.IsNullOrWhiteSpace(content))
            {
                var allowed = new HashSet<string>(StringComparer.Ordinal)
                {
                    "BREWBOT_TEST_READ_CONNECTION",
                    "BREWBOT_TEST_READ_GENERATION",
                    "BREWBOT_TEST_READ_DATABASE_OID",
                    "BREWBOT_TEST_READ_ROLE_OID",
                    "BREWBOT_TEST_READ_SERVER_IDENTITY",
                    "BREWBOT_TEST_READ_NONCE",
                    "BREWBOT_TEST_READ_FIXTURE_PROFILE",
                };
                if (
                    content
                        .Split('\n')
                        .Select(line => line.Trim())
                        .Where(line => line.Length > 0 && !line.StartsWith('#'))
                        .Any(line => !allowed.Contains(line.Split('=', 2)[0].Trim()))
                )
                {
                    throw new InvalidOperationException(
                        "Target settings file contains administrator or unrecognized keys; refusing to overwrite."
                    );
                }
            }
        }
    }

    public static async Task PublishAsync(
        string settingsFilePath,
        string connectionString,
        string generation,
        uint databaseOid,
        uint roleOid,
        string serverIdentity,
        string ownershipNonce,
        CancellationToken cancellationToken = default,
        string? fixtureProfileId = null
    )
    {
        var selectedProfile = ReadFixtureProfiles.Resolve(fixtureProfileId).Id;
        ValidateTargetFilePath(settingsFilePath, FindRepoRoot());
        var dir = Path.GetDirectoryName(settingsFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var content =
            $"BREWBOT_TEST_READ_CONNECTION=\"{connectionString}\"\n"
            + $"BREWBOT_TEST_READ_GENERATION=\"{generation}\"\n"
            + $"BREWBOT_TEST_READ_DATABASE_OID=\"{databaseOid}\"\n"
            + $"BREWBOT_TEST_READ_ROLE_OID=\"{roleOid}\"\n"
            + $"BREWBOT_TEST_READ_SERVER_IDENTITY=\"{serverIdentity}\"\n"
            + $"BREWBOT_TEST_READ_NONCE=\"{ownershipNonce}\"\n"
            + (
                selectedProfile == ReadFixtureProfiles.BrewPlanId
                    ? $"BREWBOT_TEST_READ_FIXTURE_PROFILE=\"{selectedProfile}\"\n"
                    : ""
            );

        var tempFilePath = $"{settingsFilePath}.{Guid.NewGuid():N}.tmp";
        var backupFilePath = $"{settingsFilePath}.{Guid.NewGuid():N}.bak";

        await File.WriteAllTextAsync(tempFilePath, content, Encoding.UTF8, cancellationToken);

        try
        {
            if (File.Exists(settingsFilePath))
            {
                File.Replace(tempFilePath, settingsFilePath, backupFilePath);
                if (File.Exists(backupFilePath))
                {
                    File.Delete(backupFilePath);
                }
            }
            else
            {
                File.Move(tempFilePath, settingsFilePath);
            }
        }
        catch
        {
            if (File.Exists(tempFilePath))
            {
                try
                {
                    File.Delete(tempFilePath);
                }
                catch
                {
                    // Ignored
                }
            }

            if (File.Exists(backupFilePath) && !File.Exists(settingsFilePath))
            {
                try
                {
                    File.Move(backupFilePath, settingsFilePath);
                }
                catch
                {
                    // Ignored
                }
            }

            throw;
        }
    }

    private static string FindRepoRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "server", "BrewBotApp.slnx")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }
        throw new InvalidOperationException(
            "Could not locate repository root for settings publication."
        );
    }

    private static void ValidateNoReparseEscape(string targetPath, string repositoryRoot)
    {
        var cursor = new DirectoryInfo(repositoryRoot);
        var relativeDirectory = Path.GetRelativePath(
            repositoryRoot,
            Path.GetDirectoryName(targetPath)!
        );
        foreach (
            var segment in relativeDirectory.Split(
                Path.DirectorySeparatorChar,
                Path.AltDirectorySeparatorChar
            )
        )
        {
            if (segment is "" or ".")
            {
                continue;
            }
            cursor = new DirectoryInfo(Path.Combine(cursor.FullName, segment));
            if (IsReparsePoint(cursor.FullName))
            {
                throw new InvalidOperationException(
                    "Target path cannot pass through a reparse point."
                );
            }
        }
        if (IsReparsePoint(targetPath))
        {
            throw new InvalidOperationException("Target path cannot itself be a reparse point.");
        }
    }

    private static bool IsReparsePoint(string path)
    {
        try
        {
            return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
        }
        catch (FileNotFoundException)
        {
            return false;
        }
        catch (DirectoryNotFoundException)
        {
            return false;
        }
    }
}
