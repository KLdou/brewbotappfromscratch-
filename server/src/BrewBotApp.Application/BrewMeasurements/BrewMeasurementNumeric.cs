using System.Globalization;

namespace BrewBotApp.Application.BrewMeasurements;

internal static class BrewMeasurementNumeric
{
    public static bool FitsPostgresNumeric(decimal value, int precision, int scale)
    {
        var absText = Math.Abs(value).ToString(CultureInfo.InvariantCulture);
        var dotIndex = absText.IndexOf('.', StringComparison.Ordinal);
        string intPart;
        string fracPart;
        if (dotIndex < 0)
        {
            intPart = absText;
            fracPart = string.Empty;
        }
        else
        {
            intPart = absText[..dotIndex];
            fracPart = absText[(dotIndex + 1)..].TrimEnd('0');
        }

        intPart = intPart.TrimStart('0');
        return fracPart.Length <= scale && intPart.Length <= precision - scale;
    }

    public static bool FitsNumeric18_6(decimal value) =>
        FitsPostgresNumeric(value, precision: 18, scale: 6);
}
