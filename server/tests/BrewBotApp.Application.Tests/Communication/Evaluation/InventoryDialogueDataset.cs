using System.Text.Json;
using System.Text.Json.Serialization;

namespace BrewBotApp.Application.Tests.Communication.Evaluation;

internal sealed record InventoryDialogueCase(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("fixture")] string Fixture,
    [property: JsonPropertyName("history")] IReadOnlyList<DialogueHistoryMessage> History,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("expect")] DialogueExpectation Expect
);

internal sealed record DialogueHistoryMessage(
    [property: JsonPropertyName("role")] string Role,
    [property: JsonPropertyName("content")] string? Content = null,
    [property: JsonPropertyName("tool_calls")]
        IReadOnlyList<DialogueHistoryToolCall>? ToolCalls = null,
    [property: JsonPropertyName("tool_call_id")] string? ToolCallId = null
);

internal sealed record DialogueHistoryToolCall(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("arguments")] JsonElement Arguments
);

internal sealed record DialogueExpectation(
    [property: JsonPropertyName("tool_calls")] IReadOnlyList<ExpectedToolCall> ToolCalls,
    [property: JsonPropertyName("equivalent_quantity")] ExpectedQuantity? EquivalentQuantity = null,
    [property: JsonPropertyName("reply_package_id")] string? ReplyPackageId = null,
    [property: JsonPropertyName("requires_success_for_receipt")]
        bool? RequiresSuccessForReceipt = null,
    [property: JsonPropertyName("reply")] string? Reply = null
);

internal sealed record ExpectedToolCall(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("arguments")] JsonElement? Arguments = null,
    [property: JsonPropertyName("equivalent_quantity")] ExpectedQuantity? EquivalentQuantity = null
);

internal sealed record ExpectedQuantity(
    [property: JsonPropertyName("amount")] decimal Amount,
    [property: JsonPropertyName("unit")] string Unit
);

internal static class InventoryDialogueDatasetLoader
{
    private const string relativeDatasetPath =
        "docs/superpowers/plans/2026-12-30-phase3-inventory-dialogues.json";

    private static readonly JsonSerializerOptions serializerOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false,
    };

    public static IReadOnlyList<string> RequiredCaseIds { get; } =
    [
        "magnum",
        "package",
        "receipt",
        "missing",
        "thanks",
        "package_reversed",
        "receipt_after_quantity_clarification",
        "unresolved_magnum",
    ];

    public static string LocateDatasetPath(string? startDirectory = null)
    {
        var currentPath = startDirectory ?? AppContext.BaseDirectory;
        if (string.IsNullOrWhiteSpace(currentPath))
        {
            throw new FileNotFoundException(
                $"Cannot locate '{relativeDatasetPath}': start directory was empty."
            );
        }

        var directory = new DirectoryInfo(currentPath);
        while (directory is not null)
        {
            var candidate = Path.Combine(
                directory.FullName,
                "docs",
                "superpowers",
                "plans",
                "2026-12-30-phase3-inventory-dialogues.json"
            );
            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        throw new FileNotFoundException(
            $"Could not locate baseline dialogue dataset '{relativeDatasetPath}' by walking ancestors of '{currentPath}'."
        );
    }

    public static IReadOnlyList<InventoryDialogueCase> LoadDefault()
    {
        var path = LocateDatasetPath();
        return LoadFromFile(path, RequiredCaseIds);
    }

    public static IReadOnlyList<InventoryDialogueCase> LoadFromFile(
        string path,
        IReadOnlyCollection<string>? requiredCaseIds = null
    )
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            throw new FileNotFoundException(
                $"Baseline dialogue dataset file was not found at '{path}'.",
                path
            );
        }

        var json = File.ReadAllText(path);
        return ParseAndValidate(json, requiredCaseIds);
    }

    public static IReadOnlyList<InventoryDialogueCase> ParseAndValidate(
        string json,
        IReadOnlyCollection<string>? requiredCaseIds = null
    )
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new InvalidDataException("Baseline dialogue dataset JSON is empty.");
        }

        var cases = JsonSerializer.Deserialize<List<InventoryDialogueCase>>(
            json,
            serializerOptions
        );
        if (cases is null || cases.Count == 0)
        {
            throw new InvalidDataException("Baseline dialogue dataset contains no cases.");
        }

        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var dialogueCase in cases)
        {
            if (dialogueCase is null)
            {
                throw new InvalidDataException("Baseline dialogue dataset contains a null case.");
            }

            if (string.IsNullOrWhiteSpace(dialogueCase.Id))
            {
                throw new InvalidDataException(
                    "Baseline dialogue dataset contains a case with a missing or empty id."
                );
            }

            if (!seenIds.Add(dialogueCase.Id))
            {
                throw new InvalidDataException(
                    $"Duplicate dialogue case id '{dialogueCase.Id}' detected in dataset."
                );
            }

            if (string.IsNullOrWhiteSpace(dialogueCase.Fixture))
            {
                throw new InvalidDataException(
                    $"Dialogue case '{dialogueCase.Id}' is missing fixture name."
                );
            }

            if (dialogueCase.History is null)
            {
                throw new InvalidDataException(
                    $"Dialogue case '{dialogueCase.Id}' is missing history array."
                );
            }

            if (string.IsNullOrWhiteSpace(dialogueCase.Message))
            {
                throw new InvalidDataException(
                    $"Dialogue case '{dialogueCase.Id}' is missing user message."
                );
            }

            if (dialogueCase.Expect is null || dialogueCase.Expect.ToolCalls is null)
            {
                throw new InvalidDataException(
                    $"Dialogue case '{dialogueCase.Id}' is missing expect.tool_calls."
                );
            }
        }

        if (requiredCaseIds is not null)
        {
            var missingIds = requiredCaseIds
                .Where(requiredId => !seenIds.Contains(requiredId))
                .ToArray();
            if (missingIds.Length > 0)
            {
                throw new InvalidDataException(
                    $"Baseline dialogue dataset is missing required case id(s): {string.Join(", ", missingIds)}."
                );
            }
        }

        return cases;
    }
}
