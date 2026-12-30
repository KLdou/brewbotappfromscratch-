namespace BrewBotApp.Application.Communication.Knowledge;

public enum AnswerSourceKind
{
    Markdown = 1,
    Rag = 2,
    ModelGeneral = 3,
}

public sealed record AnswerSourceRecord(
    int Position,
    AnswerSourceKind Kind,
    Guid? DocumentVersionId,
    Guid? ChunkId,
    string Locator,
    string ClaimLabel
);

public sealed record VerifiedSourceCitation(
    int Position,
    Guid DocumentVersionId,
    string Locator,
    string ClaimLabel,
    string OfficialLabel,
    string OfficialUrl
);
