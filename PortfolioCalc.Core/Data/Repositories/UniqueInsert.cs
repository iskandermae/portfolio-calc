using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace PortfolioCalc.Core.Data.Repositories;

/// <summary>Insert for rows keyed by a natural unique index (pair/date, security/date, ...)
/// that can be filled concurrently by two lookups of the same key — the loser of the race
/// gets the winner's row instead of a unique-constraint crash. See doc/decisions.md.</summary>
internal static class UniqueInsert
{
    private const int SqliteConstraintUnique = 2067;

    public static async Task<T> AddOrGetExistingAsync<T>(
        PortfolioDbContext context, ILogger? logger, T entity, Func<Task<T?>> getExisting) where T : class
    {
        context.Add(entity);
        try
        {
            await context.SaveChangesAsync();
            return entity;
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteExtendedErrorCode: SqliteConstraintUnique })
        {
            // The failed entity would otherwise stay tracked as Added and fail every later SaveChanges.
            context.Entry(entity).State = EntityState.Detached;
            var existing = await getExisting();
            if (existing is null)
            {
                logger?.LogError(ex, "Unique constraint violated inserting {Entity}, but no existing row was found", typeof(T).Name);
                throw new InvalidOperationException(
                    $"Unique constraint violated inserting {typeof(T).Name}, but no existing row was found.", ex);
            }

            logger?.LogWarning(
                ex, "Duplicate {Entity} insert (concurrent lookup of the same key); using the row already stored: {@Existing}",
                typeof(T).Name, existing);
            return existing;
        }
    }
}
