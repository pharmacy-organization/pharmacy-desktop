namespace Pharmacy.Core.Enums;

/// <summary>
/// Port of the web app's <c>App\Enums\ExpiryStatus</c> — the expiry state of a
/// stock batch, derived from its expiry date relative to today.
/// </summary>
public enum ExpiryStatus
{
    Expired,
    ExpiringSoon,
    Ok,
    Unset,
}

public static class ExpiryStatuses
{
    /// <summary>A batch with an expiry date within this many days counts as "expiring soon".</summary>
    public const int SoonDays = 90;

    /// <summary>Resolve the status of a batch given its expiry date (null = never set).</summary>
    public static ExpiryStatus ForDate(DateOnly? expiry)
    {
        if (expiry is not { } date)
        {
            return ExpiryStatus.Unset;
        }

        var today = DateOnly.FromDateTime(DateTime.Now);

        if (date < today)
        {
            return ExpiryStatus.Expired;
        }

        if (date <= today.AddDays(SoonDays))
        {
            return ExpiryStatus.ExpiringSoon;
        }

        return ExpiryStatus.Ok;
    }

    public static string Label(this ExpiryStatus status) => status switch
    {
        ExpiryStatus.Expired => "Expired",
        ExpiryStatus.ExpiringSoon => "Expiring soon",
        ExpiryStatus.Ok => "In date",
        ExpiryStatus.Unset => "No expiry set",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };

    /// <summary>
    /// Theme.Tables.axaml <c>Border.tag</c> class suffix for this status's
    /// pill. Expiring-soon and in-date reuse the order-status palette
    /// (<c>hold</c>/<c>done</c>) because the web's inline hex for those two
    /// happens to match exactly; expired and unset get their own variants
    /// since the web's hex differs from every existing tag colour.
    /// </summary>
    public static string TagClass(this ExpiryStatus status) => status switch
    {
        ExpiryStatus.Expired => "exp-expired",
        ExpiryStatus.ExpiringSoon => "hold",
        ExpiryStatus.Ok => "done",
        ExpiryStatus.Unset => "exp-unset",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null),
    };
}
