using SensorRules.Domain.Entities;
using SensorRules.Domain.ValueObjects;

namespace SensorRules.Domain.Repositories;

public interface IProcessingRunRepository
{
    Task<ProcessingRun?> GetLastAsync(CancellationToken cancellationToken = default);

    Task AddAsync(ProcessingRun run, CancellationToken cancellationToken = default);
}