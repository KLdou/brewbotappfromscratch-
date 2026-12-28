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
            if (!string.IsNullOrWhiteSpace(content) && !HasOnlyAllowedReaderKeys(content))
            {
                throw new InvalidOperationException(
                    "Target settings file contains administrator or unrecognized keys; refusing to overwrite."
                );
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
        string? fixtureProfileId = null,
        bool requireAbsent = false
    )
    {
        var selectedProfile = ReadFixtureProfiles.Resolve(fixtureProfileId).Id;
        ValidateTargetFilePath(settingsFilePath, FindRepoRoot());
        var dir = Path.GetDirectoryName(settingsFilePath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        if (requireAbsent && File.Exists(settingsFilePath))
        {
            throw new InvalidOperationException(
                "Target settings file already exists; refusing to overwrite."
            );
        }

        var content =
            $"BREWBOT_TEST_READ_CONNECTION=\"{connectionString}\"\n"
            + $"BREWBOT_TEST_READ_GENERATION=\"{generation}\"\n"
            + $"BREWBOT_TEST_READ_DATABASE_OID=\"{databaseOid}\"\n"
            + $"BREWBOT_TEST_READ_ROLE_OID=\"{roleOid}\"\n"
            + $"BREWBOT_TEST_READ_SERVER_IDENTITY=\"{serverIdentity}\"\n"
            + $"BREWBOT_TEST_READ_NONCE=\"{ownershipNonce}\"\n"
            + (
                selectedProfile != ReadFixtureProfiles.BaselineId
                    ? $"BREWBOT_TEST_READ_FIXTURE_PROFILE=\"{selectedProfile}\"\n"
                    : ""
            );

        var tempFilePath = $"{settingsFilePath}.{Guid.NewGuid():N}.tmp";
        var backupFilePath = $"{settingsFilePath}.{Guid.NewGuid():N}.bak";

        try
        {
            await File.WriteAllTextAsync(tempFilePath, content, Encoding.UTF8, cancellationToken);

            if (requireAbsent)
            {
                File.Move(tempFilePath, settingsFilePath, overwrite: false);
            }
            else if (File.Exists(settingsFilePath))
            {
                File.Replace(tempFilePath, settingsFilePath, backupFilePath);
            }
            else
            {
                File.Move(tempFilePath, settingsFilePath, overwrite: false);
            }
        }
        catch
        {
            if (File.Exists(backupFilePath) && !File.Exists(settingsFilePath))
            {
                File.Move(backupFilePath, settingsFilePath, overwrite: false);
            }

            throw;
        }
        finally
        {
            CleanupTemporaryFiles(tempFilePath, backupFilePath);
        }
    }

    public static Task PublishExactBytesAsync(
        string targetFilePath,
        byte[] exactBytes,
        string? expectedCurrentSha256,
        bool requireAbsent,
        string? repositoryRoot = null,
        Action<string, string>? validateTargetPath = null,
        CancellationToken cancellationToken = default
    ) =>
        PublishExactBytesAsync(
            targetFilePath,
            exactBytes,
            expectedCurrentSha256,
            requireAbsent,
            repositoryRoot,
            validateTargetPath,
            afterReplaceBeforeCleanup: null,
            cancellationToken
        );

    internal static async Task PublishExactBytesAsync(
        string targetFilePath,
        byte[] exactBytes,
        string? expectedCurrentSha256,
        bool requireAbsent,
        string? repositoryRoot,
        Action<string, string>? validateTargetPath,
        Action<string>? afterReplaceBeforeCleanup,
        CancellationToken cancellationToken
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(targetFilePath);
        ArgumentNullException.ThrowIfNull(exactBytes);

        var fullTargetPath = Path.GetFullPath(targetFilePath);
        var repoRoot = string.IsNullOrWhiteSpace(repositoryRoot)
            ? FindRepoRoot()
            : Path.GetFullPath(repositoryRoot);

        if (validateTargetPath is not null)
        {
            validateTargetPath(fullTargetPath, repoRoot);
        }
        else
        {
            ValidateTargetFilePath(fullTargetPath, repoRoot);
        }

        var strictUtf8 = new UTF8Encoding(
            encoderShouldEmitUTF8Identifier: false,
            throwOnInvalidBytes: true
        );
        var decoded = strictUtf8.GetString(exactBytes);
        if (decoded.Length > 0 && decoded[0] == '\uFEFF')
        {
            decoded = decoded[1..];
        }
        ValidateReaderSettingsContent(decoded);

        var dir = Path.GetDirectoryName(fullTargetPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        VerifyCurrentTargetVersion(fullTargetPath, expectedCurrentSha256, requireAbsent);

        var tempFilePath = $"{fullTargetPath}.{Guid.NewGuid():N}.tmp";
        var backupFilePath = $"{fullTargetPath}.{Guid.NewGuid():N}.bak";

        var replaced = false;
        try
        {
            await File.WriteAllBytesAsync(tempFilePath, exactBytes, cancellationToken);

            VerifyCurrentTargetVersion(fullTargetPath, expectedCurrentSha256, requireAbsent);
            if (requireAbsent)
            {
                File.Move(tempFilePath, fullTargetPath, overwrite: false);
            }
            else if (File.Exists(fullTargetPath))
            {
                File.Replace(tempFilePath, fullTargetPath, backupFilePath);
            }
            else
            {
                File.Move(tempFilePath, fullTargetPath, overwrite: false);
            }

            replaced = true;
        }
        catch
        {
            if (File.Exists(backupFilePath) && !File.Exists(fullTargetPath))
            {
                File.Move(backupFilePath, fullTargetPath, overwrite: false);
            }

            throw;
        }
        finally
        {
            try
            {
                if (replaced)
                {
                    afterReplaceBeforeCleanup?.Invoke(fullTargetPath);
                }
            }
            finally
            {
                CleanupTemporaryFiles(tempFilePath, backupFilePath);
            }
        }
    }

    private static void CleanupTemporaryFiles(string tempFilePath, string backupFilePath)
    {
        if (File.Exists(tempFilePath))
        {
            File.Delete(tempFilePath);
        }
        if (File.Exists(backupFilePath))
        {
            File.Delete(backupFilePath);
        }
    }

    private static void VerifyCurrentTargetVersion(
        string fullTargetPath,
        string? expectedCurrentSha256,
        bool requireAbsent
    )
    {
        var exists = File.Exists(fullTargetPath);
        if (requireAbsent)
        {
            if (exists)
            {
                throw new InvalidOperationException(
                    "Target settings file already exists; refusing to overwrite."
                );
            }
            return;
        }

        if (expectedCurrentSha256 is not null)
        {
            if (!exists)
            {
                throw new InvalidOperationException(
                    "Expected target settings file is missing before guarded replacement."
                );
            }
            var currentSha = ActualResultGetGuard.ComputeBytesSha256(
                File.ReadAllBytes(fullTargetPath)
            );
            if (!string.Equals(currentSha, expectedCurrentSha256, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "Target settings file changed between verification and guarded replacement."
                );
            }
        }
    }

    private static void ValidateReaderSettingsContent(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new InvalidOperationException("Settings content cannot be empty.");
        }

        if (!HasOnlyAllowedReaderKeys(content))
        {
            throw new InvalidOperationException(
                "Target settings content contains administrator or unrecognized keys."
            );
        }
    }

    private static readonly HashSet<string> allowedReaderKeys = new(StringComparer.Ordinal)
    {
        "BREWBOT_TEST_READ_CONNECTION",
        "BREWBOT_TEST_READ_GENERATION",
        "BREWBOT_TEST_READ_DATABASE_OID",
        "BREWBOT_TEST_READ_ROLE_OID",
        "BREWBOT_TEST_READ_SERVER_IDENTITY",
        "BREWBOT_TEST_READ_NONCE",
        "BREWBOT_TEST_READ_FIXTURE_PROFILE",
    };

    private static bool HasOnlyAllowedReaderKeys(string content) =>
        content
            .Split('\n')
            .Select(line => line.Trim())
            .Where(line => line.Length > 0 && !line.StartsWith('#'))
            .All(line => allowedReaderKeys.Contains(line.Split('=', 2)[0].Trim()));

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
