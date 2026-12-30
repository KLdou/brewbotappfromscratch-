namespace BrewBotApp.Application.Communication.Knowledge;

public enum GuideQueryIntent
{
    Unknown = 0,
    GeneralStyleIbu = 1,
    PersonalBrewData = 2,
    RecipeCalculation = 3,
    WaterChemistry = 4,
}

public enum PilsStyleTarget
{
    Unknown = 0,
    CzechPremiumPaleLager3B = 1,
    GermanPils5D = 2,
    Compare3BAnd5D = 3,
}

public sealed record StyleIbuGuideQuery(
    GuideQueryIntent Intent,
    PilsStyleTarget Target,
    decimal? Ibu = null
);

public enum GuideAnswerStatus
{
    Supported = 1,
    Unsupported = 2,
}

public sealed record GuideStyleIbuAnswer(
    GuideAnswerStatus Status,
    string Text,
    bool IsComparisonInference,
    IReadOnlyList<AnswerSourceRecord> Sources,
    IReadOnlyList<VerifiedSourceCitation> Citations
);
