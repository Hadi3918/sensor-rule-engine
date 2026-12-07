namespace SensorRules.Application.Common;

/// <summary>
/// The outcome of a request that validates its input: either a value, or every validation error keyed by the
/// request parameter at fault. Hosts translate errors into their own format (e.g. HTTP 400 ProblemDetails).
/// </summary>
public sealed class Result<T>
{
    private readonly T? _value;

    internal Result(T value)
    {
        _value = value;
        Errors = new Dictionary<string, string[]>();
    }

    internal Result(string title, IReadOnlyDictionary<string, string[]> errors)
    {
        ErrorTitle = title;
        Errors = errors;
    }

    public bool IsSuccess => DetermineIsSuccess();

    private bool DetermineIsSuccess()
    {
        return Errors.Count == 0;
    }

    /// <exception cref="InvalidOperationException">The request was invalid.</exception>
    public T Value => GetValue();

    private T GetValue()
    {
        return IsSuccess ? _value! : throw new InvalidOperationException($"{ErrorTitle}: the request was invalid.");
    }

    /// <summary>Summary of the failure, e.g. "Invalid aggregation request"; <c>null</c> on success.</summary>
    public string? ErrorTitle { get; }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
}