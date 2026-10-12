using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BrewBotApp.Infrastructure.Persistence.Models.Dictionary;

namespace BrewBotApp.TestSupport.Fixtures.Reads.Unified;

public static class UnifiedDictionaryFixtureLoader
{
    public const string ExpectedSourceSha256 =
        "0ff77207b3dcf1858c308bc1e18fdf3053f5628563f0f584d550261f889a183b";

    private static readonly IReadOnlyDictionary<string, string> kindMapping = new Dictionary<
        string,
        string
    >(StringComparer.Ordinal)
    {
        ["Malt"] = "Malt",
        ["Hop"] = "Hop",
        ["Yeast"] = "Yeast",
        ["Grain"] = "Adjunct",
        ["Flakes"] = "Adjunct",
        ["BrewingAid"] = "FiningOrProcessingAid",
    };

    public static string LocateSourceJsonFile()
    {
        var candidates = new[]
        {
            Path.Combine(
                AppContext.BaseDirectory,
                "Fixtures",
                "Reads",
                "Unified",
                "unified-dictionary.source.json"
            ),
            Path.Combine(AppContext.BaseDirectory, "unified-dictionary.source.json"),
            Path.Combine(
                AppContext.BaseDirectory,
                "..",
                "..",
                "..",
                "..",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                "Unified",
                "unified-dictionary.source.json"
            ),
            Path.Combine(
                Directory.GetCurrentDirectory(),
                "server",
                "tests",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                "Unified",
                "unified-dictionary.source.json"
            ),
        };

        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                return Path.GetFullPath(path);
            }
        }

        throw new FileNotFoundException(
            "Could not locate unified-dictionary.source.json in candidate locations."
        );
    }

    public static string LocateProvenanceManifestFile()
    {
        var candidates = new[]
        {
            Path.Combine(
                AppContext.BaseDirectory,
                "Fixtures",
                "Reads",
                "Unified",
                "unified-provenance.manifest.json"
            ),
            Path.Combine(AppContext.BaseDirectory, "unified-provenance.manifest.json"),
            Path.Combine(
                AppContext.BaseDirectory,
                "..",
                "..",
                "..",
                "..",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                "Unified",
                "unified-provenance.manifest.json"
            ),
            Path.Combine(
                Directory.GetCurrentDirectory(),
                "server",
                "tests",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                "Unified",
                "unified-provenance.manifest.json"
            ),
        };

        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                return Path.GetFullPath(path);
            }
        }

        throw new FileNotFoundException(
            "Could not locate unified-provenance.manifest.json in candidate locations."
        );
    }

    public static IReadOnlyList<CanonicalIngredientRow> LoadCanonicalIngredients(
        string? sourceJsonPath = null
    )
    {
        var resolvedPath = sourceJsonPath ?? LocateSourceJsonFile();
        var rawBytes = File.ReadAllBytes(resolvedPath);
        var actualSha256 = Convert.ToHexString(SHA256.HashData(rawBytes)).ToLowerInvariant();

        if (!string.Equals(actualSha256, ExpectedSourceSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Source unified dictionary SHA-256 mismatch. Expected: {ExpectedSourceSha256}, Actual: {actualSha256}"
            );
        }

        using var doc = JsonDocument.Parse(rawBytes);
        var tables = doc.RootElement.GetProperty("tables");

        // 1. Map aliases grouped by ingredient UUID
        var rawAliases = tables.GetProperty("unified_ingredient_aliases");
        var aliasesByIngredient = new Dictionary<Guid, List<string>>();

        foreach (var aliasElement in rawAliases.EnumerateArray())
        {
            var ingredientId = aliasElement.GetProperty("UnifiedIngredientId").GetGuid();
            var aliasText = aliasElement.GetProperty("Alias").GetString();

            if (string.IsNullOrWhiteSpace(aliasText))
            {
                continue;
            }

            if (!aliasesByIngredient.TryGetValue(ingredientId, out var aliasList))
            {
                aliasList = new List<string>();
                aliasesByIngredient[ingredientId] = aliasList;
            }

            if (!aliasList.Contains(aliasText, StringComparer.Ordinal))
            {
                aliasList.Add(aliasText);
            }
        }

        // 2. Map canonical ingredients
        var rawIngredients = tables.GetProperty("unified_ingredients");
        var results = new List<CanonicalIngredientRow>();

        foreach (var ingElement in rawIngredients.EnumerateArray())
        {
            var id = ingElement.GetProperty("Id").GetGuid();
            var sourceKind = ingElement.GetProperty("Kind").GetString()!;
            if (!kindMapping.TryGetValue(sourceKind, out var mappedKind))
            {
                throw new InvalidOperationException(
                    $"Unknown source ingredient kind: '{sourceKind}' for ingredient {id}."
                );
            }

            var unifiedKey = ingElement.GetProperty("UnifiedKey").GetString()!;
            var canonicalName = ingElement.GetProperty("CanonicalName").GetString()!;
            var createdAt = ingElement.GetProperty("CreatedAtUtc").GetDateTimeOffset();
            var updatedAt = ingElement.GetProperty("UpdatedAtUtc").GetDateTimeOffset();
            var isDeleted = ingElement.GetProperty("IsDeleted").GetBoolean();
            var seedStatus = ingElement.GetProperty("SeedStatus").GetString();

            var aliases = aliasesByIngredient.TryGetValue(id, out var ingredientAliases)
                ? ingredientAliases.ToArray()
                : [];

            results.Add(
                new CanonicalIngredientRow
                {
                    Id = id,
                    CanonicalKey = unifiedKey,
                    Kind = mappedKind,
                    ParentId = null,
                    Name = canonicalName,
                    Aliases = aliases,
                    Description = null,
                    IsActive =
                        !isDeleted && string.Equals(seedStatus, "Active", StringComparison.Ordinal),
                    DefaultStockMode = "Tracked",
                    CreatedAt = createdAt,
                    UpdatedAt = updatedAt,
                    ConcurrencyVersion = 1,
                }
            );
        }

        return results.OrderBy(x => x.Id).ToList();
    }
}
