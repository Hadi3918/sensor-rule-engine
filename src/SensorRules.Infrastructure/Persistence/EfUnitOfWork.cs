using SensorRules.Application.Ports;

namespace SensorRules.Infrastructure.Persistence;

/// <summary>Wraps a processing run in one database transaction; a failure part-way leaves storage untouched.</summary>
public sealed class EfUnitOfWork(SensorRulesDbContext db) : IUnitOfWork
{
    public async Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(work);

        var transaction = await db.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            await work(cancellationToken).ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
