namespace BrewBotApp.Application.Equipment.Models.Results;

public enum EquipmentMatchSuitability
{
    Suitable = 0,
    SuitableWithWarnings = 1,
    ExceedsLimits = 2,
    Unserviceable = 3,
}
