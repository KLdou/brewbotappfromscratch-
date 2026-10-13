using System.Text.Json;
using System.Text.RegularExpressions;
using BrewBotApp.TestSupport.Fixtures.Reads;
using BrewBotApp.TestSupport.Postgres.Reads;
using Xunit;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class EquipmentReadFixtureTests
{
    private static readonly DateTimeOffset baseTime = new(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);

    private static string ResolveCatalogPath()
    {
        var catalogPath = Path.GetFullPath(
            Path.Combine(
                AppContext.BaseDirectory,
                "../../../../../../docs/architecture/schema/catalog.json"
            )
        );
        if (!File.Exists(catalogPath))
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (
                dir != null
                && !File.Exists(
                    Path.Combine(dir.FullName, "docs", "architecture", "schema", "catalog.json")
                )
            )
            {
                dir = dir.Parent;
            }
            if (dir != null)
            {
                catalogPath = Path.Combine(
                    dir.FullName,
                    "docs",
                    "architecture",
                    "schema",
                    "catalog.json"
                );
            }
        }

        Assert.True(File.Exists(catalogPath), $"Catalog file should exist at {catalogPath}");
        return catalogPath;
    }

    [Fact]
    public void Equipment_fixture_contains_exactly_twelve_equipment_rows()
    {
        var equipment = EquipmentReadFixtureData.CreateEquipment();
        Assert.Equal(12, equipment.Count);

        var ids = equipment.Select(e => e.Id).ToHashSet();
        Assert.Equal(12, ids.Count);

        for (var i = 1; i <= 12; i++)
        {
            var expectedSuffix = i.ToString("D2");
            var expectedGuid = Guid.Parse($"0000000c-0000-0000-0000-0000000000{expectedSuffix}");
            Assert.Contains(expectedGuid, ids);
        }
    }

    [Fact]
    public void Equipment_fixture_contains_exactly_six_power_rows_with_unordered_insertion()
    {
        var powers = EquipmentReadFixtureData.CreateEquipmentPowers();
        Assert.Equal(6, powers.Count);

        var ids = powers.Select(p => p.Id).ToHashSet();
        Assert.Equal(6, ids.Count);

        for (var i = 1; i <= 6; i++)
        {
            var expectedSuffix = i.ToString("D2");
            var expectedGuid = Guid.Parse($"0000000d-0000-0000-0000-0000000000{expectedSuffix}");
            Assert.Contains(expectedGuid, ids);
        }

        // Root 1 has 3 powers inserted in deliberate order != watt order
        var root1Powers = powers
            .Where(p => p.EquipmentId == ReadFixtureIds.OwnerAEquipmentKettleA)
            .ToList();
        Assert.Equal(3, root1Powers.Count);
        Assert.Equal(1800, root1Powers[0].Watts);
        Assert.Equal(1000, root1Powers[1].Watts);
        Assert.Equal(2500, root1Powers[2].Watts);
        Assert.True(root1Powers[0].Watts > root1Powers[1].Watts);
    }

    [Fact]
    public void Equipment_fixture_contains_exactly_three_measurement_device_rows()
    {
        var devices = EquipmentReadFixtureData.CreateMeasurementDevices();
        Assert.Equal(3, devices.Count);

        var ids = devices.Select(d => d.Id).ToHashSet();
        Assert.Equal(3, ids.Count);

        for (var i = 1; i <= 3; i++)
        {
            var expectedSuffix = i.ToString("D2");
            var expectedGuid = Guid.Parse($"0000000e-0000-0000-0000-0000000000{expectedSuffix}");
            Assert.Contains(expectedGuid, ids);
        }
    }

    [Fact]
    public void Equipment_hierarchy_ownership_and_foreign_keys_are_valid()
    {
        var users = ReadFixtureData.CreateUsers().Select(u => u.Id).ToHashSet();
        var equipment = EquipmentReadFixtureData.CreateEquipment().ToDictionary(e => e.Id);
        var powers = EquipmentReadFixtureData.CreateEquipmentPowers();
        var devices = EquipmentReadFixtureData.CreateMeasurementDevices();

        foreach (var (_, eq) in equipment)
        {
            Assert.Contains(eq.UserId, users);
            Assert.True(eq.ConcurrencyVersion >= 1);
            Assert.Equal(baseTime, eq.CreatedAt);
        }

        foreach (var p in powers)
        {
            Assert.Contains(p.UserId, users);
            Assert.True(equipment.TryGetValue(p.EquipmentId, out var parentEq));
            Assert.Equal(parentEq.UserId, p.UserId);
            Assert.True(p.ConcurrencyVersion >= 1);
        }

        foreach (var d in devices)
        {
            Assert.Contains(d.UserId, users);
            Assert.True(equipment.TryGetValue(d.EquipmentId, out var parentEq));
            Assert.Equal(parentEq.UserId, d.UserId);
            Assert.True(d.ConcurrencyVersion >= 1);
        }
    }

    [Fact]
    public void Nullable_vs_zero_values_are_strictly_preserved()
    {
        var equipment = EquipmentReadFixtureData.CreateEquipment().ToDictionary(e => e.Id);
        var devices = EquipmentReadFixtureData.CreateMeasurementDevices().ToDictionary(d => d.Id);

        // Root 1: Full fractional values
        var root1 = equipment[ReadFixtureIds.OwnerAEquipmentKettleA];
        Assert.Equal(40000m, root1.CapacityMl);
        Assert.Equal(10000m, root1.WorkingMinMl);
        Assert.Equal(25000.5m, root1.WorkingRecommendedMl);
        Assert.Equal(35000m, root1.WorkingMaxMl);
        Assert.Equal(30000m, root1.FermentationMaxMl);
        Assert.Equal(2500.25m, root1.BoilOffMlPerHour);
        Assert.NotNull(root1.Notes);
        Assert.Null(root1.StatusNote);

        // Root 2: All optional null
        var root2 = equipment[ReadFixtureIds.OwnerAEquipmentKettleUnknown];
        Assert.Null(root2.CapacityMl);
        Assert.Null(root2.WorkingMinMl);
        Assert.Null(root2.WorkingRecommendedMl);
        Assert.Null(root2.WorkingMaxMl);
        Assert.Null(root2.FermentationMaxMl);
        Assert.Null(root2.BoilOffMlPerHour);
        Assert.Null(root2.Notes);
        Assert.Null(root2.StatusNote);

        // Root 3: Actual zero boil-off, non-null StatusNote, null other volume fields
        var root3 = equipment[ReadFixtureIds.OwnerAEquipmentFermenter];
        Assert.Equal(0m, root3.BoilOffMlPerHour);
        Assert.NotNull(root3.StatusNote);
        Assert.Null(root3.CapacityMl);
        Assert.Null(root3.WorkingMinMl);
        Assert.Null(root3.WorkingRecommendedMl);
        Assert.Null(root3.WorkingMaxMl);
        Assert.Null(root3.FermentationMaxMl);

        // Device 1: Refractometer fractional offset, Brix, calibration temp, wort factor, notes
        var dev1 = devices[ReadFixtureIds.OwnerAEquipmentDeviceRefractometer];
        Assert.Equal(-0.125m, dev1.RawOffset);
        Assert.Equal("Brix", dev1.OffsetUnit);
        Assert.Equal(20m, dev1.CalibrationTemperatureC);
        Assert.Equal(1.04m, dev1.WortCorrectionFactor);
        Assert.NotNull(dev1.Notes);

        // Device 2: All optional calibration null
        var dev2 = devices[ReadFixtureIds.OwnerAEquipmentDeviceArchived];
        Assert.Null(dev2.RawOffset);
        Assert.Null(dev2.OffsetUnit);
        Assert.Null(dev2.CalibrationTemperatureC);
        Assert.Null(dev2.WortCorrectionFactor);
        Assert.Null(dev2.Notes);

        // Device 3: PhMeter RawOffset = 0, null unit, null temp, null factor
        var dev3 = devices[ReadFixtureIds.OwnerBEquipmentDeviceMeter];
        Assert.Equal(0m, dev3.RawOffset);
        Assert.Null(dev3.OffsetUnit);
        Assert.Null(dev3.CalibrationTemperatureC);
        Assert.Null(dev3.WortCorrectionFactor);
    }

    [Fact]
    public void Root_and_child_archive_independence_is_modeled()
    {
        var equipment = EquipmentReadFixtureData.CreateEquipment().ToDictionary(e => e.Id);
        var powers = EquipmentReadFixtureData.CreateEquipmentPowers();
        var devices = EquipmentReadFixtureData.CreateMeasurementDevices().ToDictionary(d => d.Id);

        // Root 1 is active, contains both active and archived powers
        var root1 = equipment[ReadFixtureIds.OwnerAEquipmentKettleA];
        Assert.Null(root1.ArchivedAt);
        var root1Powers = powers.Where(p => p.EquipmentId == root1.Id).ToList();
        Assert.Contains(root1Powers, p => p.ArchivedAt == null);
        Assert.Contains(root1Powers, p => p.ArchivedAt != null);

        // Root 8 is active, but its measurement device is archived
        var root8 = equipment[ReadFixtureIds.OwnerAEquipmentArchivedDevice];
        Assert.Null(root8.ArchivedAt);
        var dev2 = devices[ReadFixtureIds.OwnerAEquipmentDeviceArchived];
        Assert.Equal(root8.Id, dev2.EquipmentId);
        Assert.NotNull(dev2.ArchivedAt);

        // Root 10 is archived, contains both active and archived powers
        var root10 = equipment[ReadFixtureIds.OwnerAEquipmentArchivedKettle];
        Assert.NotNull(root10.ArchivedAt);
        var root10Powers = powers.Where(p => p.EquipmentId == root10.Id).ToList();
        Assert.Contains(root10Powers, p => p.ArchivedAt == null);
        Assert.Contains(root10Powers, p => p.ArchivedAt != null);
    }

    [Fact]
    public void Paging_tie_breaking_order_is_satisfied()
    {
        var equipment = EquipmentReadFixtureData.CreateEquipment().ToDictionary(e => e.Id);
        var root1 = equipment[ReadFixtureIds.OwnerAEquipmentKettleA];
        var root2 = equipment[ReadFixtureIds.OwnerAEquipmentKettleUnknown];

        Assert.Equal(root1.UpdatedAt, root2.UpdatedAt);
        Assert.True(root1.Id.CompareTo(root2.Id) < 0);
    }

    [Fact]
    public void Literal_search_name_is_present()
    {
        var equipment = EquipmentReadFixtureData.CreateEquipment();
        var literalItem = equipment.FirstOrDefault(e => e.Name == "Fixture %_!\\ literal");
        Assert.NotNull(literalItem);
        Assert.Equal(ReadFixtureIds.OwnerAEquipmentLiteralOther, literalItem.Id);
        Assert.Equal("Other", literalItem.Kind);
        Assert.Equal("Unknown", literalItem.OperationalStatus);
    }

    [Fact]
    public void Enums_and_statuses_strictly_match_catalog()
    {
        var catalogPath = ResolveCatalogPath();
        using var doc = JsonDocument.Parse(File.ReadAllText(catalogPath));
        var tables = doc.RootElement.GetProperty("tables");

        HashSet<string> GetAllowedValues(string tableName, string checkName)
        {
            foreach (var table in tables.EnumerateArray())
            {
                if (table.GetProperty("name").GetString() == tableName)
                {
                    foreach (var check in table.GetProperty("checks").EnumerateArray())
                    {
                        if (check.GetProperty("name").GetString() == checkName)
                        {
                            var expr = check.GetProperty("expression").GetString()!;
                            var matches = Regex.Matches(expr, @"'([^']+)'");
                            return matches
                                .Select(m => m.Groups[1].Value)
                                .ToHashSet(StringComparer.Ordinal);
                        }
                    }
                }
            }
            throw new InvalidOperationException(
                $"Check '{checkName}' on '{tableName}' was not found in catalog."
            );
        }

        var allowedKinds = GetAllowedValues("equipment", "ck_equipment_value_kind");
        var allowedStatuses = GetAllowedValues(
            "equipment",
            "ck_equipment_value_operational_status"
        );
        var allowedDeviceKinds = GetAllowedValues(
            "measurement_device",
            "ck_measurement_device_value_kind"
        );

        var equipment = EquipmentReadFixtureData.CreateEquipment();
        foreach (var eq in equipment)
        {
            Assert.Contains(eq.Kind, allowedKinds);
            Assert.Contains(eq.OperationalStatus, allowedStatuses);
        }

        var devices = EquipmentReadFixtureData.CreateMeasurementDevices();
        foreach (var dev in devices)
        {
            Assert.Contains(dev.Kind, allowedDeviceKinds);
        }
    }

    [Fact]
    public void Table_manifest_contains_sixteen_tables_with_valid_hashes()
    {
        var manifests = ReadFixtureData.ComputeTableManifests();
        Assert.Equal(16, manifests.Count);

        var dict = manifests.ToDictionary(m => m.TableName, StringComparer.Ordinal);
        Assert.Equal(12, dict["equipment"].RowCount);
        Assert.Equal(6, dict["equipment_power"].RowCount);
        Assert.Equal(3, dict["measurement_device"].RowCount);

        Assert.Equal(64, dict["equipment"].ContentSha256.Length);
        Assert.Equal(64, dict["equipment_power"].ContentSha256.Length);
        Assert.Equal(64, dict["measurement_device"].ContentSha256.Length);
    }
}
