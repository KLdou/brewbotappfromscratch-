namespace BrewBotApp.Application.Communication.Knowledge;

public sealed record ModelGeneralAttributionResult(string DisplayLabel, AnswerSourceRecord Source);

public static class ModelGeneralAttribution
{
    public const string DisplayLabel = "Общие знания модели";

    public static ModelGeneralAttributionResult Create(
        int position,
        string locator,
        string claimLabel
    )
    {
        if (position < 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(position),
                "Position must be non-negative."
            );
        }

        if (string.IsNullOrWhiteSpace(locator))
        {
            throw new ArgumentException("Locator must be non-blank.", nameof(locator));
        }

        if (string.IsNullOrWhiteSpace(claimLabel))
        {
            throw new ArgumentException("Claim label must be non-blank.", nameof(claimLabel));
        }

        var source = new AnswerSourceRecord(
            position,
            AnswerSourceKind.ModelGeneral,
            DocumentVersionId: null,
            ChunkId: null,
            Locator: locator.Trim(),
            ClaimLabel: claimLabel.Trim()
        );

        return new ModelGeneralAttributionResult(ModelGeneralAttribution.DisplayLabel, source);
    }
}
