using System.Text;
using BrewBotApp.TestSupport.Postgres.Reads;

namespace BrewBotApp.TestSupport;

internal sealed record ManifestGenerationResult(
    int ExitCode,
    string StandardOutput,
    string StandardError
);

internal static class ManifestGenerationCommand
{
    private static readonly string[] protectedManifestFileNames =
    [
        "read-fixtures.manifest.json",
        "brew-plan-fixtures.manifest.json",
        "equipment-fixtures.predecessor.manifest.json",
        "brew-plan-fixtures.pre-resources.manifest.json",
        "brew-plan-resources-fixtures.manifest.json",
        "brew-plan-resources-fixtures.pre-session-detail.manifest.json",
        "brew-session-detail-fixtures.manifest.json",
        "brew-session-detail-fixtures.pre-measurement.manifest.json",
        "brew-measurement-fixtures.manifest.json",
        "brew-measurement-fixtures.pre-inventory-history.manifest.json",
        "inventory-history-fixtures.manifest.json",
        "actual-results-fixtures.manifest.json",
        "session-analysis-fixtures.manifest.json",
        "equipment-resources-fixtures.manifest.json",
    ];

    internal static bool IsGenerateManifestInvocation(string[] args) =>
        args.Length >= 1 && (args[0] == "generate-manifest" || args[0] == "--generate-manifest");

    internal static ManifestGenerationResult Execute(string[] args, string? workingDirectory = null)
    {
        try
        {
            var generatedPath = ExecuteCore(args, workingDirectory);
            return new ManifestGenerationResult(
                ExitCode: 0,
                StandardOutput: $"Manifest generated: {generatedPath}",
                StandardError: string.Empty
            );
        }
        catch (Exception exception)
        {
            return new ManifestGenerationResult(
                ExitCode: 1,
                StandardOutput: string.Empty,
                StandardError: $"PostgreSQL test-support command failed ({exception.GetType().Name})."
            );
        }
    }

    internal static string ExecuteCore(string[] args, string? workingDirectory = null)
    {
        if (!IsGenerateManifestInvocation(args))
        {
            throw new InvalidOperationException("Manifest generator arguments are invalid.");
        }

        string? targetPath = null;
        string? profileId = null;
        var targetProvided = false;
        for (var index = 1; index < args.Length; index++)
        {
            if (args[index] == "--fixture-profile")
            {
                if (
                    profileId is not null
                    || index + 1 >= args.Length
                    || args[index + 1].StartsWith("--", StringComparison.Ordinal)
                )
                {
                    throw new InvalidOperationException(
                        "Manifest generator arguments are invalid."
                    );
                }

                profileId = args[++index];
            }
            else if (args[index].StartsWith("--", StringComparison.Ordinal) || targetProvided)
            {
                throw new InvalidOperationException("Manifest generator arguments are invalid.");
            }
            else
            {
                targetPath = args[index];
                targetProvided = true;
            }
        }

        var profile = ReadFixtureProfiles.Resolve(profileId);
        var expectedFileName = ReadFixtureProfiles.GetManifestFileName(profile.Id);
        var targetFileName = targetPath is null ? null : Path.GetFileName(targetPath);
        if (
            targetProvided
            && profile.Id != ReadFixtureProfiles.BaselineId
            && !string.Equals(targetFileName, expectedFileName, StringComparison.Ordinal)
        )
        {
            throw new InvalidOperationException(
                "Manifest target filename does not match the selected profile."
            );
        }

        var effectiveTargetPath =
            targetPath is null
                ? Path.GetFullPath(
                    Path.Combine(
                        AppContext.BaseDirectory,
                        "../../../Fixtures/Reads",
                        expectedFileName
                    )
                )
            : workingDirectory is null ? Path.GetFullPath(targetPath)
            : Path.GetFullPath(targetPath, workingDirectory);

        var effectiveTargetFileName = Path.GetFileName(effectiveTargetPath);
        if (
            targetProvided
            && protectedManifestFileNames.Any(fileName =>
                string.Equals(effectiveTargetFileName, fileName, StringComparison.OrdinalIgnoreCase)
                && !string.Equals(
                    effectiveTargetFileName,
                    expectedFileName,
                    StringComparison.Ordinal
                )
            )
        )
        {
            throw new InvalidOperationException(
                "Protected fixture manifest targets cannot be overwritten."
            );
        }

        var manifest = ReadFixtureProfiles.GenerateExpectedManifest(profile.Id);
        if (
            string.Equals(profile.Id, ReadFixtureProfiles.ActualResultsId, StringComparison.Ordinal)
            || string.Equals(
                profile.Id,
                ReadFixtureProfiles.SessionAnalysisId,
                StringComparison.Ordinal
            )
        )
        {
            File.WriteAllText(
                effectiveTargetPath,
                manifest.ToCrlfJson(),
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            );
        }
        else if (
            string.Equals(
                profile.Id,
                ReadFixtureProfiles.EquipmentResourcesId,
                StringComparison.Ordinal
            )
        )
        {
            var lfJson = manifest
                .ToJson()
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace("\r", "\n", StringComparison.Ordinal);
            File.WriteAllText(
                effectiveTargetPath,
                lfJson,
                new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)
            );
        }
        else
        {
            File.WriteAllText(effectiveTargetPath, manifest.ToJson());
        }

        return effectiveTargetPath;
    }
}
