namespace Pharmacy.Core.Catalog;

/// <summary>
/// Bulk product importer. Port of <c>App\Services\ImportProductsService</c>:
/// for each row, look the product up by its code — an existing one gets a new
/// stock batch, an unknown one gets created with its first batch. A row that
/// throws is recorded and skipped rather than aborting the run.
/// </summary>
public sealed class ImportProductsService(IImportProductsRepository repository)
{
    public async Task<ImportSummary> ImportAsync(
        IReadOnlyList<ImportRow> rows, CancellationToken cancellationToken = default)
    {
        var categoryIds = await repository.ExistingCategoryIdsAsync(cancellationToken);
        var companyIds = await repository.ExistingCompanyIdsAsync(cancellationToken);
        var formulaIds = new Dictionary<string, ulong>(
            await repository.ExistingFormulaIdsAsync(cancellationToken), StringComparer.OrdinalIgnoreCase);

        var created = 0;
        var batched = 0;
        var skips = new List<ImportSkip>();
        var stocked = new List<ImportStocked>();

        for (var i = 0; i < rows.Count; i++)
        {
            // Spreadsheet row 1 is the heading, so the first data row is 2.
            var rowNumber = i + 2;
            var row = rows[i];

            if (row.Name.Length == 0 && row.Code.Length == 0)
            {
                skips.Add(new ImportSkip(rowNumber, row.Code, row.Name, "Missing both product code and product name."));

                continue;
            }

            var sanitized = row with
            {
                CategoryId = row.CategoryId is { } catId && categoryIds.Contains(catId) ? catId : null,
                CompanyId = row.CompanyId is { } coId && companyIds.Contains(coId) ? coId : null,
            };

            var knownFormulaId = row.Formula is { } name && formulaIds.TryGetValue(name, out var fid) ? fid : (ulong?)null;

            try
            {
                var outcome = await repository.ImportRowAsync(sanitized, knownFormulaId, cancellationToken);

                if (outcome.ResolvedFormulaId is { } resolved && row.Formula is { } formulaName)
                {
                    formulaIds[formulaName] = resolved;
                }

                if (outcome.Created)
                {
                    created++;
                }
                else
                {
                    batched++;
                }

                stocked.Add(new ImportStocked(outcome.Code, outcome.Name, outcome.Quantity, outcome.Created));
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                skips.Add(new ImportSkip(rowNumber, row.Code, row.Name, ex.Message));
            }
        }

        // New products surface before restocked ones, matching ProductsImport::imported().
        var orderedStocked = stocked.OrderBy(s => s.Created ? 0 : 1).ToList();

        return new ImportSummary(created, batched, skips.Count, skips, orderedStocked);
    }
}
