namespace BrewBotApp.Application.Common.Queries;

public sealed class QueryResult<T>
    where T : class
{
    private QueryResult(T value)
    {
        Value = value;
    }

    private QueryResult(QueryError error)
    {
        Error = error;
    }

    public T? Value { get; }
    public QueryError? Error { get; }
    public bool IsSuccess => Error is null;

    public static QueryResult<T> Success(T value) =>
        new(value ?? throw new ArgumentNullException(nameof(value)));

    public static QueryResult<T> Failure(QueryError error) =>
        new(error ?? throw new ArgumentNullException(nameof(error)));
}
