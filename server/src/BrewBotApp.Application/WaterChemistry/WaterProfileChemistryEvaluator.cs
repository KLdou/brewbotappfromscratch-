using BrewBotApp.BrewingCalculations.Water;

namespace BrewBotApp.Application.WaterChemistry;

public static class WaterProfileChemistryEvaluator
{
    public static (
        WaterSourceStatus ChemistryStatus,
        IReadOnlyList<string> KnownIons,
        IReadOnlyList<string> UnknownIons,
        bool IsPhKnown
    ) Evaluate(
        decimal? caPpm,
        decimal? mgPpm,
        decimal? naPpm,
        decimal? clPpm,
        decimal? so4Ppm,
        decimal? hco3Ppm,
        decimal? ph
    )
    {
        List<string> known = new(6);
        List<string> unknown = new(6);

        ClassifyIon("Ca", caPpm, known, unknown);
        ClassifyIon("Mg", mgPpm, known, unknown);
        ClassifyIon("Na", naPpm, known, unknown);
        ClassifyIon("Cl", clPpm, known, unknown);
        ClassifyIon("SO4", so4Ppm, known, unknown);
        ClassifyIon("HCO3", hco3Ppm, known, unknown);

        var status = known.Count switch
        {
            0 => WaterSourceStatus.UnknownSource,
            6 => WaterSourceStatus.Known,
            _ => WaterSourceStatus.PartialSource,
        };

        return (status, known, unknown, ph.HasValue);
    }

    public static WaterProfile ToCalculatorProfile(
        decimal? caPpm,
        decimal? mgPpm,
        decimal? naPpm,
        decimal? clPpm,
        decimal? so4Ppm,
        decimal? hco3Ppm,
        decimal? ph
    ) => new(caPpm, mgPpm, naPpm, clPpm, so4Ppm, hco3Ppm, ph);

    private static void ClassifyIon(
        string ionName,
        decimal? value,
        List<string> known,
        List<string> unknown
    )
    {
        if (value.HasValue)
        {
            known.Add(ionName);
        }
        else
        {
            unknown.Add(ionName);
        }
    }
}
