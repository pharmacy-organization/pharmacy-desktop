namespace Pharmacy.Core.Catalog;

/// <summary>
/// Business rules behind the formulas screen. As with the other two lookups,
/// the web app keeps its validation inline in the controller
/// (<c>FormulaController::validateData()</c>); it gathers here instead.
///
/// No delete — see <see cref="IFormulaRepository"/>.
/// </summary>
public sealed class FormulaService(IFormulaRepository formulas)
{
    /// <summary>The <c>max:255</c> on name — the column is <c>VARCHAR(255)</c>.</summary>
    private const int MaxLength = 255;

    public Task<IReadOnlyList<FormulaRow>> ListAsync(CancellationToken cancellationToken = default) =>
        formulas.ListAsync(cancellationToken);

    public async Task<SaveResult> CreateAsync(
        FormulaInput input,
        CancellationToken cancellationToken = default)
    {
        var name = input.Name?.Trim() ?? string.Empty;

        if (await ValidateAsync(name, ignoreId: null, cancellationToken) is { } error)
        {
            return SaveResult.Invalid("name", error);
        }

        await formulas.CreateAsync(new FormulaInput { Name = name }, cancellationToken);

        return SaveResult.Ok();
    }

    public async Task<SaveResult> UpdateAsync(
        ulong id,
        FormulaInput input,
        CancellationToken cancellationToken = default)
    {
        var name = input.Name?.Trim() ?? string.Empty;

        if (await ValidateAsync(name, id, cancellationToken) is { } error)
        {
            return SaveResult.Invalid("name", error);
        }

        await formulas.UpdateAsync(id, new FormulaInput { Name = name }, cancellationToken);

        return SaveResult.Ok();
    }

    /// <summary>
    /// Creates a formula for a name typed into a picker, reusing an existing one
    /// whose name matches rather than tripping the unique index. Port of
    /// <c>FormulaController::quickStore()</c> — note it deliberately skips the
    /// uniqueness *rule* and resolves the collision instead. Nothing calls this
    /// yet; the product screen will.
    /// </summary>
    public async Task<FormulaRow?> QuickCreateAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        var trimmed = name?.Trim() ?? string.Empty;

        if (Length(trimmed) is not null)
        {
            return null;
        }

        var existing = await formulas.FindByNameAsync(trimmed, cancellationToken);

        if (existing is not null)
        {
            return existing;
        }

        var id = await formulas.CreateAsync(new FormulaInput { Name = trimmed }, cancellationToken);

        return new FormulaRow(id, trimmed, 0);
    }

    /// <summary>Port of <c>FormulaController::validateData()</c>: required, max 255, unique.</summary>
    private async Task<string?> ValidateAsync(
        string name,
        ulong? ignoreId,
        CancellationToken cancellationToken)
    {
        if (Length(name) is { } error)
        {
            return error;
        }

        return await formulas.NameExistsAsync(name, ignoreId, cancellationToken)
            ? "The name has already been taken."
            : null;
    }

    private static string? Length(string name) => name.Length switch
    {
        0 => "The name field is required.",
        > MaxLength => $"The name may not be greater than {MaxLength} characters.",
        _ => null,
    };
}
