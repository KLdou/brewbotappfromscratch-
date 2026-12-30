namespace BrewBotApp.Application.Communication.Knowledge;

public sealed record SavedAnswerSourceItem(
    int Position,
    AnswerSourceKind Kind,
    Guid? DocumentVersionId,
    Guid? ChunkId,
    string? Locator,
    string? ClaimLabel
);

public sealed record SavedAnswerSourcesSnapshot(
    Guid OwnerUserId,
    Guid MessageId,
    IReadOnlyList<SavedAnswerSourceItem> Sources
);

public sealed record SavedAnswerSourcesRequest(Guid RequestingUserId, Guid RequestedMessageId);

public enum SavedSourcesRenderStatus
{
    Rendered = 1,
    Empty = 2,
    InvalidRequest = 3,
    AccessDenied = 4,
    MessageMismatch = 5,
    InvalidSnapshot = 6,
}

public enum RenderedSourceResolution
{
    VerifiedGuideSection = 1,
    ModelGeneral = 2,
    UnavailableDocumentVersion = 3,
    UnknownSectionLocator = 4,
}

public sealed record RenderedAnswerSourceItem(
    int Position,
    AnswerSourceKind Kind,
    RenderedSourceResolution Resolution,
    string DisplayLabel,
    string Locator,
    string ClaimLabel,
    Guid? DocumentVersionId,
    string? OfficialUrl
);

public sealed record SavedSourcesRenderResult(
    SavedSourcesRenderStatus Status,
    string Text,
    IReadOnlyList<RenderedAnswerSourceItem> Items
);
