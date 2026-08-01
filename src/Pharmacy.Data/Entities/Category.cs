using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class Category
{
    public ulong Id { get; set; }

    public string Name { get; set; } = null!;

    public string Slug { get; set; } = null!;

    public string? Description { get; set; }

    public bool? IsActive { get; set; }

    public bool AllowsLooseSale { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual ICollection<Product> Products { get; set; } = new List<Product>();
}
