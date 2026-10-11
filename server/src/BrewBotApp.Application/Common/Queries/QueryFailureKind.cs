namespace BrewBotApp.Application.Common.Queries;

public enum QueryFailureKind
{
    AuthenticationRequired,
    PermissionDenied,
    InvalidRequest,
    InvalidData,
    NotFound,
}
