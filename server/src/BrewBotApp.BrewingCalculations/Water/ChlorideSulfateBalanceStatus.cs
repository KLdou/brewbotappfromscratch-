namespace BrewBotApp.BrewingCalculations.Water;

public enum ChlorideSulfateBalanceStatus
{
    Unknown = 0,
    MatchesPreference = 1,
    TooMalty = 2,
    TooHoppy = 3,
    UndefinedZeroChloride = 4,
    NoPreference = 5,
}
