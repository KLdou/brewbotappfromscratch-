using System.Security.Cryptography;
using System.Text.Json;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Fixtures.Reads.Unified;
using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class UnifiedReadFixtureTests
{
    private static readonly IReadOnlyDictionary<string, string> expectedKindMapping =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["Malt"] = "Malt",
            ["Hop"] = "Hop",
            ["Yeast"] = "Yeast",
            ["Grain"] = "Adjunct",
            ["Flakes"] = "Adjunct",
            ["BrewingAid"] = "FiningOrProcessingAid",
        };

    [Fact]
    public void Source_json_file_matches_pinned_sha256()
    {
        var path = UnifiedDictionaryFixtureLoader.LocateSourceJsonFile();
        Assert.True(File.Exists(path));

        var bytes = File.ReadAllBytes(path);
        var sha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

        Assert.Equal(UnifiedDictionaryFixtureLoader.ExpectedSourceSha256, sha256);
    }

    [Fact]
    public void Provenance_manifest_matches_exact_source_facts()
    {
        var manifestPath = UnifiedDictionaryFixtureLoader.LocateProvenanceManifestFile();
        Assert.True(File.Exists(manifestPath));

        var manifestJson = File.ReadAllText(manifestPath);
        using var manifestDoc = JsonDocument.Parse(manifestJson);
        var root = manifestDoc.RootElement;

        // 1. Source SHA-256 match
        Assert.Equal(
            UnifiedDictionaryFixtureLoader.ExpectedSourceSha256,
            root.GetProperty("sourceJsonSha256").GetString()
        );

        // 2. Exact counts match
        var counts = root.GetProperty("counts");
        Assert.Equal(354, counts.GetProperty("ingredients").GetInt32());
        Assert.Equal(1000, counts.GetProperty("rawAliases").GetInt32());
        Assert.Equal(207, counts.GetProperty("substitutions").GetInt32());
        Assert.Equal(0, counts.GetProperty("userRows").GetInt32());

        // 3. Kind counts match
        var kindCounts = root.GetProperty("kindCounts");
        Assert.Equal(7, kindCounts.GetProperty("Adjunct").GetInt32());
        Assert.Equal(1, kindCounts.GetProperty("FiningOrProcessingAid").GetInt32());
        Assert.Equal(88, kindCounts.GetProperty("Hop").GetInt32());
        Assert.Equal(59, kindCounts.GetProperty("Malt").GetInt32());
        Assert.Equal(199, kindCounts.GetProperty("Yeast").GetInt32());

        // 4. Ambiguous aliases contain exact source spellings and correct IDs
        var ambiguous = root.GetProperty("ambiguousAliases").EnumerateArray().ToList();
        Assert.Equal(2, ambiguous.Count);

        var exp06277 = Assert.Single(
            ambiguous,
            a => a.GetProperty("normalizedAlias").GetString() == "EXP 06277"
        );
        var expSpellings = exp06277
            .GetProperty("exactSpellings")
            .EnumerateArray()
            .Select(s => s.GetString())
            .ToList();
        Assert.Equal(["Exp 06277"], expSpellings);
        var expIds = exp06277
            .GetProperty("ingredientIds")
            .EnumerateArray()
            .Select(id => id.GetGuid())
            .ToHashSet();
        Assert.Contains(ReadFixtureIds.LotusHop, expIds);
        Assert.Contains(ReadFixtureIds.SultanaHop, expIds);

        var wit = Assert.Single(
            ambiguous,
            a => a.GetProperty("normalizedAlias").GetString() == "LALLEMAND WIT"
        );
        var witSpellings = wit.GetProperty("exactSpellings")
            .EnumerateArray()
            .Select(s => s.GetString())
            .ToList();
        Assert.Equal(["Lallemand Wit", "Lallemand WIT"], witSpellings);
        var witIds = wit.GetProperty("ingredientIds")
            .EnumerateArray()
            .Select(id => id.GetGuid())
            .ToHashSet();
        Assert.Contains(ReadFixtureIds.LallemandWit1, witIds);
        Assert.Contains(ReadFixtureIds.LallemandWit2, witIds);

        using var sourceDoc = JsonDocument.Parse(
            File.ReadAllBytes(UnifiedDictionaryFixtureLoader.LocateSourceJsonFile())
        );
        var sourceTables = sourceDoc.RootElement.GetProperty("tables");
        var sourceIngredients = sourceTables
            .GetProperty("unified_ingredients")
            .EnumerateArray()
            .ToList();
        var ingredientIds = sourceIngredients
            .Select(row => row.GetProperty("Id").GetGuid())
            .ToHashSet();
        var sourceScopes = sourceIngredients
            .GroupBy(row => row.GetProperty("UsageScope").GetString()!)
            .ToDictionary(group => group.Key, group => group.Count());
        var manifestScopes = root.GetProperty("usageScopes")
            .EnumerateObject()
            .ToDictionary(property => property.Name, property => property.Value.GetInt32());
        Assert.Equal(
            sourceScopes.OrderBy(pair => pair.Key),
            manifestScopes.OrderBy(pair => pair.Key)
        );

        // 5. Preserve every substitution field and both relationship endpoints.
        var sourceSubstitutions = sourceTables
            .GetProperty("unified_ingredient_substitutions")
            .EnumerateArray()
            .ToDictionary(row => row.GetProperty("Id").GetGuid());
        var subs = root.GetProperty("preservedSubstitutionProvenance").EnumerateArray().ToList();
        Assert.Equal(207, subs.Count);
        Assert.Equal(
            sourceSubstitutions.Keys.OrderBy(id => id),
            subs.Select(row => row.GetProperty("Id").GetGuid()).OrderBy(id => id)
        );
        foreach (var sub in subs)
        {
            var original = sourceSubstitutions[sub.GetProperty("Id").GetGuid()];
            Assert.Equal(
                original.GetProperty("Ratio").GetDecimal(),
                sub.GetProperty("Ratio").GetDecimal()
            );
            Assert.Equal(
                original.GetProperty("Notes").GetString(),
                sub.GetProperty("Notes").GetString()
            );
            Assert.Equal(
                original.GetProperty("CreatedAtUtc").GetDateTimeOffset(),
                sub.GetProperty("CreatedAtUtc").GetDateTimeOffset()
            );
            foreach (
                var endpoint in new[] { "SourceUnifiedIngredientId", "TargetUnifiedIngredientId" }
            )
            {
                var endpointId = sub.GetProperty(endpoint).GetGuid();
                Assert.Equal(original.GetProperty(endpoint).GetGuid(), endpointId);
                Assert.Contains(endpointId, ingredientIds);
            }
        }
    }

    [Fact]
    public void Loader_maps_every_source_field_and_alias_authoritatively()
    {
        var sourcePath = UnifiedDictionaryFixtureLoader.LocateSourceJsonFile();
        using var sourceDoc = JsonDocument.Parse(File.ReadAllBytes(sourcePath));
        var tables = sourceDoc.RootElement.GetProperty("tables");

        var sourceIngredients = tables.GetProperty("unified_ingredients").EnumerateArray().ToList();
        var sourceAliases = tables
            .GetProperty("unified_ingredient_aliases")
            .EnumerateArray()
            .ToList();
        var sourceSubstitutions = tables
            .GetProperty("unified_ingredient_substitutions")
            .EnumerateArray()
            .ToList();

        Assert.Equal(354, sourceIngredients.Count);
        Assert.Equal(1000, sourceAliases.Count);
        Assert.Equal(207, sourceSubstitutions.Count);

        var loaded = UnifiedDictionaryFixtureLoader.LoadCanonicalIngredients();
        Assert.Equal(354, loaded.Count);

        var loadedById = loaded.ToDictionary(x => x.Id);

        // Verify every source ingredient is mapped with full fidelity
        foreach (var src in sourceIngredients)
        {
            var id = src.GetProperty("Id").GetGuid();
            Assert.True(
                loadedById.TryGetValue(id, out var target),
                $"Missing target ingredient: {id}"
            );

            var rawKind = src.GetProperty("Kind").GetString()!;
            Assert.Equal(expectedKindMapping[rawKind], target!.Kind);
            Assert.Equal(src.GetProperty("UnifiedKey").GetString(), target.CanonicalKey);
            Assert.Equal(src.GetProperty("CanonicalName").GetString(), target.Name);
            Assert.Equal(src.GetProperty("CreatedAtUtc").GetDateTimeOffset(), target.CreatedAt);
            Assert.Equal(src.GetProperty("UpdatedAtUtc").GetDateTimeOffset(), target.UpdatedAt);

            Assert.Null(target.ParentId);
            Assert.Null(target.Description);
            Assert.True(target.IsActive);
            Assert.Equal("Tracked", target.DefaultStockMode);
            Assert.Equal(1, target.ConcurrencyVersion);
        }

        // Verify every source alias is present in the target ingredient's aliases
        var totalMappedAliases = 0;
        foreach (var row in loaded)
        {
            totalMappedAliases += row.Aliases.Length;
        }
        Assert.Equal(1000, totalMappedAliases);

        foreach (var srcAlias in sourceAliases)
        {
            var ingId = srcAlias.GetProperty("UnifiedIngredientId").GetGuid();
            var aliasText = srcAlias.GetProperty("Alias").GetString();
            Assert.True(loadedById.TryGetValue(ingId, out var target));
            Assert.Contains(aliasText, target!.Aliases);
        }
    }

    [Fact]
    public void Loader_preserves_real_pilsner_and_magnum_provenance()
    {
        var rows = UnifiedDictionaryFixtureLoader.LoadCanonicalIngredients();

        // Real Pilsner
        var pilsner = Assert.Single(rows, x => x.Id == ReadFixtureIds.PilsnerMalt);
        Assert.Equal("barley_pilsner", pilsner.CanonicalKey);
        Assert.Equal("Ячменный солод Pilsner (~3-4 EBC)", pilsner.Name);
        Assert.Equal("Malt", pilsner.Kind);
        Assert.Contains("Pilsner", pilsner.Aliases);
        Assert.Contains("Пилснер", pilsner.Aliases);
        Assert.Contains("Pilsner Malt", pilsner.Aliases);
        Assert.Contains("Pilsen", pilsner.Aliases);

        // Real Magnum
        var magnum = Assert.Single(rows, x => x.Id == ReadFixtureIds.MagnumHop);
        Assert.Equal("hop_magnum", magnum.CanonicalKey);
        Assert.Equal("Magnum", magnum.Name);
        Assert.Equal("Hop", magnum.Kind);
        Assert.Contains("Магнум", magnum.Aliases);
        Assert.Contains("Hallertau Magnum", magnum.Aliases);
        Assert.Contains("Magnum", magnum.Aliases);
    }

    [Fact]
    public void Loader_preserves_real_ambiguous_aliases_and_rejects_invented_spellings()
    {
        var rows = UnifiedDictionaryFixtureLoader.LoadCanonicalIngredients();

        // Real Exp 06277
        var expMatches = rows.Where(r =>
                r.Aliases.Any(a => a.Contains("Exp 06277", StringComparison.OrdinalIgnoreCase))
            )
            .ToList();
        Assert.Equal(2, expMatches.Count);
        var expIds = expMatches.Select(x => x.Id).ToHashSet();
        Assert.Contains(ReadFixtureIds.LotusHop, expIds);
        Assert.Contains(ReadFixtureIds.SultanaHop, expIds);

        // Real Lallemand Wit
        var witMatches = rows.Where(r =>
                r.Aliases.Any(a =>
                    string.Equals(a, "Lallemand Wit", StringComparison.OrdinalIgnoreCase)
                )
            )
            .ToList();
        Assert.Equal(2, witMatches.Count);
        var witIds = witMatches.Select(x => x.Id).ToHashSet();
        Assert.Contains(ReadFixtureIds.LallemandWit1, witIds);
        Assert.Contains(ReadFixtureIds.LallemandWit2, witIds);

        // Ensure NO invented no-space spellings exist in any alias
        Assert.DoesNotContain(
            rows,
            r => r.Aliases.Any(a => a.Contains("EXP06277", StringComparison.OrdinalIgnoreCase))
        );
        Assert.DoesNotContain(
            rows,
            r => r.Aliases.Any(a => a.Contains("LALLEMANDWIT", StringComparison.OrdinalIgnoreCase))
        );
    }

    [Fact]
    public void FixtureData_composes_imported_and_synthetic_without_collision()
    {
        var allRows = ReadFixtureData.CreateCanonicalIngredients();
        var syntheticRows = ReadFixtureData.CreateSyntheticCanonicalIngredients();

        // 354 imported + 15 synthetic = 369 total rows
        Assert.Equal(15, syntheticRows.Count);
        Assert.Equal(369, allRows.Count);

        // All IDs must be unique
        var allIds = allRows.Select(x => x.Id).ToHashSet();
        Assert.Equal(369, allIds.Count);

        // All CanonicalKeys must be unique
        var allKeys = allRows.Select(x => x.CanonicalKey).ToHashSet(StringComparer.Ordinal);
        Assert.Equal(369, allKeys.Count);

        // Synthetic aliases must not collide with imported aliases or names
        var importedRows = allRows.Take(354).ToList();
        var importedNamesAndAliases = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var imp in importedRows)
        {
            importedNamesAndAliases.Add(imp.Name);
            foreach (var alias in imp.Aliases)
            {
                importedNamesAndAliases.Add(alias);
            }
        }

        foreach (var syn in syntheticRows)
        {
            Assert.DoesNotContain(syn.Name, importedNamesAndAliases);
            foreach (var alias in syn.Aliases)
            {
                Assert.DoesNotContain(alias, importedNamesAndAliases);
            }
        }
    }

    [Fact]
    public void Current_read_fixtures_manifest_matches_pinned_manifest()
    {
        var expected = ReadFixtureData.BuildExpectedManifest(
            "599756cee09a973ee69905254b5ec6e2b746f87d5814d904e6abc23dd57be78b",
            ["20261007192548_InitialFullSchema"]
        );

        var manifestPath = Path.Combine(
            AppContext.BaseDirectory,
            "Fixtures",
            "Reads",
            "read-fixtures.manifest.json"
        );
        if (!File.Exists(manifestPath))
        {
            manifestPath = Path.Combine(
                Directory.GetCurrentDirectory(),
                "server",
                "tests",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                "read-fixtures.manifest.json"
            );
        }

        Assert.True(File.Exists(manifestPath));
        var pinned = ReadDatabaseManifest.FromJson(File.ReadAllText(manifestPath));

        Assert.True(expected.Matches(pinned, out var driftReason), driftReason);
    }
}
