using System.Security.Cryptography;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public static class ReadFixtureProfileSourceFingerprint
{
    private static readonly string[] brewPlanSourcePaths =
    [
        "Fixtures/Reads/BrewPlanFixtureIds.cs",
        "Fixtures/Reads/BrewPlanReadFixtureData.cs",
        "Fixtures/Reads/BrewPlanFixtureProfileData.cs",
        "Fixtures/Reads/DeterministicRowEncoder.cs",
        "Postgres/Reads/ReadFixtureProfiles.cs",
        "Postgres/Reads/BrewPlanReadFixtureProfile.cs",
        "Postgres/Reads/BrewPlanFixtureQueries.cs",
        "Postgres/Reads/ReadFixtureProfileSourceFingerprint.cs",
    ];

    private static readonly string[] brewPlanResourcesSourcePaths =
    [
        .. brewPlanSourcePaths,
        "Fixtures/Reads/BrewPlanResourcesFixtureIds.cs",
        "Fixtures/Reads/BrewPlanResourcesFixtureData.cs",
        "Fixtures/Reads/BrewPlanResourcesFixtureProfileData.cs",
        "Postgres/Reads/BrewPlanResourcesFixtureQueries.cs",
        "Postgres/Reads/BrewPlanResourcesReadFixtureProfile.cs",
    ];

    private static readonly string[] brewSessionDetailSourcePaths =
    [
        .. brewPlanResourcesSourcePaths,
        "Fixtures/Reads/BrewSessionDetailFixtureData.cs",
        "Fixtures/Reads/BrewSessionDetailFixtureEncoder.cs",
        "Fixtures/Reads/BrewSessionDetailFixtureProfileData.cs",
        "Postgres/Reads/BrewSessionDetailFixtureQueries.cs",
        "Postgres/Reads/BrewSessionDetailReadFixtureProfile.cs",
    ];

    private static readonly string[] brewMeasurementSourcePaths =
    [
        .. brewSessionDetailSourcePaths,
        "Fixtures/Reads/BrewMeasurementFixtureData.cs",
        "Fixtures/Reads/BrewMeasurementFixtureEncoder.cs",
        "Fixtures/Reads/BrewMeasurementFixtureProfileData.cs",
        "Postgres/Reads/BrewMeasurementFixtureQueries.cs",
        "Postgres/Reads/BrewMeasurementReadFixtureProfile.cs",
    ];

    private static readonly string[] inventoryHistorySourcePaths =
    [
        .. brewMeasurementSourcePaths,
        "Fixtures/Reads/InventoryHistoryFixtureData.cs",
        "Fixtures/Reads/InventoryHistoryFixtureEncoder.cs",
        "Fixtures/Reads/InventoryHistoryFixtureProfileData.cs",
        "Postgres/Reads/InventoryHistoryFixtureQueries.cs",
        "Postgres/Reads/InventoryHistoryReadFixtureProfile.cs",
    ];

    private static readonly string[] actualResultsSourcePaths =
    [
        .. inventoryHistorySourcePaths,
        "Postgres/Reads/ActualResultSessionFixtureQueries.cs",
        "Fixtures/Reads/ActualResultSessionFixtureEncoder.cs",
        "Fixtures/Reads/ActualResultFixtureIds.cs",
        "Fixtures/Reads/ActualResultFixtureData.cs",
        "Fixtures/Reads/ActualResultFixtureEncoder.cs",
        "Fixtures/Reads/ActualResultFixtureProfileData.cs",
        "Postgres/Reads/ActualResultFixtureQueries.cs",
        "Postgres/Reads/ActualResultReadFixtureProfile.cs",
    ];

    private static readonly string[] sessionAnalysisSourcePaths =
    [
        .. actualResultsSourcePaths,
        "Fixtures/Reads/SessionAnalysisFixtureIds.cs",
        "Fixtures/Reads/SessionAnalysisFixtureData.cs",
        "Fixtures/Reads/SessionAnalysisFixtureEncoder.cs",
        "Fixtures/Reads/SessionAnalysisFixtureProfileData.cs",
        "Postgres/Reads/SessionAnalysisFixtureQueries.cs",
        "Postgres/Reads/SessionAnalysisGetSeed.cs",
        "Postgres/Reads/SessionAnalysisReadFixtureProfile.cs",
    ];

    private static readonly string[] equipmentResourcesSourcePaths =
    [
        .. sessionAnalysisSourcePaths,
        "Fixtures/Reads/EquipmentResourcesFixtureIds.cs",
        "Fixtures/Reads/EquipmentResourcesFixtureData.cs",
        "Fixtures/Reads/EquipmentResourcesFixtureEncoder.cs",
        "Fixtures/Reads/EquipmentResourcesFixtureProfileData.cs",
        "Postgres/Reads/EquipmentResourcesFixtureQueries.cs",
        "Postgres/Reads/EquipmentResourcesReadFixtureProfile.cs",
    ];

    public static string Compute(
        string profileId,
        string baselineSourceSha256,
        IReadOnlyDictionary<string, byte[]> sources
    )
    {
        ArgumentNullException.ThrowIfNull(profileId);
        ArgumentNullException.ThrowIfNull(baselineSourceSha256);
        ArgumentNullException.ThrowIfNull(sources);
        _ = ReadFixtureProfiles.Resolve(profileId);
        if (!IsSha256(baselineSourceSha256))
        {
            throw new ArgumentException(
                "The baseline source fingerprint is invalid.",
                nameof(baselineSourceSha256)
            );
        }
        var fields = new List<object?> { profileId, baselineSourceSha256 };
        foreach (var source in sources.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            if (string.IsNullOrEmpty(source.Key))
            {
                throw new ArgumentException("Source paths must be non-empty.", nameof(sources));
            }
            if (source.Value is null)
            {
                throw new ArgumentException(
                    "Source file contents must be non-null.",
                    nameof(sources)
                );
            }
            fields.Add(source.Key);
            fields.Add(Hash(source.Value));
        }
        var row = DeterministicRowEncoder.EncodeRow(fields.ToArray());
        return Hash(Encoding.UTF8.GetBytes(row));
    }

    internal static string ComputeCurrent(string baselineSourceSha256)
    {
        return ComputeCurrent(ReadFixtureProfiles.BrewPlanId, baselineSourceSha256);
    }

    internal static string ComputeCurrent(string profileId, string baselineSourceSha256)
    {
        var profile = ReadFixtureProfiles.Resolve(profileId);
        var paths = profile switch
        {
            BrewPlanReadFixtureProfile => brewPlanSourcePaths,
            BrewPlanResourcesReadFixtureProfile => brewPlanResourcesSourcePaths,
            BrewSessionDetailReadFixtureProfile => brewSessionDetailSourcePaths,
            BrewMeasurementReadFixtureProfile => brewMeasurementSourcePaths,
            InventoryHistoryReadFixtureProfile => inventoryHistorySourcePaths,
            ActualResultReadFixtureProfile => actualResultsSourcePaths,
            SessionAnalysisReadFixtureProfile => sessionAnalysisSourcePaths,
            EquipmentResourcesReadFixtureProfile => equipmentResourcesSourcePaths,
            _ => throw new InvalidOperationException(
                "The requested read fixture profile has no candidate source fingerprint."
            ),
        };
        var root = FindRepositoryRoot();
        var supportRoot = Path.Combine(root, "server", "tests", "BrewBotApp.TestSupport");
        var sources = paths.ToDictionary(
            path => path,
            path =>
                File.ReadAllBytes(
                    Path.Combine(supportRoot, path.Replace('/', Path.DirectorySeparatorChar))
                ),
            StringComparer.Ordinal
        );
        return Compute(profile.Id, baselineSourceSha256, sources);
    }

    private static string FindRepositoryRoot()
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
        current = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "server", "BrewBotApp.slnx")))
            {
                return current.FullName;
            }
            current = current.Parent;
        }
        throw new InvalidOperationException(
            "Could not locate repository root for fixture source verification."
        );
    }

    private static bool IsSha256(string value) =>
        value.Length == 64
        && value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Hash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
