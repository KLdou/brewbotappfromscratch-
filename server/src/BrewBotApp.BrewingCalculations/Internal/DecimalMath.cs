using System;

namespace BrewBotApp.BrewingCalculations.Internal;

internal static class DecimalMath
{
    private const double maxSafeDecimalMagnitude = 1e27d;

    public static decimal Round(decimal value, int decimals)
    {
        return Math.Round(value, decimals, MidpointRounding.AwayFromZero);
    }

    public static TimeSpan SecondsToTimeSpan(decimal seconds)
    {
        decimal ticksDecimal = Round(seconds * TimeSpan.TicksPerSecond, 0);
        long ticks = (long)ticksDecimal;
        return TimeSpan.FromTicks(ticks);
    }

    public static bool TryPow(decimal baseValue, double exponent, out decimal result)
    {
        double raw = Math.Pow((double)baseValue, exponent);
        return TryFromDouble(raw, out result);
    }

    public static bool TryExp(double exponent, out decimal result)
    {
        double raw = Math.Exp(exponent);
        return TryFromDouble(raw, out result);
    }

    public static bool TryLog(decimal value, out decimal result)
    {
        if (value <= 0m)
        {
            result = 0m;
            return false;
        }

        double raw = Math.Log((double)value);
        return TryFromDouble(raw, out result);
    }

    public static bool TrySqrt(decimal value, out decimal result)
    {
        if (value < 0m)
        {
            result = 0m;
            return false;
        }

        double raw = Math.Sqrt((double)value);
        return TryFromDouble(raw, out result);
    }

    public static bool TryTanh(double value, out decimal result)
    {
        double raw = Math.Tanh(value);
        return TryFromDouble(raw, out result);
    }

    private static bool TryFromDouble(double value, out decimal result)
    {
        if (
            double.IsNaN(value)
            || double.IsInfinity(value)
            || Math.Abs(value) > maxSafeDecimalMagnitude
        )
        {
            result = 0m;
            return false;
        }

        result = (decimal)value;
        return true;
    }
}
