using BrewBotApp.Application.BrewMeasurements;
using BrewBotApp.Application.BrewMeasurements.Models.Commands;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Tests.BrewMeasurements;

public sealed class BrewMeasurementSelectionValidationTests
{
    private static readonly Guid sessionId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    private static readonly Guid measurementId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    private static readonly Guid revisionId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    [Theory]
    [InlineData("og", "OG", "set", "Set")]
    [InlineData("FG", "FG", "clear", "Clear")]
    [InlineData("preboilvolume", "PreBoilVolume", "SET", "Set")]
    [InlineData("postboilvolume", "PostBoilVolume", "CLEAR", "Clear")]
    [InlineData("intofermentervolume", "IntoFermenterVolume", "Set", "Set")]
    [InlineData("packagedvolume", "PackagedVolume", "Clear", "Clear")]
    public void TryValidateChangeSelection_normalizes_all_six_roles_and_both_actions(
        string rawRole,
        string expectedRole,
        string rawAction,
        string expectedAction
    )
    {
        var cmd = new ChangeBrewMeasurementSelectionCommand(
            "  sel-1  ",
            sessionId,
            3,
            $" {rawRole} ",
            $" {rawAction} ",
            measurementId,
            revisionId,
            null
        );

        var ok = BrewMeasurementSelectionValidation.TryValidateChangeSelection(
            cmd,
            out var normalized,
            out var error
        );

        Assert.True(ok, $"Unexpected error: {error}");
        Assert.Null(error);
        Assert.Equal("sel-1", normalized!.IdempotencyKey);
        Assert.Equal(expectedRole, normalized.Role);
        Assert.Equal(expectedAction, normalized.Action);
    }

    [Fact]
    public void TryValidateChangeSelection_rejects_empty_guids_bad_version_bad_key_bad_dictionaries_and_bad_hash()
    {
        var valid = new ChangeBrewMeasurementSelectionCommand(
            "k1",
            sessionId,
            1,
            "OG",
            "Set",
            measurementId,
            revisionId
        );

        AssertInvalid(null, "command");
        AssertInvalid(valid with { IdempotencyKey = "  " }, "IdempotencyKey");
        AssertInvalid(valid with { BrewSessionId = Guid.Empty }, "BrewSessionId");
        AssertInvalid(
            valid with
            {
                ExpectedSessionConcurrencyVersion = 0,
            },
            "ExpectedSessionConcurrencyVersion"
        );
        AssertInvalid(valid with { Role = "MashPh" }, "Role");
        AssertInvalid(valid with { Action = "Replace" }, "Action");
        AssertInvalid(valid with { MeasurementId = Guid.Empty }, "MeasurementId");
        AssertInvalid(
            valid with
            {
                ExpectedCurrentRevisionId = Guid.Empty,
            },
            "ExpectedCurrentRevisionId"
        );
        AssertInvalid(valid with { ConfirmedPreviewHash = "NOT-HEX" }, "ConfirmedPreviewHash");
        AssertInvalid(
            valid with
            {
                ConfirmedPreviewHash = new string('A', 64),
            },
            "ConfirmedPreviewHash"
        );

        static void AssertInvalid(
            ChangeBrewMeasurementSelectionCommand? candidate,
            string expectedField
        )
        {
            var ok = BrewMeasurementSelectionValidation.TryValidateChangeSelection(
                candidate,
                out var norm,
                out var err
            );
            Assert.False(ok);
            Assert.Null(norm);
            Assert.Equal(CommandFailureKind.InvalidRequest, err?.Kind);
            Assert.Equal(expectedField, err?.Field);
        }
    }

    [Fact]
    public void TryValidateCorrect_validates_envelope_and_rejects_invalid_fields()
    {
        var valid = new CorrectBrewMeasurementCommand(
            "  cor-1  ",
            sessionId,
            2,
            measurementId,
            revisionId
        );
        Assert.True(
            BrewMeasurementSelectionValidation.TryValidateCorrect(valid, out var norm, out var err)
        );
        Assert.Null(err);
        Assert.Equal("cor-1", norm!.IdempotencyKey);

        AssertInvalid(null, "command");
        AssertInvalid(valid with { IdempotencyKey = "" }, "IdempotencyKey");
        AssertInvalid(valid with { BrewSessionId = Guid.Empty }, "BrewSessionId");
        AssertInvalid(
            valid with
            {
                ExpectedSessionConcurrencyVersion = -1,
            },
            "ExpectedSessionConcurrencyVersion"
        );
        AssertInvalid(valid with { MeasurementId = Guid.Empty }, "MeasurementId");
        AssertInvalid(
            valid with
            {
                ExpectedCurrentRevisionId = Guid.Empty,
            },
            "ExpectedCurrentRevisionId"
        );

        static void AssertInvalid(CorrectBrewMeasurementCommand? candidate, string expectedField)
        {
            var ok = BrewMeasurementSelectionValidation.TryValidateCorrect(
                candidate,
                out var norm,
                out var err
            );
            Assert.False(ok);
            Assert.Null(norm);
            Assert.Equal(CommandFailureKind.InvalidRequest, err?.Kind);
            Assert.Equal(expectedField, err?.Field);
        }
    }
}
