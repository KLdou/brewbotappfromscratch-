using System.Text.Json;

namespace BrewBotApp.TestSupport.Postgres.Reads;

public sealed record ReadTableManifest(string TableName, long RowCount, string ContentSha256);

public sealed record ReadDatabaseManifest(
    int ManifestVersion,
    string SchemaSha256,
    IReadOnlyList<string> Migrations,
    string FixtureSha256,
    IReadOnlyList<ReadTableManifest> Tables,
    string MigrationSourceSha256 = "",
    string FixtureSourceSha256 = ""
)
{
    private static readonly JsonSerializerOptions jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private static readonly JsonSerializerOptions crlfJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        NewLine = "\r\n",
    };

    public static ReadDatabaseManifest Create(
        int manifestVersion,
        string schemaSha256,
        IEnumerable<string> migrations,
        string fixtureSha256,
        IEnumerable<ReadTableManifest> tables
    )
    {
        var sortedMigrations = migrations.OrderBy(m => m, StringComparer.Ordinal).ToList();

        var sortedTables = tables.OrderBy(t => t.TableName, StringComparer.Ordinal).ToList();

        return new ReadDatabaseManifest(
            manifestVersion,
            schemaSha256,
            sortedMigrations,
            fixtureSha256,
            sortedTables
        );
    }

    public static ReadDatabaseManifest CreateCurrent(
        string schemaSha256,
        string fixtureSha256,
        IEnumerable<ReadTableManifest> tables
    )
    {
        var root = FindRepositoryRoot();
        var migrationDirectory = Path.Combine(
            root,
            "server",
            "src",
            "BrewBotApp.Infrastructure",
            "Persistence",
            "Migrations"
        );
        var migrationFiles = Directory
            .GetFiles(migrationDirectory, "*.cs")
            .OrderBy(Path.GetFileName, StringComparer.Ordinal)
            .ToArray();
        var migrations = migrationFiles
            .Select(path => Path.GetFileName(path).Split('_', 2)[0])
            .Where(value => char.IsDigit(value[0]))
            .Distinct(StringComparer.Ordinal)
            .OrderBy(value => value, StringComparer.Ordinal)
            .ToArray();
        var manifest = Create(1, schemaSha256, migrations, fixtureSha256, tables);
        return manifest with
        {
            MigrationSourceSha256 = HashFiles(migrationFiles),
            FixtureSourceSha256 = HashFiles([
                Path.Combine(
                    root,
                    "server",
                    "tests",
                    "BrewBotApp.TestSupport",
                    "Fixtures",
                    "Reads",
                    "EquipmentReadFixtureData.cs"
                ),
                Path.Combine(
                    root,
                    "server",
                    "tests",
                    "BrewBotApp.TestSupport",
                    "Fixtures",
                    "Reads",
                    "ReadFixtureData.cs"
                ),
                Path.Combine(
                    root,
                    "server",
                    "tests",
                    "BrewBotApp.TestSupport",
                    "Fixtures",
                    "Reads",
                    "ReadFixtureIds.cs"
                ),
                Path.Combine(
                    root,
                    "server",
                    "tests",
                    "BrewBotApp.TestSupport",
                    "Fixtures",
                    "Reads",
                    "RecipeReadFixtureData.cs"
                ),
                Path.Combine(
                    root,
                    "server",
                    "tests",
                    "BrewBotApp.TestSupport",
                    "Fixtures",
                    "Reads",
                    "Unified",
                    "UnifiedDictionaryFixtureLoader.cs"
                ),
                Path.Combine(
                    root,
                    "server",
                    "tests",
                    "BrewBotApp.TestSupport",
                    "Fixtures",
                    "Reads",
                    "Unified",
                    "unified-dictionary.source.json"
                ),
                Path.Combine(
                    root,
                    "server",
                    "tests",
                    "BrewBotApp.TestSupport",
                    "Fixtures",
                    "Reads",
                    "Unified",
                    "unified-provenance.manifest.json"
                ),
            ]),
        };
    }

    private static string HashFiles(IEnumerable<string> files)
    {
        var content = new System.Text.StringBuilder();
        foreach (var path in files.OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            var name = Path.GetFileName(path);
            var bytes = File.ReadAllBytes(path);
            content
                .Append(name.Length)
                .Append(':')
                .Append(name)
                .Append(bytes.Length)
                .Append(':')
                .Append(Convert.ToBase64String(bytes));
        }
        return Convert
            .ToHexString(
                System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(content.ToString())
                )
            )
            .ToLowerInvariant();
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
            "Could not locate repository root for manifest source verification."
        );
    }

    public static string ComputeFixtureSha256(IEnumerable<ReadTableManifest> tables)
    {
        var sortedTables = tables.OrderBy(t => t.TableName, StringComparer.Ordinal).ToList();
        var joined = string.Join(
            ";",
            sortedTables.Select(t => $"{t.TableName}:{t.RowCount}:{t.ContentSha256}")
        );
        return Convert
            .ToHexString(
                System.Security.Cryptography.SHA256.HashData(
                    System.Text.Encoding.UTF8.GetBytes(joined)
                )
            )
            .ToLowerInvariant();
    }

    public string ToJson()
    {
        return JsonSerializer.Serialize(this, jsonOptions);
    }

    public static string CrlfSerializerNewLine => crlfJsonOptions.NewLine!;

    public string ToCrlfJson()
    {
        return JsonSerializer.Serialize(this, crlfJsonOptions);
    }

    public static ReadDatabaseManifest FromJson(string json)
    {
        var manifest =
            JsonSerializer.Deserialize<ReadDatabaseManifest>(json, jsonOptions)
            ?? throw new InvalidOperationException(
                "Failed to deserialize read database manifest from JSON."
            );

        return Create(
            manifest.ManifestVersion,
            manifest.SchemaSha256,
            manifest.Migrations,
            manifest.FixtureSha256,
            manifest.Tables
        ) with
        {
            MigrationSourceSha256 = manifest.MigrationSourceSha256,
            FixtureSourceSha256 = manifest.FixtureSourceSha256,
        };
    }

    public static ReadDatabaseManifest LoadDefault()
    {
        var candidates = new[]
        {
            Path.Combine(
                AppContext.BaseDirectory,
                "Fixtures",
                "Reads",
                "read-fixtures.manifest.json"
            ),
            Path.Combine(AppContext.BaseDirectory, "read-fixtures.manifest.json"),
            Path.Combine(
                AppContext.BaseDirectory,
                "..",
                "..",
                "..",
                "..",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                "read-fixtures.manifest.json"
            ),
            Path.Combine(
                Directory.GetCurrentDirectory(),
                "server",
                "tests",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                "read-fixtures.manifest.json"
            ),
        };

        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                return FromJson(json);
            }
        }

        throw new FileNotFoundException(
            "Could not find default read-fixtures.manifest.json in search locations."
        );
    }

    public static ReadDatabaseManifest LoadPredecessor()
    {
        var candidates = new[]
        {
            Path.Combine(
                AppContext.BaseDirectory,
                "Fixtures",
                "Reads",
                "equipment-fixtures.predecessor.manifest.json"
            ),
            Path.Combine(AppContext.BaseDirectory, "equipment-fixtures.predecessor.manifest.json"),
            Path.Combine(
                AppContext.BaseDirectory,
                "..",
                "..",
                "..",
                "..",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                "equipment-fixtures.predecessor.manifest.json"
            ),
            Path.Combine(
                Directory.GetCurrentDirectory(),
                "server",
                "tests",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                "equipment-fixtures.predecessor.manifest.json"
            ),
        };

        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                return FromJson(json);
            }
        }

        throw new FileNotFoundException(
            "Could not find default equipment-fixtures.predecessor.manifest.json in search locations."
        );
    }

    public bool Matches(ReadDatabaseManifest other, out string? driftReason)
    {
        if (other is null)
        {
            driftReason = "Target manifest is null.";
            return false;
        }

        if (this.ManifestVersion != other.ManifestVersion)
        {
            driftReason =
                $"Manifest version mismatch: current is {this.ManifestVersion}, other is {other.ManifestVersion}.";
            return false;
        }

        if (
            !string.Equals(
                this.SchemaSha256,
                other.SchemaSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            driftReason =
                $"Schema SHA256 mismatch: expected '{this.SchemaSha256}', actual '{other.SchemaSha256}'.";
            return false;
        }

        if (this.Migrations.Count != other.Migrations.Count)
        {
            driftReason =
                $"Migrations count mismatch: expected {this.Migrations.Count}, actual {other.Migrations.Count}.";
            return false;
        }

        for (var i = 0; i < this.Migrations.Count; i++)
        {
            if (!string.Equals(this.Migrations[i], other.Migrations[i], StringComparison.Ordinal))
            {
                driftReason =
                    $"Migration mismatch at index {i}: expected '{this.Migrations[i]}', actual '{other.Migrations[i]}'.";
                return false;
            }
        }

        if (this.Tables.Count != other.Tables.Count)
        {
            driftReason =
                $"Table count mismatch: expected {this.Tables.Count}, actual {other.Tables.Count}.";
            return false;
        }

        if (
            !string.Equals(
                this.MigrationSourceSha256,
                other.MigrationSourceSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            driftReason = "Migration source hash mismatch.";
            return false;
        }
        if (
            !string.Equals(
                this.FixtureSourceSha256,
                other.FixtureSourceSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            driftReason = "Fixture source hash mismatch.";
            return false;
        }

        for (var i = 0; i < this.Tables.Count; i++)
        {
            var expectedTable = this.Tables[i];
            var actualTable = other.Tables[i];

            if (
                !string.Equals(
                    expectedTable.TableName,
                    actualTable.TableName,
                    StringComparison.Ordinal
                )
            )
            {
                driftReason =
                    $"Table name mismatch at index {i}: expected '{expectedTable.TableName}', actual '{actualTable.TableName}'.";
                return false;
            }

            if (expectedTable.RowCount != actualTable.RowCount)
            {
                driftReason =
                    $"Table '{expectedTable.TableName}' row count mismatch: expected {expectedTable.RowCount}, actual {actualTable.RowCount}.";
                return false;
            }

            if (
                !string.Equals(
                    expectedTable.ContentSha256,
                    actualTable.ContentSha256,
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                driftReason =
                    $"Table '{expectedTable.TableName}' content SHA256 mismatch: expected '{expectedTable.ContentSha256}', actual '{actualTable.ContentSha256}'.";
                return false;
            }
        }

        if (
            !string.Equals(
                this.FixtureSha256,
                other.FixtureSha256,
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            driftReason =
                $"Fixture SHA256 mismatch: expected '{this.FixtureSha256}', actual '{other.FixtureSha256}'.";
            return false;
        }

        driftReason = null;
        return true;
    }
}
