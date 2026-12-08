using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.Equipment;

public static class EquipmentVolumeBounds
{
    public static CommandError? Validate(
        decimal? capacityMl,
        decimal? workingMinMl,
        decimal? workingRecommendedMl,
        decimal? workingMaxMl,
        decimal? fermentationMaxMl
    )
    {
        if (
            workingMinMl.HasValue
            && workingMaxMl.HasValue
            && workingMinMl.Value > workingMaxMl.Value
        )
        {
            return new CommandError(CommandFailureKind.InvalidRequest, "WorkingMinMl");
        }

        if (
            workingMinMl.HasValue
            && workingRecommendedMl.HasValue
            && workingMinMl.Value > workingRecommendedMl.Value
        )
        {
            return new CommandError(CommandFailureKind.InvalidRequest, "WorkingMinMl");
        }

        if (
            workingRecommendedMl.HasValue
            && workingMaxMl.HasValue
            && workingRecommendedMl.Value > workingMaxMl.Value
        )
        {
            return new CommandError(CommandFailureKind.InvalidRequest, "WorkingRecommendedMl");
        }

        if (capacityMl.HasValue)
        {
            if (workingMinMl.HasValue && workingMinMl.Value > capacityMl.Value)
            {
                return new CommandError(CommandFailureKind.InvalidRequest, "WorkingMinMl");
            }

            if (workingRecommendedMl.HasValue && workingRecommendedMl.Value > capacityMl.Value)
            {
                return new CommandError(CommandFailureKind.InvalidRequest, "WorkingRecommendedMl");
            }

            if (workingMaxMl.HasValue && workingMaxMl.Value > capacityMl.Value)
            {
                return new CommandError(CommandFailureKind.InvalidRequest, "WorkingMaxMl");
            }

            if (fermentationMaxMl.HasValue && fermentationMaxMl.Value > capacityMl.Value)
            {
                return new CommandError(CommandFailureKind.InvalidRequest, "FermentationMaxMl");
            }
        }

        return null;
    }
}
