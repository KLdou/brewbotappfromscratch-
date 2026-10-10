using System.Security.Cryptography;
using System.Text.Json;
using BrewBotApp.TestSupport.Postgres;
using Microsoft.EntityFrameworkCore.Metadata;
using Npgsql;

namespace BrewBotApp.TestSupport.Schema;

public sealed record SchemaVerificationResult(
    string ReferenceSchema,
    string ServerVersion,
    string Database,
    string RuntimeUser,
    string ProviderVersion,
    string? MigrationId,
    string ReferenceStructuralSha256,
    string LiveStructuralSha256,
    string EfExpectedStructuralSha256,
    string EfActualStructuralSha256,
    IReadOnlyList<string> EfDifferences,
    int TableCount,
    int ColumnCount,
    int ForeignKeyCount,
    int UniqueConstraintCount,
    int IndexCount,
    int CheckConstraintCount,
    IReadOnlyList<string> Differences
)
{
    public bool IsMatch => Differences.Count == 0 && EfDifferences.Count == 0;
}

public static class SchemaCatalogVerifier
{
    public static async Task<SchemaVerificationResult> VerifyAsync(
        NpgsqlDataSource adminDataSource,
        string leaseId,
        string catalogPath,
        string manifestPath,
        IModel model,
        string liveSchema = "brew",
        string? migrationId = null,
        string? expectedServerIdentity = null,
        string? evidenceDirectory = null,
        CancellationToken cancellationToken = default
    )
    {
        var referenceSchema = ReferenceSchemaBuilder.SchemaNameFor(leaseId);
        PostgresCatalogSnapshot reference;
        string serverIdentity;
        await using (
            var identityConnection = await adminDataSource.OpenConnectionAsync(cancellationToken)
        )
        {
            serverIdentity = await OwnedDatabaseLease.GetServerIdentityAsync(
                identityConnection,
                cancellationToken
            );
        }

        if (
            expectedServerIdentity is not null
            && !string.Equals(serverIdentity, expectedServerIdentity, StringComparison.Ordinal)
        )
        {
            throw new InvalidOperationException(
                "The schema verifier data source does not match the owned lease server identity."
            );
        }

        await using (
            var maintenanceGate = await OwnedDatabaseMaintenanceGate.AcquireAsync(
                serverIdentity,
                cancellationToken
            )
        )
        {
            var maintenanceTimer = System.Diagnostics.Stopwatch.StartNew();
            Exception? batchFailure = null;
            try
            {
                await ReferenceSchemaBuilder.CreateAsync(
                    adminDataSource,
                    leaseId,
                    catalogPath,
                    cancellationToken
                );
                reference = await PostgresCatalogExporter.ExportAsync(
                    adminDataSource,
                    referenceSchema,
                    cancellationToken
                );
            }
            catch (Exception exception)
            {
                batchFailure = exception;
                throw;
            }
            finally
            {
                try
                {
                    // The reference objects live only in this exact lease-owned schema.
                    await ReferenceSchemaBuilder.DropAsync(
                        adminDataSource,
                        leaseId,
                        catalogPath,
                        CancellationToken.None
                    );
                }
                catch (Exception exception)
                {
                    OwnedDatabaseDiagnostics.Record(
                        "schema_reference_maintenance",
                        "reference_schema_batch",
                        "failed",
                        maintenanceTimer.Elapsed,
                        exception
                    );
                    throw;
                }
                OwnedDatabaseDiagnostics.Record(
                    "schema_reference_maintenance",
                    "reference_schema_batch",
                    batchFailure is null ? "succeeded" : "failed",
                    maintenanceTimer.Elapsed,
                    batchFailure
                );
            }
        }

        // Export the migrated schema only after the source reference has been removed.
        var live = await PostgresCatalogExporter.ExportAsync(
            adminDataSource,
            liveSchema,
            cancellationToken
        );
        var ef = EfSourceSchemaContract.Compare(catalogPath, manifestPath, model);
        var efExpectedHash = Convert
            .ToHexString(
                SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(ef.Expected.RootElement))
            )
            .ToLowerInvariant();
        var efActualHash = Convert
            .ToHexString(
                SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(ef.Actual.RootElement))
            )
            .ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(evidenceDirectory))
        {
            Directory.CreateDirectory(evidenceDirectory);
            await File.WriteAllTextAsync(
                Path.Combine(evidenceDirectory, "expected-postgresql-schema.json"),
                reference.Structure.RootElement.GetRawText(),
                cancellationToken
            );
            await File.WriteAllTextAsync(
                Path.Combine(evidenceDirectory, "live-postgresql-schema.json"),
                live.Structure.RootElement.GetRawText(),
                cancellationToken
            );
            await File.WriteAllTextAsync(
                Path.Combine(evidenceDirectory, "expected-ef-model.json"),
                ef.Expected.RootElement.GetRawText(),
                cancellationToken
            );
            await File.WriteAllTextAsync(
                Path.Combine(evidenceDirectory, "actual-ef-model.json"),
                ef.Actual.RootElement.GetRawText(),
                cancellationToken
            );
            await File.WriteAllTextAsync(
                Path.Combine(evidenceDirectory, "ef-model-comparison.json"),
                JsonSerializer.Serialize(
                    new
                    {
                        ExpectedStructuralSha256 = efExpectedHash,
                        ActualStructuralSha256 = efActualHash,
                        Differences = ef.Differences,
                    },
                    new JsonSerializerOptions { WriteIndented = true }
                ),
                cancellationToken
            );
        }
        var differences = SchemaJsonComparer
            .Compare(reference.Structure.RootElement, live.Structure.RootElement)
            .ToList();
        var tables = live.Structure.RootElement.GetProperty("tables").EnumerateArray().ToArray();
        var columns = tables.Sum(table => table.GetProperty("columns").GetArrayLength());
        var constraints = tables
            .SelectMany(table => table.GetProperty("constraints").EnumerateArray())
            .ToArray();
        var result = new SchemaVerificationResult(
            referenceSchema,
            live.ServerVersion,
            live.Database,
            live.User,
            typeof(NpgsqlConnection).Assembly.GetName().Version?.ToString() ?? "unknown",
            migrationId,
            reference.StructuralSha256,
            live.StructuralSha256,
            efExpectedHash,
            efActualHash,
            ef.Differences,
            tables.Length,
            columns,
            constraints.Count(constraint => constraint.GetProperty("type").GetString() == "f"),
            constraints.Count(constraint => constraint.GetProperty("type").GetString() == "u"),
            tables.Sum(table => table.GetProperty("indexes").GetArrayLength()),
            constraints.Count(constraint => constraint.GetProperty("type").GetString() == "c"),
            differences
        );
        if (!string.IsNullOrWhiteSpace(evidenceDirectory))
        {
            await File.WriteAllTextAsync(
                Path.Combine(evidenceDirectory, "schema-comparison.json"),
                JsonSerializer.Serialize(
                    new
                    {
                        result.ServerVersion,
                        result.ProviderVersion,
                        result.MigrationId,
                        result.ReferenceStructuralSha256,
                        result.LiveStructuralSha256,
                        result.EfExpectedStructuralSha256,
                        result.EfActualStructuralSha256,
                        result.EfDifferences,
                        result.TableCount,
                        result.ColumnCount,
                        result.ForeignKeyCount,
                        result.UniqueConstraintCount,
                        result.IndexCount,
                        result.CheckConstraintCount,
                        result.Differences,
                    },
                    new JsonSerializerOptions { WriteIndented = true }
                ),
                cancellationToken
            );
        }
        if (ef.Differences.Count != 0 || !result.IsMatch)
        {
            throw new SchemaDriftException(result);
        }
        return result;
    }

    private static void Compare(
        JsonElement expected,
        JsonElement actual,
        string path,
        List<string> differences
    )
    {
        if (expected.ValueKind != actual.ValueKind)
        {
            differences.Add($"{path}: expected {expected.ValueKind}, actual {actual.ValueKind}");
            return;
        }
        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var expectedProperties = expected
                    .EnumerateObject()
                    .ToDictionary(
                        property => property.Name,
                        property => property.Value,
                        StringComparer.Ordinal
                    );
                var actualProperties = actual
                    .EnumerateObject()
                    .ToDictionary(
                        property => property.Name,
                        property => property.Value,
                        StringComparer.Ordinal
                    );
                foreach (
                    var name in expectedProperties
                        .Keys.Union(actualProperties.Keys, StringComparer.Ordinal)
                        .Order(StringComparer.Ordinal)
                )
                {
                    if (!expectedProperties.TryGetValue(name, out var expectedValue))
                    {
                        differences.Add($"{path}.{name}: unexpected live metadata");
                    }
                    else if (!actualProperties.TryGetValue(name, out var actualValue))
                    {
                        differences.Add($"{path}.{name}: missing live metadata");
                    }
                    else
                    {
                        Compare(expectedValue, actualValue, $"{path}.{name}", differences);
                    }
                }
                break;
            }
            case JsonValueKind.Array:
            {
                var expectedItems = expected.EnumerateArray().ToArray();
                var actualItems = actual.EnumerateArray().ToArray();
                if (expectedItems.Length != actualItems.Length)
                {
                    differences.Add(
                        $"{path}.length: expected {expectedItems.Length}, actual {actualItems.Length}"
                    );
                }

                for (var i = 0; i < Math.Min(expectedItems.Length, actualItems.Length); i++)
                {
                    Compare(expectedItems[i], actualItems[i], $"{path}[{i}]", differences);
                }

                break;
            }
            case JsonValueKind.String:
                if (
                    !string.Equals(
                        expected.GetString(),
                        actual.GetString(),
                        StringComparison.Ordinal
                    )
                )
                {
                    differences.Add(
                        $"{path}: expected '{expected.GetString()}', actual '{actual.GetString()}'"
                    );
                }

                break;
            case JsonValueKind.Number:
                if (expected.GetRawText() != actual.GetRawText())
                {
                    differences.Add(
                        $"{path}: expected {expected.GetRawText()}, actual {actual.GetRawText()}"
                    );
                }

                break;
            case JsonValueKind.True:
            case JsonValueKind.False:
                if (expected.GetBoolean() != actual.GetBoolean())
                {
                    differences.Add(
                        $"{path}: expected {expected.GetBoolean()}, actual {actual.GetBoolean()}"
                    );
                }

                break;
            case JsonValueKind.Null:
                break;
            default:
                differences.Add($"{path}: unsupported JSON metadata kind {expected.ValueKind}");
                break;
        }
    }
}

public sealed class SchemaDriftException(SchemaVerificationResult result)
    : InvalidOperationException(
        "The live PostgreSQL schema differs from the independently generated source schema: "
            + string.Join(
                "; ",
                result
                    .Differences.Concat(
                        result.EfDifferences.Select(difference => "EF " + difference)
                    )
                    .Take(30)
            )
    )
{
    public SchemaVerificationResult Result { get; } = result;
}
