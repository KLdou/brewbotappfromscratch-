namespace BrewBotApp.Application.Common.Commands;

public enum CommandFailureKind
{
    AuthenticationRequired,
    InvalidRequest,
    InvalidData,
    NotFound,
    Conflict,
}
