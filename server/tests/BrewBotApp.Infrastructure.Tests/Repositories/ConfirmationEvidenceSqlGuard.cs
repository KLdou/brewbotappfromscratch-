using System.Text.RegularExpressions;

namespace BrewBotApp.Infrastructure.Tests.Repositories;

internal static class ConfirmationEvidenceSqlGuard
{
    private const string rawDigestColumn = "confirmation_callback_digest";
    private const string rawSourceMessageIdColumn = "confirmation_source_message_id";

    internal static readonly IReadOnlyList<string> DigestOnlyColumns = [rawDigestColumn];
    internal static readonly IReadOnlyList<string> DigestAndSourceMessageIdColumns =
    [
        rawDigestColumn,
        rawSourceMessageIdColumn,
    ];

    private static readonly Regex selectStartRegex = new(
        @"\A(?:\s*--[^\r\n]*(?:\r?\n|$))*\s*SELECT\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );

    private static readonly Regex fromBoundaryRegex = new(
        @"\bFROM\s+\S",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
    );

    public static bool TryExtractSelectList(string sql, out string selectList)
    {
        selectList = string.Empty;
        if (string.IsNullOrWhiteSpace(sql))
        {
            return false;
        }

        var selectMatch = selectStartRegex.Match(sql);
        if (!selectMatch.Success)
        {
            return false;
        }

        var start = selectMatch.Index + selectMatch.Length;
        var fromMatch = fromBoundaryRegex.Match(sql, start);
        if (!fromMatch.Success)
        {
            return false;
        }

        var candidate = sql[start..fromMatch.Index];
        if (string.IsNullOrWhiteSpace(candidate))
        {
            return false;
        }

        selectList = candidate;
        return true;
    }

    public static string ExtractSelectListOrFail(string sql)
    {
        Assert.True(
            TryExtractSelectList(sql, out var selectList),
            $"Failed to extract SELECT list boundary from SQL:\n{sql}"
        );
        return selectList;
    }

    public static bool ContainsDirectColumnProjection(string selectList, string columnName)
    {
        var pattern = $@"(?<!\w)""?{Regex.Escape(columnName)}""?\s*(?:,|AS\b|\z)";
        return Regex.IsMatch(
            selectList,
            pattern,
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
        );
    }

    public static void AssertNoDirectConfirmationColumns(
        string sql,
        IReadOnlyList<string> forbiddenColumns
    )
    {
        var selectList = ExtractSelectListOrFail(sql);
        foreach (var column in forbiddenColumns)
        {
            Assert.False(
                ContainsDirectColumnProjection(selectList, column),
                $"Forbidden direct projection of '{column}' found in SELECT list:\n{selectList}"
            );
        }
    }

    public static void AssertNoRawConfirmationDigest(string sql) =>
        AssertNoDirectConfirmationColumns(sql, DigestOnlyColumns);

    public static void AssertNoRawConfirmationEvidence(string sql) =>
        AssertNoDirectConfirmationColumns(sql, DigestAndSourceMessageIdColumns);
}
