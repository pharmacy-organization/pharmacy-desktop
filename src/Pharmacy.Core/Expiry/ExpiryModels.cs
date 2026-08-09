using Pharmacy.Core.Enums;

namespace Pharmacy.Core.Expiry;

/// <summary>One stock batch row on the Expiry Management listing.</summary>
public sealed record ExpiryBatchRow(
    ulong Id,
    string ProductName,
    int Remaining,
    DateOnly? ExpiryDate,
    ExpiryStatus Status);

/// <summary>Headline counts for the four status cards.</summary>
public sealed record ExpirySummary(
    int Expired,
    int ExpiringSoon,
    int Ok,
    int Unset);
