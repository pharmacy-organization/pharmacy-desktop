namespace Pharmacy.Core.Catalog;

/// <summary>
/// Business rules behind the companies screen. As with categories, the web app
/// has no service — <c>CompanyController</c> holds its validation inline — so
/// the rules gather here, where the controller layer does not exist.
/// </summary>
public sealed class CompanyService(ICompanyRepository companies)
{
    /// <summary>The <c>max:255</c> on name — the column is <c>VARCHAR(255)</c>.</summary>
    private const int MaxLength = 255;

    public Task<IReadOnlyList<CompanyRow>> ListAsync(CancellationToken cancellationToken = default) =>
        companies.ListAsync(cancellationToken);

    public async Task<SaveResult> CreateAsync(
        CompanyInput input,
        CancellationToken cancellationToken = default)
    {
        var name = input.Name?.Trim() ?? string.Empty;

        if (Validate(name) is { } error)
        {
            return SaveResult.Invalid("name", error);
        }

        await companies.CreateAsync(new CompanyInput { Name = name }, cancellationToken);

        return SaveResult.Ok();
    }

    public async Task<SaveResult> UpdateAsync(
        ulong id,
        CompanyInput input,
        CancellationToken cancellationToken = default)
    {
        var name = input.Name?.Trim() ?? string.Empty;

        if (Validate(name) is { } error)
        {
            return SaveResult.Invalid("name", error);
        }

        await companies.UpdateAsync(id, new CompanyInput { Name = name }, cancellationToken);

        return SaveResult.Ok();
    }

    /// <summary>
    /// Creates a company for a name typed into a picker, reusing an existing
    /// one whose name matches case-insensitively. Port of
    /// <c>CompanyController::quickStore()</c> — nothing calls it yet, but the
    /// product screen will, and the dedupe rule belongs with the others rather
    /// than being reinvented there.
    /// </summary>
    public async Task<CompanyRow?> QuickCreateAsync(
        string name,
        CancellationToken cancellationToken = default)
    {
        var trimmed = name?.Trim() ?? string.Empty;

        if (Validate(trimmed) is not null)
        {
            return null;
        }

        var existing = await companies.FindByNameAsync(trimmed, cancellationToken);

        if (existing is not null)
        {
            return existing;
        }

        var id = await companies.CreateAsync(new CompanyInput { Name = trimmed }, cancellationToken);

        return new CompanyRow(id, trimmed, 0, 0);
    }

    /// <summary>
    /// Deletes a company, refusing while products still carry it. The check is
    /// re-run here rather than trusting the listing's count: the web app hides
    /// the button *and* re-checks in <c>destroy()</c>, because another till may
    /// have added a product since the page loaded.
    /// </summary>
    public async Task<SaveResult> DeleteAsync(
        ulong id,
        string name,
        CancellationToken cancellationToken = default)
    {
        if (await companies.HasProductsAsync(id, cancellationToken))
        {
            return SaveResult.Invalid(
                "company",
                $"Cannot delete {name} — it has associated products.");
        }

        await companies.DeleteAsync(id, cancellationToken);

        return SaveResult.Ok();
    }

    /// <summary>Port of <c>CompanyController::validateData()</c>: required, max 255.</summary>
    private static string? Validate(string name) => name.Length switch
    {
        0 => "The name field is required.",
        > MaxLength => $"The name may not be greater than {MaxLength} characters.",
        _ => null,
    };
}
