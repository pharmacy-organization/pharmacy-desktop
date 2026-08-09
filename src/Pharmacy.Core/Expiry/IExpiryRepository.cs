using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Expiry;

public interface IExpiryRepository
{
    /// <summary>Batches for the listing, product name attached, optionally narrowed to a status.</summary>
    Task<IReadOnlyList<ExpiryBatchRow>> ListAsync(
        ExpiryStatus? status = null,
        CancellationToken cancellationToken = default);

    /// <summary>Headline counts for the status cards, unfiltered.</summary>
    Task<ExpirySummary> SummaryAsync(CancellationToken cancellationToken = default);

    /// <summary>Set or clear a batch's expiry date.</summary>
    Task SetExpiryAsync(ulong quantityId, DateOnly? expiryDate, CancellationToken cancellationToken = default);
}
