using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.BrewPlans.Models.Commands;

namespace BrewBotApp.Application.BrewPlans;

internal sealed class BrewPlanRequestHashWriter
{
    private readonly MemoryStream buffer = new();

    public void WriteString(string value)
    {
        var byteCount = Encoding.UTF8.GetByteCount(value);
        this.WriteInt32(byteCount);
        var bytes = Encoding.UTF8.GetBytes(value);
        this.buffer.Write(bytes, 0, bytes.Length);
    }

    public void WriteNullableString(string? value)
    {
        if (value is null)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        this.WriteString(value);
    }

    public void WriteInt32(int value)
    {
        Span<byte> scratch = stackalloc byte[sizeof(int)];
        BinaryPrimitives.WriteInt32BigEndian(scratch, value);
        this.buffer.Write(scratch);
    }

    public void WriteInt64(long value)
    {
        Span<byte> scratch = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(scratch, value);
        this.buffer.Write(scratch);
    }

    public void WriteNullableInt32(int? value)
    {
        if (!value.HasValue)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        this.WriteInt32(value.Value);
    }

    public void WriteDecimal(decimal value) => this.WriteString(FormatCanonicalDecimal(value));

    public void WriteNullableDecimal(decimal? value)
    {
        if (!value.HasValue)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        this.WriteDecimal(value.Value);
    }

    public void WriteGuid(Guid value) => this.WriteString(value.ToString("D"));

    public void WriteNullableGuid(Guid? value)
    {
        if (!value.HasValue)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        this.WriteGuid(value.Value);
    }

    public void WriteStringPatch(BrewPlanFieldPatch<string> patch)
    {
        if (!patch.IsSpecified)
        {
            this.buffer.WriteByte(0);
            return;
        }

        if (patch.Value is null)
        {
            this.buffer.WriteByte(1);
            return;
        }

        this.buffer.WriteByte(2);
        this.WriteString(patch.Value);
    }

    public void WriteNullableStringPatch(BrewPlanFieldPatch<string?> patch)
    {
        if (!patch.IsSpecified)
        {
            this.buffer.WriteByte(0);
            return;
        }

        if (patch.Value is null)
        {
            this.buffer.WriteByte(1);
            return;
        }

        this.buffer.WriteByte(2);
        this.WriteString(patch.Value);
    }

    public void WriteGuidPatch(BrewPlanFieldPatch<Guid?> patch)
    {
        if (!patch.IsSpecified)
        {
            this.buffer.WriteByte(0);
            return;
        }

        if (!patch.Value.HasValue)
        {
            this.buffer.WriteByte(1);
            return;
        }

        this.buffer.WriteByte(2);
        this.WriteGuid(patch.Value.Value);
    }

    public void WriteTargets(PreparedBrewPlanTargets targets)
    {
        this.WriteNullableDecimal(targets.TargetVolumeMl);
        this.WriteNullableString(targets.TargetVolumeBasis);
        this.WriteNullableDecimal(targets.TargetOgBrix);
        this.WriteNullableDecimal(targets.TargetFgBrix);
        this.WriteNullableDecimal(targets.TargetAbvPercent);
        this.WriteNullableDecimal(targets.TargetIbu);
        this.WriteNullableDecimal(targets.TargetColorEbc);
        this.WriteNullableDecimal(targets.EfficiencyPercent);
        this.WriteNullableString(targets.EfficiencyBasis);
    }

    public void WriteTargetsPatch(BrewPlanFieldPatch<PreparedBrewPlanTargets?> patch)
    {
        if (!patch.IsSpecified)
        {
            this.buffer.WriteByte(0);
            return;
        }

        if (patch.Value is null)
        {
            this.buffer.WriteByte(1);
            return;
        }

        this.buffer.WriteByte(2);
        this.WriteTargets(patch.Value);
    }

    public void WriteIngredient(PreparedBrewPlanIngredient item)
    {
        this.WriteNullableString(item.ClientKey);
        this.WriteNullableGuid(item.SourceIngredientId);
        this.WriteNullableGuid(item.CanonicalIngredientId);
        this.WriteNullableGuid(item.UnmappedPackageId);
        this.WriteNullableGuid(item.IngredientReferenceId);
        this.WriteString(item.OriginalName);
        this.WriteDecimal(item.Amount);
        this.WriteString(item.Unit);
        this.WriteNullableString(item.IngredientKind);
        this.WriteNullableString(item.ManufacturerName);
        this.WriteNullableString(item.CountryOfOrigin);
        this.WriteNullableString(item.Form);
        this.WriteNullableInt32(item.CropYear);
        this.WriteNullableDecimal(item.AlphaAcidPercent);
        this.WriteNullableDecimal(item.ColorEbc);
        this.WriteNullableDecimal(item.ExtractPercent);
        this.WriteNullableString(item.ExtractBasis);
        this.WriteNullableDecimal(item.MoisturePercent);
        this.WriteNullableDecimal(item.ConcentrationPercent);
        this.WriteNullableString(item.ConcentrationBasis);
        this.WriteNullableDecimal(item.DensityGPerMl);
        this.WriteNullableString(item.GrainState);
        this.WriteString(item.PropertyBasis);
        this.WriteString(item.StockMode);
        this.WriteInt32(item.Position);
        this.WriteString(item.Stage);
    }

