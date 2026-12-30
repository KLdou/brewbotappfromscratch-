using System.Globalization;
using System.Text;

namespace BrewBotApp.Infrastructure.Telegram;

/// <summary>
/// Normalizes untrusted display strings into single-line plain text without controls, bidi overrides, or broken Unicode.
/// </summary>
internal static class TelegramSlashReplyTextNormalizer
{
    public static string NormalizeSingleLine(string? value, string fallback)
    {
        if (string.IsNullOrEmpty(value))
        {
            return fallback;
        }

        var builder = new StringBuilder(value.Length);
        var pendingSpace = false;

        for (var i = 0; i < value.Length; i++)
        {
            var ch = value[i];
            if (char.IsHighSurrogate(ch))
            {
                if (i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
                {
                    var low = value[i + 1];
                    i++;
                    var rune = new Rune(ch, low);
                    var category = Rune.GetUnicodeCategory(rune);

                    if (
                        category
                        is UnicodeCategory.SpaceSeparator
                            or UnicodeCategory.LineSeparator
                            or UnicodeCategory.ParagraphSeparator
                    )
                    {
                        pendingSpace = builder.Length > 0;
                    }
                    else if (category is not (UnicodeCategory.Control or UnicodeCategory.Format))
                    {
                        FlushSpace(builder, ref pendingSpace);
                        builder.Append(ch);
                        builder.Append(low);
                    }
                }
                else
                {
                    FlushSpace(builder, ref pendingSpace);
                    builder.Append(Rune.ReplacementChar);
                }

                continue;
            }

            if (char.IsLowSurrogate(ch))
            {
                FlushSpace(builder, ref pendingSpace);
                builder.Append(Rune.ReplacementChar);
                continue;
            }

            if (IsLineOrTabWhitespace(ch))
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            var bmpCategory = Rune.GetUnicodeCategory(new Rune(ch));
            if (
                bmpCategory
                is UnicodeCategory.SpaceSeparator
                    or UnicodeCategory.LineSeparator
                    or UnicodeCategory.ParagraphSeparator
            )
            {
                pendingSpace = builder.Length > 0;
            }
            else if (bmpCategory is not (UnicodeCategory.Control or UnicodeCategory.Format))
            {
                FlushSpace(builder, ref pendingSpace);
                builder.Append(ch);
            }
        }

        return builder.Length == 0 ? fallback : builder.ToString();
    }

    private static bool IsLineOrTabWhitespace(char ch) =>
        ch is '\r' or '\n' or '\v' or '\f' or '\t' or '\u0085' or '\u2028' or '\u2029';

    private static void FlushSpace(StringBuilder builder, ref bool pendingSpace)
    {
        if (pendingSpace)
        {
            builder.Append(' ');
            pendingSpace = false;
        }
    }
}
