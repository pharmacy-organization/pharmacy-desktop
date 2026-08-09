using Microsoft.EntityFrameworkCore;
using Pharmacy.Data.Context;

namespace Pharmacy.Data;

/// <summary>
/// Runs a unit of work inside one transaction, under EF's execution strategy.
///
/// The connection is registered with <c>EnableRetryOnFailure</c>
/// (see <see cref="DependencyInjection.AddPharmacyData"/>), which makes the
/// retrying execution strategy the owner of every retry. A transaction opened
/// by hand outside that strategy makes the first <c>SaveChanges</c> throw
/// <em>"The configured execution strategy … does not support user-initiated
/// transactions"</em>, because the strategy cannot replay work it did not
/// start. Multi-statement writes therefore have to go through here.
///
/// Each attempt gets its own <see cref="PharmacyDbContext"/>: a retry replays
/// the whole body, and a context carried over from the failed attempt would
/// still be tracking its inserts and re-apply them.
/// </summary>
internal static class Transactional
{
    public static async Task<T> RunAsync<T>(
        IDbContextFactory<PharmacyDbContext> contextFactory,
        Func<PharmacyDbContext, CancellationToken, Task<T>> body,
        CancellationToken cancellationToken = default)
    {
        // The strategy is a property of the provider, not of this context, so
        // a throwaway one is enough to reach it.
        await using var probe = await contextFactory.CreateDbContextAsync(cancellationToken);
        var strategy = probe.Database.CreateExecutionStrategy();

        return await strategy.ExecuteAsync(async () =>
        {
            await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

            var result = await body(db, cancellationToken);

            // Committed even when the body refused the write: a body that
            // refuses saves nothing, so this closes an empty transaction.
            await transaction.CommitAsync(cancellationToken);

            return result;
        });
    }

    /// <summary>Overload for a body with nothing to hand back.</summary>
    public static Task RunAsync(
        IDbContextFactory<PharmacyDbContext> contextFactory,
        Func<PharmacyDbContext, CancellationToken, Task> body,
        CancellationToken cancellationToken = default) =>
        RunAsync<object?>(
            contextFactory,
            async (db, token) =>
            {
                await body(db, token);

                return null;
            },
            cancellationToken);
}
