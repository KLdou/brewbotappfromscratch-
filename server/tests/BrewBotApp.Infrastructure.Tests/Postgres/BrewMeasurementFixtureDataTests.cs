using System.Security.Cryptography;
using System.Text;
using BrewBotApp.TestSupport.Fixtures.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class BrewMeasurementFixtureDataTests
{
    private static readonly DateTimeOffset recordingBase = new(
        2026,
        10,
        16,
        9,
        0,
        0,
        TimeSpan.Zero
    );

    private static readonly DateOnly d13 = new(2026, 10, 13);
    private static readonly DateOnly d14 = new(2026, 10, 14);
    private static readonly DateOnly d15 = new(2026, 10, 15);

    [Fact]
    public void Factories_supply_exact_owned_rows_in_ascending_id_order()
    {
        var measurements = BrewMeasurementFixtureData.CreateMeasurements();
        var revisions = BrewMeasurementFixtureData.CreateRevisions();
        var corrections = BrewMeasurementFixtureData.CreateCorrections();
        var selections = BrewMeasurementFixtureData.CreateSelections();
        var operations = BrewMeasurementFixtureData.CreateOperations();

        AssertIds("36", 10, measurements.Select(x => (x.Id, x.UserId)));
        AssertIds("37", 11, revisions.Select(x => (x.Id, x.UserId)));
        AssertIds("38", 4, corrections.Select(x => (x.Id, x.UserId)));
        AssertIds("39", 3, selections.Select(x => (x.Id, x.UserId)));
        AssertIds("3a", 14, operations.Select(x => (x.Id, x.UserId)));
    }

    [Fact]
    public void Measurement_headers_link_exact_sessions_kinds_current_pointers_and_timestamps()
    {
        var measurements = BrewMeasurementFixtureData.CreateMeasurements();
        var revisions = BrewMeasurementFixtureData.CreateRevisions();

        Assert.Equal(
            new[]
            {
                (BrewPlanFixtureIds.Session2, "Density", (Guid?)Id("37", 2), Time(1), Time(2)),
                (BrewPlanFixtureIds.Session2, "Density", (Guid?)Id("37", 3), Time(3), Time(3)),
                (BrewPlanFixtureIds.Session2, "Density", (Guid?)Id("37", 4), Time(4), Time(4)),
                (BrewPlanFixtureIds.Session2, "Density", (Guid?)Id("37", 5), Time(5), Time(5)),
                (BrewPlanFixtureIds.Session2, "Volume", (Guid?)Id("37", 6), Time(6), Time(6)),
                (BrewPlanFixtureIds.Session2, "PH", (Guid?)Id("37", 7), Time(7), Time(7)),
                (BrewPlanFixtureIds.Session2, "Density", (Guid?)Id("37", 9), Time(8), Time(9)),
                (BrewPlanFixtureIds.Session2, "Other", (Guid?)null, recordingBase, recordingBase),
                (BrewPlanFixtureIds.Session4, "Density", (Guid?)Id("37", 10), Time(10), Time(10)),
                (
                    BrewPlanFixtureIds.Session5,
                    "Temperature",
                    (Guid?)Id("37", 11),
                    Time(11),
                    Time(11)
                ),
            },
            measurements.Select(m =>
                (m.BrewSessionId, m.Kind, m.CurrentRevisionId, m.CreatedAt, m.UpdatedAt)
            )
        );
        Assert.All(measurements, m => Assert.Equal(1L, m.ConcurrencyVersion));
        Assert.DoesNotContain(measurements, m => m.BrewSessionId == BrewPlanFixtureIds.Session1);
        Assert.DoesNotContain(revisions, r => r.MeasurementId == Id("36", 8));
        Assert.DoesNotContain(revisions, r => r.BrewSessionId == BrewPlanFixtureIds.Session1);
    }

    [Fact]
    public void Revisions_preserve_history_void_status_precision_raw_values_and_audit_timestamps()
    {
        var revisions = BrewMeasurementFixtureData.CreateRevisions();
        var headersById = BrewMeasurementFixtureData.CreateMeasurements().ToDictionary(m => m.Id);

        Assert.Equal(
            new[]
            {
                (
                    Id("36", 1),
                    1,
                    12.125m,
                    "Brix",
                    "PostBoil",
                    "Refractometer",
                    d13,
                    (DateTimeOffset?)null,
                    "Date",
                    "BeforeAlcohol",
                    false
                ),
                (
                    Id("36", 1),
                    2,
                    12.375m,
                    "Brix",
                    "IntoFermenter",
                    "Refractometer",
                    d13,
                    (DateTimeOffset?)null,
                    "Date",
                    "BeforeAlcohol",
                    false
                ),
                (
                    Id("36", 2),
                    1,
                    6.234567891234m,
                    "Brix",
                    "Fermentation",
                    "Refractometer",
                    d14,
                    (DateTimeOffset?)Utc(2026, 10, 14, 5, 15),
                    "Instant",
                    "AlcoholPresent",
                    false
                ),
                (
                    Id("36", 3),
                    1,
                    1.011m,
                    "SG",
                    "Fermentation",
                    "Hydrometer",
                    d15,
                    (DateTimeOffset?)null,
                    "Date",
                    "AlcoholPresent",
                    false
                ),
                (
                    Id("36", 4),
                    1,
                    1.013m,
                    "SG",
                    "Fermentation",
                    "Hydrometer",
                    d14,
                    (DateTimeOffset?)Utc(2026, 10, 14, 5, 15),
                    "Instant",
                    "AlcoholPresent",
                    false
                ),
                (
                    Id("36", 5),
                    1,
                    21450.125m,
                    "ml",
                    "PreBoil",
                    "Volumetric",
                    d13,
                    (DateTimeOffset?)Utc(2026, 10, 13, 10, 0),
                    "Instant",
                    "BeforeAlcohol",
                    false
                ),
                (
                    Id("36", 6),
                    1,
                    5.31m,
                    "pH",
                    "Mash",
                    "PhMeter",
                    d13,
                    (DateTimeOffset?)null,
                    "Date",
                    "BeforeAlcohol",
                    false
                ),
                (
                    Id("36", 7),
                    1,
                    1.019m,
                    "SG",
                    "Fermentation",
                    "Hydrometer",
                    d14,
                    (DateTimeOffset?)null,
                    "Date",
                    "AlcoholPresent",
                    false
                ),
                (
                    Id("36", 7),
                    2,
                    1.019m,
                    "SG",
                    "Fermentation",
                    "Hydrometer",
                    d14,
                    (DateTimeOffset?)null,
                    "Date",
                    "AlcoholPresent",
                    true
                ),
                (
                    Id("36", 9),
                    1,
                    1.050m,
                    "SG",
                    "PostBoil",
                    "Hydrometer",
                    d13,
                    (DateTimeOffset?)Utc(2026, 10, 13, 9, 45),
                    "Instant",
                    "BeforeAlcohol",
                    false
                ),
                (
                    Id("36", 10),
                    1,
                    0m,
                    "C",
                    "Unknown",
                    "Thermometer",
                    d13,
                    (DateTimeOffset?)Utc(2026, 10, 13, 9, 20),
                    "Instant",
                    "Unknown",
                    false
                ),
            },
            revisions.Select(r =>
                (
                    r.MeasurementId,
                    r.RevisionNumber,
                    r.RawValue,
                    r.RawUnit,
                    r.Stage,
                    r.Method,
                    r.ObservedOn,
                    r.ObservedAt,
                    r.TimePrecision,
                    r.FermentationContext,
                    r.IsVoid
                )
            )
        );

        Assert.Equal(revisions[2].ObservedAt, revisions[4].ObservedAt);
        Assert.Equal(revisions[2].ObservedOn, revisions[4].ObservedOn);
        Assert.Equal(0m, revisions[10].RawValue);
        Assert.Equal(Guid.Parse("0000002e-0000-0000-0000-000000000003"), revisions[10].StepId);
        Assert.All(revisions.Take(10), r => Assert.Null(r.StepId));

        for (var i = 0; i < revisions.Count; i++)
        {
            var revision = revisions[i];
            var header = headersById[revision.MeasurementId];
            var number = i + 1;

            Assert.Equal(header.UserId, revision.UserId);
            Assert.Equal(header.BrewSessionId, revision.BrewSessionId);
            Assert.Equal(Id("3a", number), revision.OperationId);
            Assert.Equal("Europe/Minsk", revision.ObservedTimeZone);
            Assert.Equal(Time(number), revision.CreatedAt);
            if (revision.ObservedAt is { } observedAt)
            {
                Assert.Equal(TimeSpan.Zero, observedAt.Offset);
            }
        }

        Assert.Equal("Corrected original reading", revisions[1].Notes);
        Assert.Equal("Duplicate reading voided", revisions[8].Notes);
        for (var i = 0; i < revisions.Count; i++)
        {
            if (i is not (1 or 8))
            {
                Assert.Null(revisions[i].Notes);
            }
        }
    }

    [Fact]
    public void Revisions_preserve_historical_and_archived_device_snapshots_independently_of_live_devices()
    {
        var revisions = BrewMeasurementFixtureData.CreateRevisions();
        Assert.Equal(11, revisions.Count);
        var liveDevices = EquipmentReadFixtureData
            .CreateMeasurementDevices()
            .ToDictionary(d => d.Id);
        var liveRefractometer = liveDevices[ReadFixtureIds.OwnerAEquipmentDeviceRefractometer];

        Assert.All(
            revisions.Take(3),
            r =>
            {
                Assert.Equal(ReadFixtureIds.OwnerAEquipmentDeviceRefractometer, r.DeviceId);
                Assert.Equal("Fixture Refractometer at Use", r.DeviceNameSnapshot);
                Assert.Equal(20.5m, r.TemperatureC);
                Assert.Equal(-0.25m, r.InstrumentOffset);
                Assert.Equal("Brix", r.InstrumentOffsetUnit);
                Assert.Equal(19.5m, r.CalibrationTemperatureC);
                Assert.Equal(1.08m, r.WortCorrectionFactor);
                Assert.NotEqual(liveRefractometer.RawOffset, r.InstrumentOffset);
                Assert.NotEqual(
                    liveRefractometer.CalibrationTemperatureC,
                    r.CalibrationTemperatureC
                );
                Assert.NotEqual(liveRefractometer.WortCorrectionFactor, r.WortCorrectionFactor);
            }
        );

        var archivedReading = revisions[3];
        Assert.Equal(ReadFixtureIds.OwnerAEquipmentDeviceArchived, archivedReading.DeviceId);
        Assert.Equal("Fixture Archived Hydrometer at Use", archivedReading.DeviceNameSnapshot);
        Assert.Null(archivedReading.TemperatureC);
        Assert.Null(archivedReading.InstrumentOffset);
        Assert.Null(archivedReading.InstrumentOffsetUnit);
        Assert.Null(archivedReading.CalibrationTemperatureC);
        Assert.Null(archivedReading.WortCorrectionFactor);

        Assert.All(
            revisions.Skip(4),
            r =>
            {
                Assert.Null(r.DeviceId);
                Assert.Null(r.DeviceNameSnapshot);
                Assert.Null(r.TemperatureC);
                Assert.Null(r.InstrumentOffset);
                Assert.Null(r.InstrumentOffsetUnit);
                Assert.Null(r.CalibrationTemperatureC);
                Assert.Null(r.WortCorrectionFactor);
            }
        );
    }

    [Fact]
    public void Corrections_preserve_superseded_and_tied_results_with_source_inputs_and_unavailable_state()
    {
        var corrections = BrewMeasurementFixtureData.CreateCorrections();
        var revisionsById = BrewMeasurementFixtureData.CreateRevisions().ToDictionary(r => r.Id);

        Assert.Equal(
            new[]
            {
                (
                    Id("37", 3),
                    "fixture-fermentation-gravity",
                    "1",
                    "Calculated",
                    (decimal?)1.012345678912m,
                    (string?)"SG",
                    (Guid?)Id("37", 2),
                    (decimal?)12.375m,
                    (string?)null,
                    Time(25)
                ),
                (
                    Id("37", 3),
                    "fixture-fermentation-gravity",
                    "2",
                    "Calculated",
                    (decimal?)1.013m,
                    (string?)"SG",
                    (Guid?)Id("37", 2),
                    (decimal?)12.375m,
                    (string?)null,
                    Time(25)
                ),
                (
                    Id("37", 3),
                    "fixture-temperature",
                    "1",
                    "Unavailable",
                    (decimal?)null,
                    (string?)null,
                    (Guid?)null,
                    (decimal?)null,
                    (string?)"MissingReferenceTemperature",
                    Time(26)
                ),
                (
                    Id("37", 1),
                    "fixture-instrument",
                    "1",
                    "Calculated",
                    (decimal?)12m,
                    (string?)"Brix",
                    (Guid?)null,
                    (decimal?)null,
                    (string?)null,
                    Time(1)
                ),
            },
            corrections.Select(c =>
                (
                    c.MeasurementRevisionId,
                    c.FormulaKey,
                    c.FormulaVersion,
                    c.State,
                    c.CorrectedValue,
                    c.CorrectedUnit,
                    c.OriginalExtractRevisionId,
                    c.OriginalExtractBrix,
                    c.UnavailableReason,
                    c.CreatedAt
                )
            )
        );

        Assert.Equal(corrections[0].CreatedAt, corrections[1].CreatedAt);
        var m1 = Assert.Single(
            BrewMeasurementFixtureData.CreateMeasurements(),
            m => m.Id == Id("36", 1)
        );
        Assert.NotEqual(m1.CurrentRevisionId, corrections[3].MeasurementRevisionId);
        Assert.Equal(Id("37", 1), corrections[3].MeasurementRevisionId);
        Assert.All(
            corrections,
            c =>
            {
                var raw = revisionsById[c.MeasurementRevisionId];
                Assert.Equal(BrewPlanFixtureIds.Session2, c.BrewSessionId);
                Assert.Equal(raw.UserId, c.UserId);
                Assert.Equal(raw.BrewSessionId, c.BrewSessionId);
                if (c.OriginalExtractRevisionId is { } sourceRevisionId)
                {
                    var source = revisionsById[sourceRevisionId];
                    Assert.Equal(c.UserId, source.UserId);
                    Assert.Equal(c.BrewSessionId, source.BrewSessionId);
                }
            }
        );
    }

    [Fact]
    public void Selections_bind_exact_roles_and_leave_other_roles_and_sessions_unselected()
    {
        var selections = BrewMeasurementFixtureData.CreateSelections();

        Assert.Equal(
            new[]
            {
                (
                    BrewPlanFixtureIds.Session2,
                    Id("36", 1),
                    "OG",
                    Id("3a", 12),
                    Time(12),
                    Time(12),
                    1L
                ),
                (
                    BrewPlanFixtureIds.Session2,
                    Id("36", 2),
                    "FG",
                    Id("3a", 13),
                    Time(13),
                    Time(13),
                    1L
                ),
                (
                    BrewPlanFixtureIds.Session2,
                    Id("36", 5),
                    "PreBoilVolume",
                    Id("3a", 14),
                    Time(14),
                    Time(14),
                    1L
                ),
            },
            selections.Select(s =>
                (
                    s.BrewSessionId,
                    s.MeasurementId,
                    s.Role,
                    s.OperationId,
                    s.CreatedAt,
                    s.UpdatedAt,
                    s.ConcurrencyVersion
                )
            )
        );

        var measurements = BrewMeasurementFixtureData.CreateMeasurements();
        var selectedIds = selections.Select(s => s.MeasurementId).ToHashSet();
        Assert.Contains(
            measurements,
            m =>
                m.BrewSessionId == BrewPlanFixtureIds.Session2
                && m.Kind == "Density"
                && m.Id == Id("36", 3)
                && !selectedIds.Contains(m.Id)
        );
        Assert.Contains(
            measurements,
            m =>
                m.BrewSessionId == BrewPlanFixtureIds.Session2
                && m.Kind == "Density"
                && m.Id == Id("36", 4)
                && !selectedIds.Contains(m.Id)
        );
        Assert.Contains(
            measurements,
            m =>
                m.BrewSessionId == BrewPlanFixtureIds.Session2
                && m.Kind == "Density"
                && m.Id == Id("36", 7)
                && !selectedIds.Contains(m.Id)
        );
        Assert.DoesNotContain(
            selections,
            s => s.Role is "PostBoilVolume" or "IntoFermenterVolume" or "PackagedVolume"
        );
        Assert.All(selections, s => Assert.Equal(BrewPlanFixtureIds.Session2, s.BrewSessionId));
    }

    [Fact]
    public void Operations_match_every_revision_and_selection_with_exact_keys_hashes_and_context()
    {
        var operations = BrewMeasurementFixtureData.CreateOperations();
        var revisions = BrewMeasurementFixtureData.CreateRevisions();
        var selections = BrewMeasurementFixtureData.CreateSelections();

        Assert.Equal(14, operations.Count);
        Assert.Equal(11, revisions.Count);
        Assert.Equal(3, selections.Count);

        for (var i = 0; i < operations.Count; i++)
        {
            var operation = operations[i];
            var number = i + 1;
            var key = $"fixture-brew-measurement:{number}";
            var hash = Convert
                .ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)))
                .ToLowerInvariant();
            var expectedKind = number switch
            {
                2 => "FixtureCorrectMeasurement",
                9 => "FixtureVoidMeasurement",
                >= 12 => "FixtureSelectMeasurement",
                _ => "FixtureRecordMeasurement",
            };
            var (expectedSession, expectedPlan) = number switch
            {
                10 => (BrewPlanFixtureIds.Session4, BrewPlanFixtureIds.Plan6),
                11 => (BrewPlanFixtureIds.Session5, BrewPlanFixtureIds.Plan7),
                _ => (BrewPlanFixtureIds.Session2, BrewPlanFixtureIds.Plan4),
            };
            var expectedTimestamp = Time(number);

            Assert.Equal(
                (expectedKind, key, hash, "Committed", expectedPlan, expectedSession),
                (
                    operation.Kind,
                    operation.IdempotencyKey,
                    operation.RequestHash,
                    operation.Status,
                    operation.TargetPlanId,
                    operation.TargetSessionId
                )
            );
            Assert.Equal(
                (expectedTimestamp, expectedTimestamp, expectedTimestamp, 1L),
                (
                    operation.CreatedAt,
                    operation.UpdatedAt,
                    operation.CommittedAt,
                    operation.ConcurrencyVersion
                )
            );
            Assert.Null(operation.SourceMessageId);
            Assert.Null(operation.CandidateRecipeVersionId);
            Assert.Null(operation.CandidateMeasurementRevisionId);
            Assert.Null(operation.CandidateUsageRevisionId);
            Assert.Null(operation.ExpiresAt);
            Assert.Null(operation.ConfirmedPreviewHash);
            Assert.Null(operation.ConfirmedAt);
            Assert.Null(operation.ConfirmationSourceMessageId);
            Assert.Null(operation.ConfirmationCallbackDigest);
            Assert.Null(operation.ErrorCode);

            if (i < 11)
            {
                Assert.Equal(operation.Id, revisions[i].OperationId);
                Assert.Equal(operation.TargetSessionId, revisions[i].BrewSessionId);
            }
            else
            {
                var selection = selections[i - 11];
                Assert.Equal(operation.Id, selection.OperationId);
                Assert.Equal(operation.TargetSessionId, selection.BrewSessionId);
            }
        }
    }

    [Fact]
    public void Factories_return_fresh_detached_instances()
    {
        AssertFresh(BrewMeasurementFixtureData.CreateMeasurements);
        AssertFresh(BrewMeasurementFixtureData.CreateRevisions);
        AssertFresh(BrewMeasurementFixtureData.CreateCorrections);
        AssertFresh(BrewMeasurementFixtureData.CreateSelections);
        AssertFresh(BrewMeasurementFixtureData.CreateOperations);
    }

    private static void AssertFresh<TRow>(Func<IReadOnlyList<TRow>> factory)
        where TRow : class
    {
        var first = factory();
        var second = factory();
        Assert.NotEmpty(first);
        Assert.Equal(first.Count, second.Count);
        Assert.NotSame(first, second);
        for (var i = 0; i < first.Count; i++)
        {
            Assert.NotSame(first[i], second[i]);
        }
    }

    private static void AssertIds(
        string prefix,
        int count,
        IEnumerable<(Guid Id, Guid UserId)> rows
    )
    {
        Assert.Equal(
            Enumerable.Range(1, count).Select(n => (Id(prefix, n), ReadFixtureIds.OwnerA)),
            rows
        );
    }

    private static Guid Id(string prefix, int number) =>
        Guid.Parse($"000000{prefix}-0000-0000-0000-{number:000000000000}");

    private static DateTimeOffset Time(int minutes) => recordingBase.AddMinutes(minutes);

    private static DateTimeOffset Utc(int year, int month, int day, int hour, int minute) =>
        new(year, month, day, hour, minute, 0, TimeSpan.Zero);
}
