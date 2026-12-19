using BrewBotApp.Application.BrewMeasurements.Models.Results;
using BrewBotApp.Application.Common.Commands;

namespace BrewBotApp.Application.BrewMeasurements;

public interface IBrewActualResultCalculator
{
    CommandResult<BrewActualResultSnapshot> Calculate(BrewActualResultFacts facts);
}
