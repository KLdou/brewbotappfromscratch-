using System.Text.Json;

namespace BrewBotApp.TestSupport.Schema;

public static class SchemaJsonComparer
{
    public static IReadOnlyList<string> Compare(JsonElement expected, JsonElement actual)
    {
        var differences = new List<string>();
        Compare(expected, actual, "$", differences);
        return differences;
    }

    public static void Compare(
        JsonElement expected,
        JsonElement actual,
        string path,
        List<string> differences
    )
    {
        if (expected.ValueKind != actual.ValueKind)
        {
            differences.Add($"{path}: expected {expected.ValueKind}, actual {actual.ValueKind}");
            return;
        }
        switch (expected.ValueKind)
        {
            case JsonValueKind.Object:
            {
                var expectedProperties = expected
                    .EnumerateObject()
                    .ToDictionary(
                        property => property.Name,
                        property => property.Value,
                        StringComparer.Ordinal
                    );
                var actualProperties = actual
                    .EnumerateObject()
                    .ToDictionary(
                        property => property.Name,
                        property => property.Value,
                        StringComparer.Ordinal
                    );
                foreach (
                    var name in expectedProperties
                        .Keys.Union(actualProperties.Keys, StringComparer.Ordinal)
                        .Order(StringComparer.Ordinal)
                )
                {
                    if (!expectedProperties.TryGetValue(name, out var expectedValue))
                    {
                        differences.Add($"{path}.{name}: unexpected metadata");
                    }
                    else if (!actualProperties.TryGetValue(name, out var actualValue))
                    {
                        differences.Add($"{path}.{name}: missing metadata");
                    }
                    else
                    {
                        Compare(expectedValue, actualValue, $"{path}.{name}", differences);
                    }
                }
                break;
            }
            case JsonValueKind.Array:
            {
                var expectedItems = expected.EnumerateArray().ToArray();
                var actualItems = actual.EnumerateArray().ToArray();
                if (HasUniqueNames(expectedItems) && HasUniqueNames(actualItems))
                {
                    var expectedByName = expectedItems.ToDictionary(
                        item => item.GetProperty("name").GetString()!,
                        StringComparer.Ordinal
                    );
                    var actualByName = actualItems.ToDictionary(
                        item => item.GetProperty("name").GetString()!,
                        StringComparer.Ordinal
                    );
                    foreach (
                        var name in expectedByName
                            .Keys.Union(actualByName.Keys, StringComparer.Ordinal)
                            .Order(StringComparer.Ordinal)
                    )
                    {
                        var namedPath = $"{path}[{name}]";
                        if (!expectedByName.TryGetValue(name, out var expectedItem))
                        {
                            differences.Add($"{namedPath}: unexpected metadata");
                        }
                        else if (!actualByName.TryGetValue(name, out var actualItem))
                        {
                            differences.Add($"{namedPath}: missing metadata");
                        }
                        else
                        {
                            Compare(expectedItem, actualItem, namedPath, differences);
                        }
                    }
                    break;
                }
                if (expectedItems.Length != actualItems.Length)
                {
                    differences.Add(
                        $"{path}.length: expected {expectedItems.Length}, actual {actualItems.Length}"
                    );
                }

                for (
                    var index = 0;
                    index < Math.Min(expectedItems.Length, actualItems.Length);
                    index++
                )
                {
                    Compare(
                        expectedItems[index],
                        actualItems[index],
                        $"{path}[{index}]",
                        differences
                    );
                }

                break;
            }
            case JsonValueKind.String:
                if (
                    !string.Equals(
                        expected.GetString(),
                        actual.GetString(),
                        StringComparison.Ordinal
                    )
                )
                {
                    differences.Add(
                        $"{path}: expected '{expected.GetString()}', actual '{actual.GetString()}'"
                    );
                }

                break;
            case JsonValueKind.Number:
                if (expected.GetRawText() != actual.GetRawText())
                {
                    differences.Add(
                        $"{path}: expected {expected.GetRawText()}, actual {actual.GetRawText()}"
                    );
                }

                break;
            case JsonValueKind.True:
            case JsonValueKind.False:
                if (expected.GetBoolean() != actual.GetBoolean())
                {
                    differences.Add(
                        $"{path}: expected {expected.GetBoolean()}, actual {actual.GetBoolean()}"
                    );
                }

                break;
            case JsonValueKind.Null:
                break;
            default:
                differences.Add($"{path}: unsupported JSON metadata kind {expected.ValueKind}");
                break;
        }
    }

    private static bool HasUniqueNames(JsonElement[] items) =>
        items.All(item =>
            item.ValueKind == JsonValueKind.Object
            && item.TryGetProperty("name", out var name)
            && name.ValueKind == JsonValueKind.String
        )
        && items
            .Select(item => item.GetProperty("name").GetString())
            .Distinct(StringComparer.Ordinal)
            .Count() == items.Length;
}
