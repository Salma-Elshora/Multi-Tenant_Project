namespace Resturanto.Business.Results;

/// <summary>
/// Small result object used by services instead of throwing exceptions
/// for expected business failures (duplicate email, invalid state ...).
/// Controllers translate it into a message or a redirect.
/// </summary>
public sealed class Result
{
    public bool Succeeded { get; private init; }
    public string? Error { get; private init; }

    public static Result Success() => new() { Succeeded = true };
    public static Result Failure(string error) => new() { Succeeded = false, Error = error };
}

public sealed class Result<T>
{
    public bool Succeeded { get; private init; }
    public string? Error { get; private init; }
    public T? Value { get; private init; }

    public static Result<T> Success(T value) => new() { Succeeded = true, Value = value };
    public static Result<T> Failure(string error) => new() { Succeeded = false, Error = error };
}