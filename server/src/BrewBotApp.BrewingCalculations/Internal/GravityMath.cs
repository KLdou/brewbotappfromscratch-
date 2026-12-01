using System;
using BrewBotApp.BrewingCalculations.Common;

namespace BrewBotApp.BrewingCalculations.Internal;

internal static class GravityMath
{
    public static readonly FormulaMetadata BrixToSgFormula = new(
        "brix_to_sg_lincoln",
        "1.0.0",
        "Lincoln / Brewer's Friend approximation to ASBC 20C/20C tables",
        "Unfermented sucrose/wort °Brix to Specific Gravity"
    );

    public static readonly FormulaMetadata PlatoToSgFormula = new(
        "plato_to_sg_lincoln",
        "1.0.0",
        "Lincoln / Brewer's Friend approximation to ASBC 20C/20C tables",
        "°Plato to Specific Gravity"
    );

    public static readonly FormulaMetadata SgToPlatoFormula = new(
        "sg_to_plato_asbc",
        "1.0.0",
        "ASBC Methods of Analysis (Beer-4 cubic polynomial)",
        "Specific Gravity to °Plato"
    );

    public static readonly FormulaMetadata SgToBrixFormula = new(
        "sg_to_brix_poly",
        "1.0.0",
        "Brewer's Friend / Sean Terrill (2011) cubic polynomial",
        "Specific Gravity to °Brix"
    );

    public static readonly FormulaMetadata BallingAbvFormula = new(
        "asbc_balling_abv",
        "1.0.0",
        "Balling (1843) / ASBC Beer-6",
        "Real extract and ABV% from OG and FG"
    );

    public static decimal ExtractToSg(decimal extractDegrees)
    {
        if (extractDegrees == 0m)
        {
            return 1.0m;
        }

        decimal denominator = 258.6m - ((extractDegrees / 258.2m) * 227.1m);
        return 1.0m + (extractDegrees / denominator);
    }

    public static decimal SgToPlato(decimal sg)
    {
        if (sg == 1.0m)
        {
            return 0m;
        }

        decimal sg2 = sg * sg;
        decimal sg3 = sg2 * sg;
        return -616.868m + (1111.14m * sg) - (630.272m * sg2) + (135.997m * sg3);
    }

    public static decimal SgToBrix(decimal sg)
    {
        if (sg == 1.0m)
        {
            return 0m;
        }

        return (((((182.4601m * sg) - 775.6821m) * sg) + 1262.7794m) * sg) - 669.5622m;
    }

    public static bool TrySolvePlatoFromExtractAndVolume(
        decimal extractG,
        decimal volumeMl,
        out decimal plato
    )
    {
        if (extractG == 0m)
        {
            plato = 0m;
            return true;
        }

        if (extractG < 0m || volumeMl <= 0m)
        {
            plato = 0m;
            return false;
        }

        // Solve V * SG(P) * (P / 100) = extractG using Newton-Raphson with exact Lincoln derivative.
        decimal k = 227.1m / 258.2m;
        decimal p = (extractG / volumeMl) * 100m;
        if (p > 45m)
        {
            p = 45m;
        }

        for (int i = 0; i < 30; i++)
        {
            decimal denominator = 258.6m - (k * p);
            if (denominator <= 1m)
            {
                plato = 0m;
                return false;
            }

            decimal sg = 1.0m + (p / denominator);
            decimal f = (volumeMl * sg * (p / 100m)) - extractG;
            if (Math.Abs(f) < 0.00000001m)
            {
                plato = p;
                return true;
            }

            decimal dSgDp = 258.6m / (denominator * denominator);
            decimal dFDp = (volumeMl / 100m) * (sg + (p * dSgDp));
            if (dFDp <= 0m)
            {
                plato = 0m;
                return false;
            }

            decimal nextP = p - (f / dFDp);
            if (nextP < 0m)
            {
                nextP = 0m;
            }

            if (nextP > 60m)
            {
                plato = 0m;
                return false;
            }

            if (Math.Abs(nextP - p) < 0.0000000001m)
            {
                plato = nextP;
                return true;
            }

            p = nextP;
        }

        plato = p;
        return true;
    }

    public static decimal CalculateRealExtractPlato(
        decimal originalExtractPlato,
        decimal apparentExtractPlato
    )
    {
        return (0.1808m * originalExtractPlato) + (0.8192m * apparentExtractPlato);
    }

    public static decimal CalculateAbwPercent(
        decimal originalExtractPlato,
        decimal realExtractPlato
    )
    {
        decimal denominator = 2.0665m - (0.010665m * originalExtractPlato);
        return (originalExtractPlato - realExtractPlato) / denominator;
    }

    public static decimal CalculateAbvPercent(decimal abwPercent, decimal finalGravitySg)
    {
        return abwPercent * (finalGravitySg / 0.7907m);
    }
}
