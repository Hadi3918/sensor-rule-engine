using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Repositories;

/// <summary>Persisted rule results, one per (reading, applicable rule).</summary>
public interface IRuleEvaluationRepository
{
    /// <summary>Replaces every stored result of <paramref name="series"/> with <paramref name="evaluations"/>.</summary>
    Task ReplaceForSeriesAsync(SeriesKey series, IReadOnlyCollection<RuleEvaluation> evaluations, CancellationToken cancellationToken = default);

    Task<int> CountAsync(CancellationToken cancellationToken = default);
}