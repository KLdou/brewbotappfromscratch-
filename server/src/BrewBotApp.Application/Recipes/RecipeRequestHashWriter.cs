using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using BrewBotApp.Application.Recipes.Models.Commands;

namespace BrewBotApp.Application.Recipes;

internal sealed class RecipeRequestHashWriter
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

    public void WriteStringPatch(RecipeFieldPatch<string> patch)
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

    public void WriteNullableStringPatch(RecipeFieldPatch<string?> patch)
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

    public void WriteGuidPatch(RecipeFieldPatch<Guid?> patch)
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

    public void WriteTargets(PreparedRecipeTargets targets)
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

    public void WriteSource(PreparedRecipeSource source)
    {
        this.WriteString(source.SourceKind);
        this.WriteNullableString(source.SourceUrl);
        this.WriteNullableString(source.SourceName);
        this.WriteNullableString(source.SourceAuthor);
        this.WriteNullableString(source.SourceFormat);
        this.WriteNullableString(source.SourceRawJson);
    }

    public void WriteSourcePatch(RecipeFieldPatch<PreparedRecipeSource> patch)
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
        this.WriteSource(patch.Value);
    }

    public void WriteIngredients(IReadOnlyList<PreparedRecipeIngredient> ingredients)
    {
        this.WriteInt32(ingredients.Count);
        foreach (var item in ingredients)
        {
            this.WriteNullableString(item.ClientKey);
            this.WriteNullableGuid(item.CanonicalIngredientId);
            this.WriteString(item.OriginalName);
            this.WriteDecimal(item.Amount);
            this.WriteString(item.Unit);
            this.WriteNullableString(item.IngredientKind);
            this.WriteInt32(item.Position);
            this.WriteString(item.Stage);
            this.WriteNullableString(item.Notes);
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
        }
    }

    public void WriteSteps(IReadOnlyList<PreparedRecipeStep> steps)
    {
        this.WriteInt32(steps.Count);
        foreach (var step in steps)
        {
            this.WriteNullableString(step.ClientKey);
            this.WriteNullableInt32(step.ParentStepIndex);
            this.WriteNullableInt32(step.IngredientIndex);
            this.WriteInt32(step.Depth);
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
