using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Repositories;

/// <summary>Persisted alerts, keyed by their deterministic <see cref="AlertId"/>.</summary>
public interface IAlertRepository
{
    /// <summary>
    /// Makes the stored alerts of <paramref name="series"/> equal to <paramref name="alerts"/>: unknown ids are
    /// inserted, known ids updated in place, and alerts that no longer exist removed.
    /// </summary>
    Task<AlertChanges> ReplaceForSeriesAsync(SeriesKey series, IReadOnlyCollection<Alert> alerts, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Alert>> GetAllAsync(CancellationToken cancellationToken = default);

    /// <summary>Alerts matching every given filter, ordered by start time.</summary>
    Task<IReadOnlyList<Alert>> FindAsync(AlertFilter filter, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);
}

public sealed record AlertFilter(string? DeviceId = null, string? Metric = null, string? RuleId = null);

/// <param name="Raised">Alerts that did not exist before.</param>
/// <param name="Updated">Existing alerts whose content changed (e.g. a late reading extended them).</param>
/// <param name="Unchanged">Existing alerts that stayed identical.</param>
/// <param name="Removed">Stored alerts that no longer follow from the data and rules.</param>
public sealed record AlertChanges(IReadOnlyList<Alert> Raised, IReadOnlyList<Alert> Updated, int Unchanged, int Removed)
{
    public static AlertChanges None { get; } = new([], [], 0, 0);

    public AlertChanges Combine(AlertChanges other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return new([.. Raised, .. other.Raised], [.. Updated, .. other.Updated], Unchanged + other.Unchanged, Removed + other.Removed);
    }
}