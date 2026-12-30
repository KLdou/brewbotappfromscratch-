using System.Text.Json;
using BrewBotApp.TestSupport.Fixtures.Reads;

namespace BrewBotApp.Infrastructure.Tests.Postgres;

public sealed class SessionAnalysisFixtureEncoderTests
{
    [Fact]
    public void CanonicalizeJson_distinguishes_high_precision_numbers_without_decimal_rounding()
    {
        using var exactOne = JsonDocument.Parse("{\"schemaVersion\":1}");
        using var slightlyAboveOne = JsonDocument.Parse(
            "{\"schemaVersion\":1.00000000000000000000000000001}"
        );

        var encodedOne = SessionAnalysisFixtureEncoder.CanonicalizeJson(exactOne);
        var encodedSlightlyAbove = SessionAnalysisFixtureEncoder.CanonicalizeJson(slightlyAboveOne);

        Assert.Equal("JSON:{\"schemaVersion\":1}", encodedOne);
        Assert.Equal(
            "JSON:{\"schemaVersion\":1.00000000000000000000000000001}",
            encodedSlightlyAbove
        );
        Assert.NotEqual(encodedOne, encodedSlightlyAbove);
    }

    [Fact]
    public void CanonicalizeJson_normalizes_equivalent_exponent_and_plain_forms_identically()
    {
        using var exp30 = JsonDocument.Parse("{\"value\":1e30}");
        using var int30 = JsonDocument.Parse("{\"value\":1000000000000000000000000000000}");
        Assert.Equal(
            SessionAnalysisFixtureEncoder.CanonicalizeJson(exp30),
            SessionAnalysisFixtureEncoder.CanonicalizeJson(int30)
        );

        using var exp1000 = JsonDocument.Parse("{\"value\":1e1000}");
        using var exp999 = JsonDocument.Parse("{\"value\":10e999}");
        var encoded1000 = SessionAnalysisFixtureEncoder.CanonicalizeJson(exp1000);
        Assert.Equal("JSON:{\"value\":1e1000}", encoded1000);
        Assert.Equal(encoded1000, SessionAnalysisFixtureEncoder.CanonicalizeJson(exp999));
        Assert.True(encoded1000!.Length < 64, $"Unexpected unbounded expansion: {encoded1000}");

        using var negExpA = JsonDocument.Parse("{\"value\":1.25e-500}");
        using var negExpB = JsonDocument.Parse("{\"value\":0.125e-499}");
        var encodedNegExp = SessionAnalysisFixtureEncoder.CanonicalizeJson(negExpA);
        Assert.Equal("JSON:{\"value\":1.25e-500}", encodedNegExp);
        using var negative = JsonDocument.Parse("{\"value\":-0.125e-499}");
        Assert.Equal(
            "JSON:{\"value\":-1.25e-500}",
            SessionAnalysisFixtureEncoder.CanonicalizeJson(negative)
        );
        Assert.Equal(encodedNegExp, SessionAnalysisFixtureEncoder.CanonicalizeJson(negExpB));
        Assert.True(encodedNegExp!.Length < 64, $"Unexpected unbounded expansion: {encodedNegExp}");
    }

    [Theory]
    [InlineData("{\"value\":1e1000000}")]
    [InlineData("{\"value\":1e-1000000}")]
    [InlineData("{\"value\":1e-9223372036854775808}")]
    [InlineData("{\"value\":0e99999999999999999999}")]
    public void CanonicalizeJson_rejects_extreme_exponents_without_unbounded_expansion(string json)
    {
        using var doc = JsonDocument.Parse(json);
        Assert.Throws<InvalidOperationException>(() =>
            SessionAnalysisFixtureEncoder.CanonicalizeJson(doc)
        );
    }

    [Fact]
    public void CanonicalizeJson_preserves_stable_encodings_zeros_key_sorting_and_nulls()
    {
        Assert.Null(SessionAnalysisFixtureEncoder.CanonicalizeJson(null));

        using var doc = JsonDocument.Parse(
            "{\"z\":4.2000,\"a\":-0.0,\"m\":null,\"b\":0,\"c\":1.0,\"d\":-12.3400,\"e\":0.0050}"
        );
        var encoded = SessionAnalysisFixtureEncoder.CanonicalizeJson(doc);

        Assert.Equal(
            "JSON:{\"a\":0,\"b\":0,\"c\":1,\"d\":-12.34,\"e\":0.005,\"m\":null,\"z\":4.2}",
            encoded
        );
    }
}
