using System.Globalization;

namespace BrewBotApp.Application.Communication.Tools.Binding;

internal static class ExactJsonDecimalParser
{
    private const int maxDecimalSignificantDigits = 29;
    private const long maxSafeExponentMagnitude = 1_000_000_000L;

    public static bool IsExactPositiveDecimal(ReadOnlySpan<byte> rawUtf8Number, decimal parsed)
    {
        if (parsed <= 0m)
        {
            return false;
        }

        Span<char> rawDigits = stackalloc char[maxDecimalSignificantDigits];
        if (
            !TryNormalizeUtf8Number(
                rawUtf8Number,
                rawDigits,
                out var rawDigitCount,
                out var rawExponent
            )
        )
        {
            return false;
        }

        Span<char> formattedParsed = stackalloc char[32];
        if (!parsed.TryFormat(formattedParsed, out var written, "G", CultureInfo.InvariantCulture))
        {
            return false;
        }

        Span<char> parsedDigits = stackalloc char[maxDecimalSignificantDigits];
        if (
            !TryNormalizeFormattedDecimal(
                formattedParsed[..written],
                parsedDigits,
                out var parsedDigitCount,
                out var parsedExponent
            )
        )
        {
            return false;
        }

        return rawExponent == parsedExponent
            && rawDigitCount == parsedDigitCount
            && rawDigits[..rawDigitCount].SequenceEqual(parsedDigits[..parsedDigitCount]);
    }

    private static bool TryNormalizeUtf8Number(
        ReadOnlySpan<byte> rawUtf8Number,
        Span<char> significantDigits,
        out int significantCount,
        out long exponent
    )
    {
        significantCount = 0;
        exponent = 0;

        if (rawUtf8Number.IsEmpty || rawUtf8Number[0] == (byte)'-')
        {
            return false;
        }

        var index = 0;
        var seenDecimalPoint = false;
        long intTrailingZeros = 0;
        long fracPendingZeros = 0;

        while (index < rawUtf8Number.Length)
        {
            var b = rawUtf8Number[index];
            if (b >= (byte)'0' && b <= (byte)'9')
            {
                if (!seenDecimalPoint)
                {
                    if (significantCount == 0 && b == (byte)'0')
                    {
                        index++;
                        continue;
                    }

                    if (b == (byte)'0')
                    {
                        intTrailingZeros++;
                    }
                    else
                    {
                        if (
                            !TryAppendZerosAndDigit(
                                significantDigits,
                                ref significantCount,
                                intTrailingZeros,
                                (char)b
                            )
                        )
                        {
                            return false;
                        }

                        intTrailingZeros = 0;
                    }
                }
                else
                {
                    if (significantCount == 0)
                    {
                        exponent--;
                        if (b != (byte)'0')
                        {
                            significantDigits[0] = (char)b;
                            significantCount = 1;
                        }
                    }
                    else if (b == (byte)'0')
                    {
                        fracPendingZeros++;
                    }
                    else
                    {
                        var zerosToCommit = intTrailingZeros + fracPendingZeros;
                        if (
                            !TryAppendZerosAndDigit(
                                significantDigits,
                                ref significantCount,
                                zerosToCommit,
                                (char)b
                            )
                        )
                        {
                            return false;
                        }

                        exponent -= fracPendingZeros + 1;
                        intTrailingZeros = 0;
                        fracPendingZeros = 0;
                    }
                }

                index++;
            }
            else if (b == (byte)'.' && !seenDecimalPoint)
            {
                seenDecimalPoint = true;
                index++;
            }
            else if (b == (byte)'e' || b == (byte)'E')
            {
                index++;
                break;
            }
            else
            {
                return false;
            }
        }

        if (significantCount == 0)
        {
            return false;
        }

        exponent += intTrailingZeros;

        if (index < rawUtf8Number.Length)
        {
            if (!TryParseBoundedExponent(rawUtf8Number[index..], out var parsedExponent))
            {
                return false;
            }

            exponent += parsedExponent;
        }

        return true;
    }

    private static bool TryNormalizeFormattedDecimal(
        ReadOnlySpan<char> formatted,
        Span<char> significantDigits,
        out int significantCount,
        out long exponent
    )
    {
        significantCount = 0;
        exponent = 0;

        var seenDecimalPoint = false;
        long intTrailingZeros = 0;
        long fracPendingZeros = 0;

        for (var i = 0; i < formatted.Length; i++)
        {
            var ch = formatted[i];
            if (ch >= '0' && ch <= '9')
            {
                if (!seenDecimalPoint)
                {
                    if (significantCount == 0 && ch == '0')
                    {
                        continue;
                    }

                    if (ch == '0')
                    {
                        intTrailingZeros++;
                    }
                    else
                    {
                        if (
                            !TryAppendZerosAndDigit(
                                significantDigits,
                                ref significantCount,
                                intTrailingZeros,
                                ch
                            )
                        )
                        {
                            return false;
                        }

                        intTrailingZeros = 0;
                    }
                }
                else
                {
                    if (significantCount == 0)
                    {
                        exponent--;
                        if (ch != '0')
                        {
                            significantDigits[0] = ch;
                            significantCount = 1;
                        }
                    }
                    else if (ch == '0')
                    {
                        fracPendingZeros++;
                    }
                    else
                    {
                        var zerosToCommit = intTrailingZeros + fracPendingZeros;
                        if (
                            !TryAppendZerosAndDigit(
                                significantDigits,
                                ref significantCount,
                                zerosToCommit,
                                ch
                            )
                        )
                        {
                            return false;
                        }

                        exponent -= fracPendingZeros + 1;
                        intTrailingZeros = 0;
                        fracPendingZeros = 0;
                    }
                }
            }
            else if (ch == '.' && !seenDecimalPoint)
            {
                seenDecimalPoint = true;
            }
            else
            {
                return false;
            }
        }

        if (significantCount == 0)
        {
            return false;
        }

        exponent += intTrailingZeros;
        return true;
    }

    private static bool TryAppendZerosAndDigit(
        Span<char> significantDigits,
        ref int significantCount,
        long zeroCount,
        char digit
    )
    {
        if (zeroCount > maxDecimalSignificantDigits - significantCount - 1)
        {
            return false;
        }

        for (var i = 0; i < zeroCount; i++)
        {
            significantDigits[significantCount++] = '0';
        }

        significantDigits[significantCount++] = digit;
        return true;
    }

    private static bool TryParseBoundedExponent(ReadOnlySpan<byte> exponentSpan, out long value)
    {
        value = 0;
        if (exponentSpan.IsEmpty)
        {
            return false;
        }

        var index = 0;
        var negative = false;
        if (exponentSpan[0] == (byte)'-')
        {
            negative = true;
            index++;
        }
        else if (exponentSpan[0] == (byte)'+')
        {
            index++;
        }

        if (index >= exponentSpan.Length)
        {
            return false;
        }

        long magnitude = 0;
        for (; index < exponentSpan.Length; index++)
        {
            var b = exponentSpan[index];
            if (b < (byte)'0' || b > (byte)'9')
            {
                return false;
            }

            magnitude = (magnitude * 10) + (b - (byte)'0');
            if (magnitude > maxSafeExponentMagnitude)
            {
                return false;
            }
        }

        value = negative ? -magnitude : magnitude;
        return true;
    }
}
