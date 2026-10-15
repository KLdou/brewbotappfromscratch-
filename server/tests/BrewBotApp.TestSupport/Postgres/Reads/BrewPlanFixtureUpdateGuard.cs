using System.Security.Cryptography;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public static class BrewPlanFixtureUpdateGuard
{
    public static void ValidateSettingsPath(string path, string repositoryRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
        var root = Path.GetFullPath(repositoryRoot);
        var fullPath = Path.GetFullPath(path);
        ReadSettingsPublisher.ValidateTargetFilePath(fullPath, root);
        if (!File.Exists(fullPath))
        {
            throw new InvalidOperationException(
                "The dedicated persistent GET settings file must already exist."
            );
        }
        CheckNoReparsePath(root, fullPath);
    }

    public static void ValidateRecoveryMarkers(string registryDirectory, bool recover)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(registryDirectory);
        if (!Directory.Exists(registryDirectory))
        {
            if (recover)
            {
                throw new InvalidOperationException("The recovery registry is missing.");
            }
            return;
        }

        var own = Path.Combine(registryDirectory, Generation + ".brew-plan-recovery.marker");
        var markers = Directory
            .EnumerateFiles(registryDirectory)
            .Where(path =>
                path.EndsWith(".brew-plan-recovery.marker", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".equipment-recovery.marker", StringComparison.OrdinalIgnoreCase)
            )
            .ToArray();
        if (recover)
        {
            if (
                !File.Exists(own)
                || markers.Length != 1
                || !string.Equals(markers[0], own, StringComparison.OrdinalIgnoreCase)
            )
            {
                throw new InvalidOperationException(
                    "Recovery requires only the matching BrewPlan recovery marker."
                );
            }
        }
        else if (markers.Length > 0)
        {
            throw new InvalidOperationException(
                "An unresolved persistent GET maintenance marker exists."
            );
        }
    }

    public const string Generation = "3569b40545ab702eed6149f26a7fb217";
    public const string DatabaseName = "bbget_3569b40545ab702eed6149f26a7fb217";
    public const string ReaderRoleName = "bbgetr_3569b40545ab702eed6149f26a7fb217";
    public const string BaselineHash =
        "13f7248254f9df5d72ed3da0b165aec02c025051985a25760a2c05f5209890b8";
    public const string CandidateHash =
        "885f2d73bd307dba92074c7b368c3e7788a4fd99a84d895aed350673b23a2189";
    private const string schemaHash =
        "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b";

    public static void ValidateBaseline(
        ReadTestDatabaseSettings settings,
        ReadDatabaseRegistryEntry entry,
        EquipmentFixtureOwnershipSnapshot ownership,
        string liveSchemaSha256
    )
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(ownership);
        if (
            settings.ExpectedDatabaseOid is null or 0
            || settings.ExpectedReaderRoleOid is null or 0
            || string.IsNullOrWhiteSpace(settings.ExpectedServerIdentity)
            || string.IsNullOrWhiteSpace(settings.ExpectedOwnershipNonce)
            || !System.Text.RegularExpressions.Regex.IsMatch(
                settings.ExpectedOwnershipNonce,
                "^[0-9a-f]{48}$"
            )
        )
        {
            throw new InvalidOperationException(
                "Independent read database identity is incomplete or malformed."
            );
        }
        if (
            settings.FixtureProfileId != ReadFixtureProfiles.BaselineId
            || settings.Generation != Generation
            || settings.DatabaseName != DatabaseName
            || settings.ReaderRoleName != ReaderRoleName
            || entry.Generation != Generation
            || entry.DatabaseName != DatabaseName
            || entry.ReaderRoleName != ReaderRoleName
            || entry.DatabaseOid != settings.ExpectedDatabaseOid.Value
            || entry.ReaderRoleOid != settings.ExpectedReaderRoleOid.Value
            || entry.ServerIdentity != settings.ExpectedServerIdentity
            || entry.OwnershipNonce != settings.ExpectedOwnershipNonce
            || entry.Stage != "Ready"
            || entry.CleanedUpAtUtc is not null
            || entry.SchemaSha256 != schemaHash
            || entry.FixtureSha256 != BaselineHash
            || liveSchemaSha256 != schemaHash
        )
        {
            throw new InvalidOperationException(
                "Configured, registered, or live baseline identity does not match the authorized BrewPlan transition."
            );
        }
        EquipmentFixtureUpdateGuard.ValidateLoginRestoration(settings, entry, ownership);
    }

    public static void ValidateManifests(
        ReadDatabaseManifest baseline,
        ReadDatabaseManifest candidate
    )
    {
        ArgumentNullException.ThrowIfNull(baseline);
        ArgumentNullException.ThrowIfNull(candidate);
        var acceptedBaseline = ReadDatabaseManifest.LoadDefault();
        var acceptedCandidate = new BrewPlanReadFixtureProfile().LoadExpectedManifest();
        var currentBaseline = ReadFixtureProfiles.GenerateExpectedManifest(
            ReadFixtureProfiles.BaselineId
        );
        var currentCandidate = new BrewPlanReadFixtureProfile().GenerateCurrentExpectedManifest();
        if (!baseline.Matches(acceptedBaseline, out var baselineReason))
        {
            throw new InvalidOperationException(
                "Accepted baseline manifest mismatch: " + baselineReason
            );
        }
        if (!candidate.Matches(acceptedCandidate, out var candidateReason))
        {
            throw new InvalidOperationException(
                "Accepted candidate manifest mismatch: " + candidateReason
            );
        }
        if (!baseline.Matches(currentBaseline, out var currentBaselineReason))
        {
            throw new InvalidOperationException(
                "Current baseline source fingerprint mismatch: " + currentBaselineReason
            );
        }
        if (!candidate.Matches(currentCandidate, out var currentCandidateReason))
        {
            throw new InvalidOperationException(
                "Current candidate source fingerprint mismatch: " + currentCandidateReason
            );
        }
        if (
            baseline.FixtureSha256 != BaselineHash
            || candidate.FixtureSha256 != CandidateHash
            || baseline.Tables.Count != 16
            || candidate.Tables.Count != 18
        )
        {
            throw new InvalidOperationException(
                $"Pinned BrewPlan transition manifests do not match (baseline={baseline.FixtureSha256}/{baseline.Tables.Count}, candidate={candidate.FixtureSha256}/{candidate.Tables.Count})."
            );
        }
    }

    public static BrewPlanFixtureDataState ClassifyData(IReadOnlyList<ReadTableManifest> tables)
    {
        ArgumentNullException.ThrowIfNull(tables);
        var candidate = new BrewPlanReadFixtureProfile().LoadExpectedManifest();
        if (Matches(tables, candidate.Tables))
        {
            return BrewPlanFixtureDataState.Candidate;
        }
        var unchanged = ReadDatabaseManifest
            .LoadDefault()
            .Tables.Where(table =>
                table.TableName
                    is not "brew_plan"
                        and not "brew_plan_revision"
                        and not "brew_plan_ingredient"
            );
        var baseline = unchanged
            .Concat([
                Table(
                    "brew_plan",
                    ReadFixtureData.CreateBrewPlans().Select(BrewPlanReadFixtureData.EncodeBrewPlan)
                ),
                Table(
                    "brew_plan_revision",
                    ReadFixtureData
                        .CreateBrewPlanRevisions()
                        .Select(BrewPlanReadFixtureData.EncodeBrewPlanRevision)
                ),
                Table(
                    "brew_plan_ingredient",
                    ReadFixtureData
                        .CreateBrewPlanIngredients()
                        .Select(BrewPlanReadFixtureData.EncodeBrewPlanIngredient)
                ),
                Table("brew_plan_step", []),
                Table("brew_session", []),
            ])
            .ToArray();
        if (Matches(tables, baseline))
        {
            return BrewPlanFixtureDataState.Baseline;
        }
        throw new InvalidOperationException(
            "Live BrewPlan rows are neither the exact full baseline nor the accepted candidate."
        );
    }

    public static void ValidateAffectedRows(IEnumerable<int> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var values = rows.ToArray();
        if (values.Length != 48 || values.Any(value => value != 1))
        {
            throw new InvalidOperationException(
                "The accepted BrewPlan batch must affect exactly one row in each of 48 commands."
            );
        }
    }

    public static void ValidateEvidenceDirectory(string path, string repositoryRoot, bool recover)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
        var root = Path.GetFullPath(repositoryRoot);
        var allowedRoot = Path.GetFullPath(
            Path.Combine(root, ".artifacts", "brew-plan-fixtures-01")
        );
        var target = Path.GetFullPath(path);
        if (
            !target.StartsWith(
                allowedRoot + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            throw new InvalidOperationException(
                "Evidence must be a dedicated child directory of .artifacts/brew-plan-fixtures-01."
            );
        }
        CheckNoReparsePath(allowedRoot, target);
        if (recover ? !Directory.Exists(target) : Directory.Exists(target) || File.Exists(target))
        {
            throw new InvalidOperationException(
                recover
                    ? "Recovery evidence directory must already exist."
                    : "Normal maintenance requires a fresh evidence directory."
            );
        }
    }

    internal static void CheckNoReparsePath(string allowedRoot, string target)
    {
        var root = Path.GetFullPath(allowedRoot);
        var fullTarget = Path.GetFullPath(target);
        var current = new DirectoryInfo(root);
        while (current is not null)
        {
            if (current.Exists && (current.Attributes & FileAttributes.ReparsePoint) != 0)
            {
                throw new InvalidOperationException("Evidence path contains a reparse point.");
            }
            current = current.Parent;
        }
        var relative = Path.GetRelativePath(root, fullTarget);
        var walking = root;
        foreach (
            var part in relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
        )
        {
            walking = Path.Combine(walking, part);
            if (
                (Directory.Exists(walking) || File.Exists(walking))
                && (File.GetAttributes(walking) & FileAttributes.ReparsePoint) != 0
            )
            {
                throw new InvalidOperationException("Evidence path contains a reparse point.");
            }
        }
        if (Directory.Exists(fullTarget))
        {
            var pending = new Stack<string>();
            pending.Push(fullTarget);
            while (pending.TryPop(out var directory))
            {
                foreach (var entry in Directory.EnumerateFileSystemEntries(directory))
                {
                    var attributes = File.GetAttributes(entry);
                    if ((attributes & FileAttributes.ReparsePoint) != 0)
                    {
                        throw new InvalidOperationException(
                            "Evidence directory contains a reparse point."
                        );
                    }
                    if ((attributes & FileAttributes.Directory) != 0)
                    {
                        pending.Push(entry);
                    }
                }
            }
        }
    }

    private static bool Matches(
        IReadOnlyList<ReadTableManifest> actual,
        IReadOnlyList<ReadTableManifest> expected
    )
    {
        if (
            actual.Count != 18
            || expected.Count != 18
            || actual.Select(value => value.TableName).Distinct(StringComparer.Ordinal).Count()
                != 18
        )
        {
            return false;
        }
        var expectedByName = expected.ToDictionary(
            value => value.TableName,
            StringComparer.Ordinal
        );
        return actual.All(value =>
            expectedByName.TryGetValue(value.TableName, out var expectedValue)
            && value == expectedValue
        );
    }

    private static ReadTableManifest Table(string name, IEnumerable<string> rows)
    {
        var values = rows.Order(StringComparer.Ordinal).ToArray();
        return new ReadTableManifest(
            name,
            values.Length,
            Convert
                .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n", values))))
                .ToLowerInvariant()
        );
    }
}
