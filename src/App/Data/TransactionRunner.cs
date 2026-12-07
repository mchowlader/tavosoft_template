using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace TavoSoft.App.Data;

/// <summary>
/// Executes explicit PostgreSQL transactions inside EF Core's retry execution strategy,
/// preventing InvalidOperationException when EnableRetryOnFailure is enabled and cleanly resetting ChangeTracker on retry.
/// </summary>
public sealed class TransactionRunner(AppDbContext dbContext)
{
    public Task<TResult> ExecuteAsync<TResult>(
        Func<CancellationToken, Task<TResult>> action,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(action);

        IExecutionStrategy strategy = dbContext.Database.CreateExecutionStrategy();
        return strategy.ExecuteAsync(async ct =>
        {
            await using IDbContextTransaction transaction = await dbContext.Database.BeginTransactionAsync(ct);
            try
            {
                TResult result = await action(ct);
                if (result is Common.Results.Result { IsFailure: true })
                {
                    try
                    {
                        await transaction.RollbackAsync(CancellationToken.None);
                    }
                    catch
                    {
                    }

                    dbContext.ChangeTracker.Clear();
                    return result;
                }

                await transaction.CommitAsync(ct);
                return result;
            }
            catch
            {
                try
                {
                    // Never let a rollback error mask the original transient exception needed by ExecutionStrategy.
                    await transaction.RollbackAsync(CancellationToken.None);
                }
                catch
                {
                    // Intentionally suppressed so the original failure propagates cleanly.
                }

                dbContext.ChangeTracker.Clear();
                throw;
            }
        }, cancellationToken);
    }
}
