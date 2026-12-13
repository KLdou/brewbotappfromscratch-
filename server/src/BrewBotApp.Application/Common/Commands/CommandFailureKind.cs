namespace BrewBotApp.Application.Common.Commands;

public enum CommandFailureKind
{
    AuthenticationRequired,
    PermissionDenied,
    InvalidRequest,
    InvalidData,
    NotFound,
    Conflict,
}
