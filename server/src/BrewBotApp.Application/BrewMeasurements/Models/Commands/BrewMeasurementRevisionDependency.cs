namespace BrewBotApp.Application.BrewMeasurements.Models.Commands;

public sealed record BrewMeasurementSelectedRoleState(
    string Role,
    Guid SelectionId,
    long SelectionConcurrencyVersion
);

public sealed record BrewMeasurementDependencyBinding(
    string DependencyKind,
    string? Role,
    Guid? SelectionId,
    long? SelectionConcurrencyVersion,
    Guid? MeasurementId,
    long? MeasurementConcurrencyVersion,
    Guid? RevisionId,
    int? RevisionNumber,
    string? Method,
    string? FermentationContext
)
{
    public const string KindNone = "None";
    public const string KindMissing = "Missing";
    public const string KindSelected = "Selected";

    public static BrewMeasurementDependencyBinding None() =>
        new(KindNone, null, null, null, null, null, null, null, null, null);

    public static BrewMeasurementDependencyBinding Missing(string role) =>
        new(KindMissing, role, null, null, null, null, null, null, null, null);

    public static BrewMeasurementDependencyBinding Selected(
        string role,
        Guid selectionId,
        long selectionConcurrencyVersion,
        Guid measurementId,
        long measurementConcurrencyVersion,
        Guid revisionId,
        int revisionNumber,
        string method,
        string fermentationContext
    ) =>
        new(
            KindSelected,
            role,
            selectionId,
            selectionConcurrencyVersion,
            measurementId,
            measurementConcurrencyVersion,
            revisionId,
            revisionNumber,
            method,
            fermentationContext
        );
}
