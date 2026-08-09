namespace Pharmacy.Core;

/// <summary>
/// Outcome of a write a service performed on the user's behalf — a save, or a
/// delete that can be refused. Field errors are keyed by the same names the
/// web validators use (<c>name</c>, <c>slug</c>, …) so the two sides' messages
/// read alike; a refusal that belongs to no single field uses a key of its own
/// and is shown through <see cref="Message"/>.
///
/// Follows the <c>AuthResult</c> shape rather than throwing: a failed
/// validation is an expected answer, not an exception.
/// </summary>
public sealed record SaveResult(bool Succeeded, IReadOnlyDictionary<string, string> Errors)
{
    private static readonly IReadOnlyDictionary<string, string> None =
        new Dictionary<string, string>();

    public static SaveResult Ok() => new(true, None);

    public static SaveResult Invalid(string field, string message) =>
        new(false, new Dictionary<string, string> { [field] = message });

    public static SaveResult Invalid(IReadOnlyDictionary<string, string> errors) =>
        new(false, errors);

    /// <summary>The message for one field, or null when that field is fine.</summary>
    public string? this[string field] => Errors.TryGetValue(field, out var message) ? message : null;

    /// <summary>
    /// Any one message, for showing in a banner when the screen has no field to
    /// hang it on — the twin of the web app's <c>session('error')</c> flash.
    /// </summary>
    public string? Message => Errors.Values.FirstOrDefault();
}
