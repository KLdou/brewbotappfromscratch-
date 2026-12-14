namespace BrewBotApp.Application.BrewSessions.Models.Commands;

public sealed record BrewPackagingEntryInput(
    string ContainerKind,
    int FilledCount,
    decimal NominalVolumeMl
);