    public void WriteIngredients(IReadOnlyList<PreparedBrewPlanIngredient>? ingredients)
    {
        if (ingredients is null)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        this.WriteInt32(ingredients.Count);
        foreach (var item in ingredients)
        {
            this.WriteIngredient(item);
        }
    }

    public void WriteSteps(IReadOnlyList<PreparedBrewPlanStep>? steps)
    {
        if (steps is null)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        this.WriteInt32(steps.Count);
        foreach (var step in steps)
        {
            this.WriteNullableString(step.ClientKey);
            this.WriteNullableInt32(step.ParentStepIndex);
            this.WriteNullableInt32(step.IngredientIndex);
            this.WriteNullableGuid(step.SourceStepId);
            this.WriteString(step.Kind);
            this.WriteInt32(step.Position);
            this.WriteString(step.Name);
            this.WriteNullableString(step.Description);
            this.WriteNullableInt32(step.DurationSeconds);
            this.WriteNullableInt32(step.RelativeOffsetSeconds);
            this.WriteNullableDecimal(step.TemperatureMinC);
            this.WriteNullableDecimal(step.TemperatureMaxC);
            this.WriteNullableDecimal(step.PhMin);
            this.WriteNullableDecimal(step.PhMax);
            this.WriteNullableString(step.ExpectedMeasurement);
        }
    }

    public void WriteEquipmentSelections(
        IReadOnlyList<PreparedBrewPlanEquipmentSelection> equipment
    )
    {
        this.WriteInt32(equipment.Count);
        foreach (var item in equipment)
        {
            this.WriteGuid(item.EquipmentId);
            this.WriteString(item.Role);
            this.WriteNullableGuid(item.PowerId);
        }
    }

    public void WriteWaterGroups(IReadOnlyList<PreparedBrewPlanWaterGroup> groups)
    {
        this.WriteInt32(groups.Count);
        foreach (var g in groups)
        {
            this.WriteString(g.Kind);
            this.WriteNullableGuid(g.WaterProfileId);
            this.WriteNullableString(g.SourceName);
            this.WriteNullableDecimal(g.VolumeMl);
            this.WriteNullableDecimal(g.SourceCaPpm);
            this.WriteNullableDecimal(g.SourceMgPpm);
            this.WriteNullableDecimal(g.SourceNaPpm);
            this.WriteNullableDecimal(g.SourceClPpm);
            this.WriteNullableDecimal(g.SourceSo4Ppm);
            this.WriteNullableDecimal(g.SourceHco3Ppm);
            this.WriteNullableDecimal(g.SourcePh);
            this.WriteNullableDecimal(g.TargetCaMinPpm);
            this.WriteNullableDecimal(g.TargetCaMaxPpm);
            this.WriteNullableDecimal(g.TargetMgMinPpm);
            this.WriteNullableDecimal(g.TargetMgMaxPpm);
            this.WriteNullableDecimal(g.TargetNaMinPpm);
            this.WriteNullableDecimal(g.TargetNaMaxPpm);
            this.WriteNullableDecimal(g.TargetClMinPpm);
            this.WriteNullableDecimal(g.TargetClMaxPpm);
            this.WriteNullableDecimal(g.TargetSo4MinPpm);
            this.WriteNullableDecimal(g.TargetSo4MaxPpm);
            this.WriteNullableDecimal(g.TargetHco3MinPpm);
            this.WriteNullableDecimal(g.TargetHco3MaxPpm);
            this.WriteNullableDecimal(g.PredictedCaPpm);
            this.WriteNullableDecimal(g.PredictedMgPpm);
            this.WriteNullableDecimal(g.PredictedNaPpm);
            this.WriteNullableDecimal(g.PredictedClPpm);
            this.WriteNullableDecimal(g.PredictedSo4Ppm);
            this.WriteNullableDecimal(g.PredictedHco3Ppm);
            this.WriteString(g.TreatmentState);
            this.WriteNullableString(g.CalculationMethod);
            this.WriteNullableString(g.Notes);
            this.WriteInt32(g.Additions.Count);
            foreach (var add in g.Additions)
            {
                this.WriteNullableInt32(add.LinkedIngredientIndex);
                if (add.InlineIngredient is null)
                {
                    this.buffer.WriteByte(0);
                }
                else
                {
                    this.buffer.WriteByte(1);
                    this.WriteIngredient(add.InlineIngredient);
                }
            }
        }
    }

    public void WriteBool(bool value) => this.buffer.WriteByte(value ? (byte)1 : (byte)0);

    public void WriteNullableDateOnly(DateOnly? value)
    {
        if (!value.HasValue)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        this.WriteString(value.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    public void WriteNullableDateTimeOffset(DateTimeOffset? value)
    {
        if (!value.HasValue)
        {
            this.buffer.WriteByte(0);
            return;
        }

        this.buffer.WriteByte(1);
        // Truncate to microseconds in UTC matching PostgreSQL timestamptz precision
        var utc = value.Value.ToUniversalTime();
        var truncatedTicks = (utc.Ticks / 10L) * 10L;
        this.WriteInt64(truncatedTicks);
    }

    public string ComputeHexDigest()
    {
        var hash = SHA256.HashData(this.buffer.ToArray());
        return Convert.ToHexStringLower(hash);
    }

    private static string FormatCanonicalDecimal(decimal value)
    {
        var rounded = Math.Round(value, 6, MidpointRounding.AwayFromZero);
        return rounded.ToString("0.######", CultureInfo.InvariantCulture);
    }
}
