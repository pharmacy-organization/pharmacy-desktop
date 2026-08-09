using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Expiry;

/// <summary>Port of <c>App\Services\ExpiryService</c>.</summary>
public sealed class ExpiryService(IExpiryRepository repository)
{
    public Task<IReadOnlyList<ExpiryBatchRow>> ListAsync(
        ExpiryStatus? status = null,
        CancellationToken cancellationToken = default) =>
        repository.ListAsync(status, cancellationToken);

    public Task<ExpirySummary> SummaryAsync(CancellationToken cancellationToken = default) =>
        repository.SummaryAsync(cancellationToken);

    public Task SetExpiryAsync(
        ulong quantityId,
        DateOnly? expiryDate,
        CancellationToken cancellationToken = default) =>
        repository.SetExpiryAsync(quantityId, expiryDate, cancellationToken);
}
