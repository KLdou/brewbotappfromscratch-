using System.Globalization;
using System.Text;

namespace BrewBotApp.TestSupport.Fixtures.Reads;

public static class DeterministicRowEncoder
{
    public static string EncodeRow(params object?[] fields)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < fields.Length; i++)
        {
            if (i > 0)
            {
                sb.Append('\x1E'); // Record separator
            }

            AppendField(sb, fields[i]);
        }

        return sb.ToString();
    }

    private static void AppendField(StringBuilder sb, object? field)
    {
        switch (field)
        {
            case null:
                sb.Append("-1:");
                break;

            case string s:
                sb.Append(s.Length).Append(':').Append(s);
                break;

            case Guid g:
                var gStr = g.ToString("D");
                sb.Append(gStr.Length).Append(':').Append(gStr);
                break;

            case decimal d:
                var dStr = d.ToString("G29", CultureInfo.InvariantCulture);
                sb.Append(dStr.Length).Append(':').Append(dStr);
                break;

            case int n:
                var nStr = n.ToString(CultureInfo.InvariantCulture);
                sb.Append(nStr.Length).Append(':').Append(nStr);
                break;

            case long l:
                var lStr = l.ToString(CultureInfo.InvariantCulture);
                sb.Append(lStr.Length).Append(':').Append(lStr);
                break;

            case bool b:
                sb.Append("1:").Append(b ? '1' : '0');
                break;

            case DateTimeOffset dto:
                var dtoStr = dto.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
                sb.Append(dtoStr.Length).Append(':').Append(dtoStr);
                break;

            case DateOnly d:
                var dOnlyStr = d.ToString("O", CultureInfo.InvariantCulture);
                sb.Append(dOnlyStr.Length).Append(':').Append(dOnlyStr);
                break;

            case IEnumerable<string> strings:
                var sorted = strings.OrderBy(x => x, StringComparer.Ordinal).ToList();
                sb.Append("ARR:").Append(sorted.Count).Append(':');
                foreach (var item in sorted)
                {
                    sb.Append(item.Length).Append(':').Append(item).Append(';');
                }
                break;

            default:
                var defStr = Convert.ToString(field, CultureInfo.InvariantCulture) ?? "";
                sb.Append(defStr.Length).Append(':').Append(defStr);
                break;
        }
    }
}
