using System.Data;
using System.Globalization;
using System.Linq.Expressions;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using BrewBotApp.Infrastructure.Persistence;
using BrewBotApp.Infrastructure.Persistence.Models.Brewing;
using BrewBotApp.Infrastructure.Persistence.Models.Identity;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewMeasurementFixtureProfileDataTests
{
    private sealed record TableSchemaExpectation(
        string TableName,
        Type RowType,
        string[] PropertyNames,
        string[] ColumnNames
    );

    private static readonly TableSchemaExpectation[] tableExpectations =
    [
        new(
            "brew_measurement",
            typeof(BrewMeasurementRow),
            [
                "Id",
                "UserId",
                "BrewSessionId",
                "Kind",
                "CurrentRevisionId",
                "CreatedAt",
                "UpdatedAt",
                "ConcurrencyVersion",
            ],
            [
                "id",
                "user_id",
                "brew_session_id",
                "kind",
                "current_revision_id",
                "created_at",
                "updated_at",
                "concurrency_version",
            ]
        ),
        new(
            "measurement_revision",
            typeof(MeasurementRevisionRow),
            [
                "Id",
                "UserId",
                "MeasurementId",
                "BrewSessionId",
                "RevisionNumber",
                "OperationId",
                "RawValue",
                "RawUnit",
                "Stage",
                "StepId",
                "Method",
                "DeviceId",
                "DeviceNameSnapshot",
                "TemperatureC",
                "ObservedOn",
                "ObservedAt",
                "ObservedTimeZone",
                "TimePrecision",
                "FermentationContext",
                "InstrumentOffset",
                "InstrumentOffsetUnit",
                "CalibrationTemperatureC",
                "WortCorrectionFactor",
                "IsVoid",
                "Notes",
                "CreatedAt",
            ],
            [
                "id",
                "user_id",
                "measurement_id",
                "brew_session_id",
                "revision_number",
                "operation_id",
                "raw_value",
                "raw_unit",
                "stage",
                "step_id",
                "method",
                "device_id",
                "device_name_snapshot",
                "temperature_c",
                "observed_on",
                "observed_at",
                "observed_time_zone",
                "time_precision",
                "fermentation_context",
                "instrument_offset",
                "instrument_offset_unit",
                "calibration_temperature_c",
                "wort_correction_factor",
                "is_void",
                "notes",
                "created_at",
            ]
        ),
        new(
            "measurement_correction",
            typeof(MeasurementCorrectionRow),
            [
                "Id",
                "UserId",
                "MeasurementRevisionId",
                "BrewSessionId",
                "OriginalExtractRevisionId",
                "FormulaKey",
                "FormulaVersion",
                "CorrectedValue",
                "CorrectedUnit",
                "OriginalExtractBrix",
                "State",
                "UnavailableReason",
                "CreatedAt",
            ],
            [
                "id",
                "user_id",
                "measurement_revision_id",
                "brew_session_id",
                "original_extract_revision_id",
                "formula_key",
                "formula_version",
                "corrected_value",
                "corrected_unit",
                "original_extract_brix",
                "state",
                "unavailable_reason",
                "created_at",
            ]
        ),
        new(
            "brew_measurement_selection",
            typeof(BrewMeasurementSelectionRow),
            [
                "Id",
                "UserId",
                "BrewSessionId",
                "Role",
                "MeasurementId",
                "OperationId",
                "CreatedAt",
                "UpdatedAt",
                "ConcurrencyVersion",
            ],
            [
                "id",
                "user_id",
                "brew_session_id",
                "role",
                "measurement_id",
                "operation_id",
                "created_at",
                "updated_at",
                "concurrency_version",
            ]
        ),
    ];

    private static readonly string[] operationPropertyNames =
    [
        "Id",
        "UserId",
        "Kind",
        "IdempotencyKey",
        "RequestHash",
        "Status",
        "SourceMessageId",
        "TargetPlanId",
        "TargetSessionId",
        "CandidateRecipeVersionId",
        "CandidateMeasurementRevisionId",
        "CandidateUsageRevisionId",
        "ExpiresAt",
        "CommittedAt",
        "ConfirmedPreviewHash",
        "ConfirmedAt",
        "ConfirmationSourceMessageId",
        "ConfirmationCallbackDigest",
        "ErrorCode",
        "CreatedAt",
        "UpdatedAt",
        "ConcurrencyVersion",
    ];

    [Theory]
    [InlineData(0, "brew_measurement", 8)]
    [InlineData(1, "measurement_revision", 26)]
    [InlineData(2, "measurement_correction", 13)]
    [InlineData(3, "brew_measurement_selection", 9)]
    public void Encoders_cover_every_persisted_field_in_physical_order(
        int tableIndex,
        string expectedTable,
        int expectedFieldCount
    )
    {
        var spec = tableExpectations[tableIndex];
        Assert.Equal(expectedTable, spec.TableName);
        Assert.Equal(expectedFieldCount, spec.PropertyNames.Length);
        Assert.Equal(expectedFieldCount, spec.ColumnNames.Length);

        using var context = CreateContext();
        var entity = context.GetService<IDesignTimeModel>().Model.FindEntityType(spec.RowType)!;
        Assert.Equal("brew", entity.GetSchema());
        Assert.Equal(spec.TableName, entity.GetTableName());

        var orderedEntityProperties = entity
            .GetProperties()
            .OrderBy(property => property.GetColumnOrder())
            .ToArray();
        Assert.Equal(spec.PropertyNames, orderedEntityProperties.Select(property => property.Name));
        Assert.Equal(
            spec.ColumnNames,
            orderedEntityProperties.Select(property => property.GetColumnName())
        );

        var fullRow = CreatePopulatedRow(spec.RowType, spec.PropertyNames, seedOffset: 0);
        var fullEncoded = Encode(fullRow, tableIndex);
        Assert.Equal(EncodeExpected(fullRow, spec.PropertyNames), fullEncoded);

        // Mutate each field individually so omissions and reorderings are always detected.
        for (var i = 0; i < spec.PropertyNames.Length; i++)
        {
            var mutated = CreatePopulatedRow(spec.RowType, spec.PropertyNames, seedOffset: 0);
            var property = spec.RowType.GetProperty(spec.PropertyNames[i])!;
            var isNullable =
                Nullable.GetUnderlyingType(property.PropertyType) is not null
                || (
                    !property.PropertyType.IsValueType
                    && IsNullableReferenceProperty(entity, property.Name)
                );
            var replacement = isNullable ? null : CreateValue(property.PropertyType, 100 + i);
            property.SetValue(mutated, replacement);

            var mutatedEncoded = Encode(mutated, tableIndex);
            Assert.NotEqual(fullEncoded, mutatedEncoded);
            Assert.Equal(EncodeExpected(mutated, spec.PropertyNames), mutatedEncoded);
        }

        var ex = Assert.Throws<ArgumentNullException>(() => Encode(null!, tableIndex));
        Assert.Equal("row", ex.ParamName);
    }

    [Fact]
    public void EncodeMeasurement_encodes_actual_current_revision_id_and_null_header()
    {
        var measurements = BrewMeasurementFixtureData.CreateMeasurements();
        var withRevision = measurements[0];
        var withoutRevision = measurements[7];

        Assert.NotNull(withRevision.CurrentRevisionId);
        Assert.Null(withoutRevision.CurrentRevisionId);

        var encodedWith = BrewMeasurementFixtureEncoder.EncodeMeasurement(withRevision);
        var encodedWithout = BrewMeasurementFixtureEncoder.EncodeMeasurement(withoutRevision);
        Assert.Equal(EncodeExpected(withRevision, tableExpectations[0].PropertyNames), encodedWith);
        Assert.Equal(
            EncodeExpected(withoutRevision, tableExpectations[0].PropertyNames),
            encodedWithout
        );

        var clearedRevision = measurements[0];
        clearedRevision.CurrentRevisionId = null;
        Assert.NotEqual(
            encodedWith,
            BrewMeasurementFixtureEncoder.EncodeMeasurement(clearedRevision)
        );
    }

    [Fact]
    public void EncodeRevision_preserves_date_only_instant_utc_normalization_and_void_flag()
    {
        var revisions = BrewMeasurementFixtureData.CreateRevisions();
        var dateOnlyRevision = revisions[0];
        var instantRevision = revisions[2];
        var activeRevision = revisions[7];
        var voidRevision = revisions[8];

        Assert.Equal("Date", dateOnlyRevision.TimePrecision);
        Assert.Null(dateOnlyRevision.ObservedAt);
        Assert.Equal("Instant", instantRevision.TimePrecision);
        Assert.NotNull(instantRevision.ObservedAt);
        Assert.False(activeRevision.IsVoid);
        Assert.True(voidRevision.IsVoid);

        var revisionProps = tableExpectations[1].PropertyNames;
        Assert.Equal(
            EncodeExpected(dateOnlyRevision, revisionProps),
            BrewMeasurementFixtureEncoder.EncodeRevision(dateOnlyRevision)
        );
        Assert.Equal(
            EncodeExpected(instantRevision, revisionProps),
            BrewMeasurementFixtureEncoder.EncodeRevision(instantRevision)
        );
        Assert.Equal(
            EncodeExpected(activeRevision, revisionProps),
            BrewMeasurementFixtureEncoder.EncodeRevision(activeRevision)
        );
        Assert.Equal(
            EncodeExpected(voidRevision, revisionProps),
            BrewMeasurementFixtureEncoder.EncodeRevision(voidRevision)
        );

        var shiftedOffsetInstant = BrewMeasurementFixtureData.CreateRevisions()[2];
        shiftedOffsetInstant.ObservedAt = instantRevision.ObservedAt!.Value.ToOffset(
            TimeSpan.FromHours(3)
        );
        shiftedOffsetInstant.CreatedAt = instantRevision.CreatedAt.ToOffset(TimeSpan.FromHours(-5));
        Assert.Equal(
            BrewMeasurementFixtureEncoder.EncodeRevision(instantRevision),
            BrewMeasurementFixtureEncoder.EncodeRevision(shiftedOffsetInstant)
        );

        var flippedVoid = BrewMeasurementFixtureData.CreateRevisions()[7];
        flippedVoid.IsVoid = true;
        Assert.NotEqual(
            BrewMeasurementFixtureEncoder.EncodeRevision(activeRevision),
            BrewMeasurementFixtureEncoder.EncodeRevision(flippedVoid)
        );
    }

    [Fact]
    public void Encoders_normalize_decimal_scale_without_losing_fractional_precision()
    {
        var revisionA = BrewMeasurementFixtureData.CreateRevisions()[0];
        var revisionB = BrewMeasurementFixtureData.CreateRevisions()[0];
        revisionA.RawValue = 12.125m;
        revisionB.RawValue = 12.125000000000m;
        revisionA.TemperatureC = 20.5m;
        revisionB.TemperatureC = 20.500000m;
        revisionA.InstrumentOffset = -0.25m;
        revisionB.InstrumentOffset = -0.250000m;
        revisionA.CalibrationTemperatureC = 19.5m;
        revisionB.CalibrationTemperatureC = 19.500000m;
        revisionA.WortCorrectionFactor = 1.08m;
        revisionB.WortCorrectionFactor = 1.080000m;

        var revisionProps = tableExpectations[1].PropertyNames;
        var encodedRevisionA = BrewMeasurementFixtureEncoder.EncodeRevision(revisionA);
        var encodedRevisionB = BrewMeasurementFixtureEncoder.EncodeRevision(revisionB);
        Assert.Equal(EncodeExpected(revisionA, revisionProps), encodedRevisionA);
        Assert.Equal(encodedRevisionA, encodedRevisionB);
        Assert.Contains("6:12.125", encodedRevisionB, StringComparison.Ordinal);
        Assert.DoesNotContain("12.125000000000", encodedRevisionB, StringComparison.Ordinal);

        var zeroRevisionA = BrewMeasurementFixtureData.CreateRevisions()[10];
        var zeroRevisionB = BrewMeasurementFixtureData.CreateRevisions()[10];
        zeroRevisionA.RawValue = 0m;
        zeroRevisionB.RawValue = 0.000000000000m;
        var encodedZeroA = BrewMeasurementFixtureEncoder.EncodeRevision(zeroRevisionA);
        var encodedZeroB = BrewMeasurementFixtureEncoder.EncodeRevision(zeroRevisionB);
        Assert.Equal(EncodeExpected(zeroRevisionA, revisionProps), encodedZeroA);
        Assert.Equal(encodedZeroA, encodedZeroB);
        Assert.Contains("1:0", encodedZeroB, StringComparison.Ordinal);

        var highPrecisionRevision = BrewMeasurementFixtureData.CreateRevisions()[2];
        Assert.Equal(6.234567891234m, highPrecisionRevision.RawValue);
        Assert.Contains(
            "14:6.234567891234",
            BrewMeasurementFixtureEncoder.EncodeRevision(highPrecisionRevision),
            StringComparison.Ordinal
        );

        var correctionProps = tableExpectations[2].PropertyNames;
        var correctionA = BrewMeasurementFixtureData.CreateCorrections()[3];
        var correctionB = BrewMeasurementFixtureData.CreateCorrections()[3];
        correctionA.CorrectedValue = 12m;
        correctionB.CorrectedValue = 12.000000000000m;
        correctionA.OriginalExtractBrix = 12.375m;
        correctionB.OriginalExtractBrix = 12.375000m;
        var encodedCorrectionA = BrewMeasurementFixtureEncoder.EncodeCorrection(correctionA);
        var encodedCorrectionB = BrewMeasurementFixtureEncoder.EncodeCorrection(correctionB);
        Assert.Equal(EncodeExpected(correctionA, correctionProps), encodedCorrectionA);
        Assert.Equal(encodedCorrectionA, encodedCorrectionB);
        Assert.DoesNotContain("12.000000000000", encodedCorrectionB, StringComparison.Ordinal);
        Assert.DoesNotContain("12.375000", encodedCorrectionB, StringComparison.Ordinal);
    }

    [Fact]
    public void ComputeTableManifests_matches_fixed_digests_and_checked_in_session_detail_manifest()
    {
        var sessionDetailCheckedIn = LoadCheckedInSessionDetailManifest();
        var sessionDetailComputed = BrewSessionDetailFixtureProfileData.ComputeTableManifests();
        Assert.Equal(25, sessionDetailCheckedIn.Tables.Count);
        Assert.Equal(sessionDetailCheckedIn.Tables, sessionDetailComputed);

        var actual = BrewMeasurementFixtureProfileData.ComputeTableManifests();
        Assert.Equal(29, actual.Count);

        var actualNames = actual.Select(table => table.TableName).ToArray();
        Assert.Equal(actualNames.Order(StringComparer.Ordinal), actualNames);
        Assert.Equal(29, actualNames.Distinct(StringComparer.Ordinal).Count());

        var unchangedPredecessor = sessionDetailCheckedIn
            .Tables.Where(table => table.TableName != "domain_operation")
            .ToArray();
        Assert.Equal(24, unchangedPredecessor.Length);
        foreach (var expectedEntry in unchangedPredecessor)
        {
            Assert.Equal(
                expectedEntry,
                Assert.Single(actual, table => table.TableName == expectedEntry.TableName)
            );
        }

        var expectedMeasurementsTables = new ReadTableManifest[]
        {
            new(
                "brew_measurement",
                10,
                "666304884b026710fe4c908df68419229a673ce7c0d489ad2156a546585ac05a"
            ),
            new(
                "brew_measurement_selection",
                3,
                "1d13fed1be8782a3d73edd5abaedd0c0e4ec49aa62a5c7aa50d48ae89e17ee00"
            ),
            new(
                "domain_operation",
                22,
                "e7db69f57dcce625d50e8fc53df6b6121776663dcd52494ebdc28ae3b472376b"
            ),
            new(
                "measurement_correction",
                4,
                "861efb3ec8df378fb24cacf33d99c96fe04881b77a9349162a0cf44c0f1bf4c1"
            ),
            new(
                "measurement_revision",
                11,
                "b707ff734f4e40a78e9bd8a9bbf7fead84060913036e46dd5decc6f1e1feb589"
            ),
        };

        foreach (var expectedTable in expectedMeasurementsTables)
        {
            Assert.Equal(
                expectedTable,
                Assert.Single(actual, table => table.TableName == expectedTable.TableName)
            );
        }

        Assert.NotEqual(
            Assert.Single(
                sessionDetailCheckedIn.Tables,
                table => table.TableName == "domain_operation"
            ),
            Assert.Single(actual, table => table.TableName == "domain_operation")
        );
    }

    [Fact]
    public void Compose_ignores_input_order_and_passes_through_modified_unchanged_predecessor()
    {
        var predecessor = LoadCheckedInSessionDetailManifest().Tables;
        var operations = AllFixtureOperations();
        var measurements = BrewMeasurementFixtureData.CreateMeasurements();
        var revisions = BrewMeasurementFixtureData.CreateRevisions();
        var corrections = BrewMeasurementFixtureData.CreateCorrections();
        var selections = BrewMeasurementFixtureData.CreateSelections();

        var baseline = BrewMeasurementFixtureProfileData.ComputeTableManifests();
        Assert.Equal(29, baseline.Count);

        var reordered = BrewMeasurementFixtureProfileData.Compose(
            predecessor.Reverse().ToArray(),
            operations.Reverse(),
            measurements.Reverse(),
            revisions.Reverse(),
            corrections.Reverse(),
            selections.Reverse()
        );
        Assert.Equal(baseline, reordered);

        var customUnchanged = new ReadTableManifest("water_profile", 999, new string('a', 64));
        var customOperation = new ReadTableManifest("domain_operation", 777, new string('b', 64));
        var customizedPredecessor = predecessor
            .Select(table =>
                table.TableName switch
                {
                    "water_profile" => customUnchanged,
                    "domain_operation" => customOperation,
                    _ => table,
                }
            )
            .ToArray();

        var composedCustom = BrewMeasurementFixtureProfileData.Compose(
            customizedPredecessor,
            operations,
            measurements,
            revisions,
            corrections,
            selections
        );

        Assert.Equal(
            customUnchanged,
            Assert.Single(composedCustom, table => table.TableName == "water_profile")
        );
        Assert.Equal(
            Assert.Single(baseline, table => table.TableName == "domain_operation"),
            Assert.Single(composedCustom, table => table.TableName == "domain_operation")
        );
        Assert.NotEqual(
            customOperation,
            Assert.Single(composedCustom, table => table.TableName == "domain_operation")
        );
    }

    [Fact]
    public void Compose_surfaces_missing_extra_duplicate_empty_and_modified_rows_without_fixture_fallback()
    {
        var predecessor = LoadCheckedInSessionDetailManifest().Tables;
        var baseline = BrewMeasurementFixtureProfileData.ComputeTableManifests();
        Assert.Equal(29, baseline.Count);

        var operations = AllFixtureOperations().ToList();
        var measurements = BrewMeasurementFixtureData.CreateMeasurements().ToList();
        var revisions = BrewMeasurementFixtureData.CreateRevisions().ToList();
        var corrections = BrewMeasurementFixtureData.CreateCorrections().ToList();
        var selections = BrewMeasurementFixtureData.CreateSelections().ToList();

        // Missing row on measurements (9 instead of 10), duplicate row on selections (4 instead of 3),
        // empty corrections (0 rows), modified revision field, and modified operation.
        measurements.RemoveAt(measurements.Count - 1);
        selections.Add(BrewMeasurementFixtureData.CreateSelections()[0]);
        corrections.Clear();
        revisions[0].RawValue = 99.999m;
        operations[0].ErrorCode = "ObservedDriftError";

        var extraMeasurement = BrewMeasurementFixtureData.CreateMeasurements()[0];
        extraMeasurement.Id = Guid.Parse("00000036-0000-0000-0000-000000000099");

        var composed = BrewMeasurementFixtureProfileData.Compose(
            predecessor,
            operations,
            measurements,
            revisions,
            corrections,
            selections
        );

        Assert.Equal(29, composed.Count);
        Assert.Equal(
            Manifest("domain_operation", operations, operationPropertyNames),
            Assert.Single(composed, table => table.TableName == "domain_operation")
        );
        Assert.Equal(
            Manifest("brew_measurement", measurements, tableExpectations[0].PropertyNames),
            Assert.Single(composed, table => table.TableName == "brew_measurement")
        );
        Assert.Equal(
            Manifest("measurement_revision", revisions, tableExpectations[1].PropertyNames),
            Assert.Single(composed, table => table.TableName == "measurement_revision")
        );
        Assert.Equal(
            new ReadTableManifest(
                "measurement_correction",
                0,
                "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855"
            ),
            Assert.Single(composed, table => table.TableName == "measurement_correction")
        );
        Assert.Equal(
            Manifest("brew_measurement_selection", selections, tableExpectations[3].PropertyNames),
            Assert.Single(composed, table => table.TableName == "brew_measurement_selection")
        );

        Assert.Equal(
            new[]
            {
                "brew_measurement",
                "brew_measurement_selection",
                "domain_operation",
                "measurement_correction",
                "measurement_revision",
            },
            composed.Except(baseline).Select(table => table.TableName).Order(StringComparer.Ordinal)
        );

        var withExtra = BrewMeasurementFixtureProfileData.Compose(
            predecessor,
            AllFixtureOperations(),
            BrewMeasurementFixtureData.CreateMeasurements().Append(extraMeasurement),
            BrewMeasurementFixtureData.CreateRevisions(),
            BrewMeasurementFixtureData.CreateCorrections(),
            BrewMeasurementFixtureData.CreateSelections()
        );
        var extraManifest = Assert.Single(
            withExtra,
            table => table.TableName == "brew_measurement"
        );
        Assert.Equal(11, extraManifest.RowCount);
        Assert.NotEqual(
            Assert.Single(baseline, table => table.TableName == "brew_measurement").ContentSha256,
            extraManifest.ContentSha256
        );
    }

    [Fact]
    public void Compose_rejects_every_null_argument()
    {
        var predecessor = LoadCheckedInSessionDetailManifest().Tables;

        AssertNullParam(
            "predecessor",
            () => BrewMeasurementFixtureProfileData.Compose(null!, [], [], [], [], [])
        );
        AssertNullParam(
            "operations",
            () => BrewMeasurementFixtureProfileData.Compose(predecessor, null!, [], [], [], [])
        );
        AssertNullParam(
            "measurements",
            () => BrewMeasurementFixtureProfileData.Compose(predecessor, [], null!, [], [], [])
        );
        AssertNullParam(
            "revisions",
            () => BrewMeasurementFixtureProfileData.Compose(predecessor, [], [], null!, [], [])
        );
        AssertNullParam(
            "corrections",
            () => BrewMeasurementFixtureProfileData.Compose(predecessor, [], [], [], null!, [])
        );
        AssertNullParam(
            "selections",
            () => BrewMeasurementFixtureProfileData.Compose(predecessor, [], [], [], [], null!)
        );
    }

    [Fact]
    public void Compose_rejects_every_invalid_predecessor_shape()
    {
        var predecessor = LoadCheckedInSessionDetailManifest().Tables;
        var tooShort = predecessor.Take(24).ToArray();
        var tooLong = predecessor
            .Append(new ReadTableManifest("extra_table", 0, new string('0', 64)))
            .ToArray();
        var withoutOperation = predecessor
            .Select(table =>
                table.TableName == "domain_operation"
                    ? new ReadTableManifest("unrelated_table", 0, new string('0', 64))
                    : table
            )
            .ToArray();
        var withoutWaterProfile = predecessor
            .Where(table => table.TableName != "water_profile")
            .ToArray();
        var nullEntry = withoutWaterProfile.Append<ReadTableManifest>(null!).ToArray();
        var blankName = withoutWaterProfile
            .Append(new ReadTableManifest("   ", 0, new string('0', 64)))
            .ToArray();
        var duplicateName = withoutWaterProfile.Append(withoutWaterProfile[0]).ToArray();

        var invalidShapes = new List<IReadOnlyList<ReadTableManifest>>
        {
            tooShort,
            tooLong,
            withoutOperation,
            nullEntry,
            blankName,
            duplicateName,
        };
        foreach (var candidateTable in tableExpectations.Select(spec => spec.TableName))
        {
            invalidShapes.Add(
                withoutWaterProfile
                    .Append(new ReadTableManifest(candidateTable, 0, new string('0', 64)))
                    .ToArray()
            );
        }

        foreach (var invalid in invalidShapes)
        {
            var ex = Assert.Throws<ArgumentException>(() =>
                BrewMeasurementFixtureProfileData.Compose(invalid, [], [], [], [], [])
            );
            Assert.Equal("predecessor", ex.ParamName);
        }
    }

    [Theory]
    [InlineData(0, "brew_measurement", 8)]
    [InlineData(1, "measurement_revision", 26)]
    [InlineData(2, "measurement_correction", 13)]
    [InlineData(3, "brew_measurement_selection", 9)]
    public void Npgsql_translates_complete_untracked_scalar_select_without_opening_connection(
        int tableIndex,
        string expectedTable,
        int expectedColumnCount
    )
    {
        var spec = tableExpectations[tableIndex];
        Assert.Equal(expectedTable, spec.TableName);
        Assert.Equal(expectedColumnCount, spec.ColumnNames.Length);

        using var context = CreateContext();
        Assert.Equal(ConnectionState.Closed, context.Database.GetDbConnection().State);

        var query = Query(context, tableIndex);
        var sql = query.ToQueryString();

        Assert.Equal(ConnectionState.Closed, context.Database.GetDbConnection().State);

        var fromIndex = sql.IndexOf("FROM", StringComparison.Ordinal);
        Assert.True(fromIndex > 0);
        var selectClause = sql[..fromIndex];

        Assert.Contains("brew." + spec.TableName, sql, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(sql, @"\bSELECT\b", RegexOptions.IgnoreCase).Cast<Match>());
        Assert.DoesNotMatch(
            @"(?i)\b(?:JOIN|WHERE|LIMIT|OFFSET|ORDER\s+BY|GROUP\s+BY)\b|SELECT\s+\*",
            sql
        );

        var entity = context.GetService<IDesignTimeModel>().Model.FindEntityType(spec.RowType)!;
        var entityColumns = entity
            .GetProperties()
            .OrderBy(property => property.GetColumnOrder())
            .Select(property => property.GetColumnName())
            .ToArray();
        Assert.Equal(spec.ColumnNames, entityColumns);

        foreach (var column in spec.ColumnNames)
        {
            Assert.Matches(
                @"(?<![A-Za-z0-9_])" + Regex.Escape(column) + @"(?![A-Za-z0-9_])",
                selectClause
            );
        }

        Assert.Contains("AsNoTracking", query.Expression.ToString(), StringComparison.Ordinal);
        var select = Assert.IsAssignableFrom<MethodCallExpression>(query.Expression);
        Assert.Equal("Select", select.Method.Name);
        var lambda = Assert.IsAssignableFrom<LambdaExpression>(
            Assert.IsAssignableFrom<UnaryExpression>(select.Arguments[1]).Operand
        );
        var initialization = Assert.IsAssignableFrom<MemberInitExpression>(lambda.Body);
        Assert.Equal(spec.RowType, initialization.Type);
        Assert.Equal(
            spec.PropertyNames.Order(StringComparer.Ordinal),
            initialization
                .Bindings.Select(binding => binding.Member.Name)
                .Order(StringComparer.Ordinal)
        );
        foreach (var binding in initialization.Bindings)
        {
            var source = Assert.IsAssignableFrom<MemberExpression>(
                Assert.IsAssignableFrom<MemberAssignment>(binding).Expression
            );
            Assert.Equal(binding.Member.Name, source.Member.Name);
            Assert.Same(Assert.Single(lambda.Parameters), source.Expression);
        }

        Assert.Empty(context.ChangeTracker.Entries());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Queries_reject_null_context_with_argument_null_exception(int tableIndex)
    {
        var ex = Assert.Throws<ArgumentNullException>(() => Query(null!, tableIndex));
        Assert.Equal("context", ex.ParamName);
    }

    private static BrewBotDbContext CreateContext() =>
        new(
            new DbContextOptionsBuilder<BrewBotDbContext>()
                .UseNpgsql("Host=synthetic;Database=synthetic;Username=synthetic")
                .Options
        );

    private static IQueryable Query(BrewBotDbContext context, int tableIndex) =>
        tableIndex switch
        {
            0 => BrewMeasurementFixtureQueries.Measurements(context),
            1 => BrewMeasurementFixtureQueries.Revisions(context),
            2 => BrewMeasurementFixtureQueries.Corrections(context),
            3 => BrewMeasurementFixtureQueries.Selections(context),
            _ => throw new ArgumentOutOfRangeException(nameof(tableIndex)),
        };

    private static string Encode(object row, int tableIndex) =>
        tableIndex switch
        {
            0 => BrewMeasurementFixtureEncoder.EncodeMeasurement((BrewMeasurementRow)row),
            1 => BrewMeasurementFixtureEncoder.EncodeRevision((MeasurementRevisionRow)row),
            2 => BrewMeasurementFixtureEncoder.EncodeCorrection((MeasurementCorrectionRow)row),
            3 => BrewMeasurementFixtureEncoder.EncodeSelection((BrewMeasurementSelectionRow)row),
            _ => throw new ArgumentOutOfRangeException(nameof(tableIndex)),
        };

    private static IReadOnlyList<DomainOperationRow> AllFixtureOperations() =>
        [
            .. ReadFixtureData.CreateOperations(),
            .. BrewSessionDetailFixtureData.CreateOperations(),
            .. BrewMeasurementFixtureData.CreateOperations(),
        ];

    private static ReadDatabaseManifest LoadCheckedInSessionDetailManifest()
    {
        var candidates = new[]
        {
            Path.Combine(
                AppContext.BaseDirectory,
                "Fixtures",
                "Reads",
                "brew-session-detail-fixtures.manifest.json"
            ),
            Path.Combine(
                FindRepositoryRoot(),
                "server",
                "tests",
                "BrewBotApp.TestSupport",
                "Fixtures",
                "Reads",
                "brew-session-detail-fixtures.manifest.json"
            ),
        };
        foreach (var path in candidates)
        {
            if (File.Exists(path))
            {
                return ReadDatabaseManifest.FromJson(File.ReadAllText(path));
            }
        }

        throw new FileNotFoundException(
            "Could not find checked-in brew-session-detail-fixtures.manifest.json."
        );
    }

    private static string FindRepositoryRoot()
    {
        for (
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            directory is not null;
            directory = directory.Parent
        )
        {
            if (File.Exists(Path.Combine(directory.FullName, "server", "BrewBotApp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("Repository root is unavailable.");
    }

    private static object CreatePopulatedRow(
        Type rowType,
        IReadOnlyList<string> propertyNames,
        int seedOffset
    )
    {
        var row = Activator.CreateInstance(rowType)!;
        for (var i = 0; i < propertyNames.Count; i++)
        {
            var property = rowType.GetProperty(propertyNames[i])!;
            var valueType =
                Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            property.SetValue(row, CreateValue(valueType, seedOffset + i + 1));
        }

        return row;
    }

    private static object CreateValue(Type type, int number)
    {
        if (type == typeof(byte[]))
        {
            return new byte[] { 0x00, 0xfe, (byte)number };
        }

        if (type == typeof(DateOnly))
        {
            return new DateOnly(2026, 10, 1 + (number % 28));
        }

        if (type == typeof(DateTimeOffset))
        {
            return new DateTimeOffset(
                2026,
                10,
                1 + (number % 28),
                number % 24,
                number % 60,
                6,
                TimeSpan.FromHours(3)
            );
        }

        if (type == typeof(Guid))
        {
            return new Guid(number, 0, 0, new byte[8]);
        }

        if (type == typeof(string))
        {
            return $"замер-{number}:\n\u001e🍺";
        }

        if (type == typeof(decimal))
        {
            return number + 0.125000m;
        }

        if (type == typeof(bool))
        {
            return number % 2 == 1;
        }

        return Convert.ChangeType(number, type, CultureInfo.InvariantCulture);
    }

    private static bool IsNullableReferenceProperty(
        IReadOnlyEntityType entity,
        string propertyName
    ) => entity.FindProperty(propertyName)!.IsNullable;

    private static string EncodeExpected(object row, IEnumerable<string> propertyNames) =>
        string.Join(
            '\u001e',
            propertyNames.Select(name => Frame(row.GetType().GetProperty(name)!.GetValue(row)))
        );

    private static string Frame(object? value)
    {
        if (value is null)
        {
            return "-1:";
        }

        var text = value switch
        {
            byte[] bytes => Convert.ToHexString(bytes).ToLowerInvariant(),
            DateTimeOffset time => time.ToUniversalTime()
                .ToString("O", CultureInfo.InvariantCulture),
            DateOnly date => date.ToString("O", CultureInfo.InvariantCulture),
            decimal number => number.ToString("G29", CultureInfo.InvariantCulture),
            bool flag => flag ? "1" : "0",
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
        };
        return string.Create(CultureInfo.InvariantCulture, $"{text.Length}:{text}");
    }

    private static ReadTableManifest Manifest(
        string tableName,
        IEnumerable<object> rows,
        IEnumerable<string> propertyNames
    )
    {
        var encoded = rows.Select(row => EncodeExpected(row, propertyNames))
            .Order(StringComparer.Ordinal)
            .ToArray();
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', encoded)));
        return new ReadTableManifest(
            tableName,
            encoded.LongLength,
            Convert.ToHexString(hash).ToLowerInvariant()
        );
    }

    private static void AssertNullParam(string expectedParamName, Action action)
    {
        var ex = Assert.Throws<ArgumentNullException>(action);
        Assert.Equal(expectedParamName, ex.ParamName);
    }
}
