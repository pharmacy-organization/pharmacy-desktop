using Microsoft.EntityFrameworkCore;
using Pharmacy.Core.Catalog;
using Pharmacy.Data.Context;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Repositories;

/// <summary>
/// Data access for categories. The web app has no CategoryRepository — the
/// queries sit inline in <c>CategoryController</c> — so this is where they land
/// on this side.
/// </summary>
public sealed class CategoryRepository(IDbContextFactory<PharmacyDbContext> contextFactory)
    : ICategoryRepository
{
    public async Task<IReadOnlyList<CategoryRow>> ListAsync(
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Categories
            .AsNoTracking()
            .OrderBy(c => c.Name)
            .Select(c => new CategoryRow(
                c.Id,
                c.Name,
                c.Slug,
                c.Description,
                // is_active carries a DB default, so it scaffolds nullable;
                // null means "the default", which is true.
                c.IsActive ?? true,
                c.AllowsLooseSale,
                c.Products.Count(p => p.DeletedAt == null)))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> SlugExistsAsync(
        string slug,
        ulong? ignoreId = null,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        return await db.Categories
            .AsNoTracking()
            .AnyAsync(c => c.Slug == slug && (ignoreId == null || c.Id != ignoreId), cancellationToken);
    }

    public async Task<ulong> CreateAsync(
        CategoryInput input,
        string slug,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        var now = DateTime.Now;

        var category = new Category
        {
            Name = input.Name,
            Slug = slug,
            Description = input.Description,
            IsActive = input.IsActive,
            // Not on the form; new rows take the column default the web app's
            // inserts also take.
            AllowsLooseSale = false,
            CreatedAt = now,
            UpdatedAt = now,
        };

        db.Categories.Add(category);
        await db.SaveChangesAsync(cancellationToken);

        return category.Id;
    }

    public async Task UpdateAsync(
        ulong id,
        CategoryInput input,
        string slug,
        CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        // ExecuteUpdate rather than load-then-save: it writes only these
        // columns, so a concurrent edit of allows_loose_sale from the web app
        // is not overwritten with a stale value.
        await db.Categories
            .Where(c => c.Id == id)
            .ExecuteUpdateAsync(
                set => set
                    .SetProperty(c => c.Name, input.Name)
                    .SetProperty(c => c.Slug, slug)
                    .SetProperty(c => c.Description, input.Description)
                    .SetProperty(c => c.IsActive, input.IsActive)
                    .SetProperty(c => c.UpdatedAt, DateTime.Now),
                cancellationToken);
    }

    public async Task DeleteAsync(ulong id, CancellationToken cancellationToken = default)
    {
        await using var db = await contextFactory.CreateDbContextAsync(cancellationToken);

        await db.Categories
            .Where(c => c.Id == id)
            .ExecuteDeleteAsync(cancellationToken);
    }
}
