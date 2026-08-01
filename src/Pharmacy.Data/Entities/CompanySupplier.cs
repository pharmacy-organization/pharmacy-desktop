using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class CompanySupplier
{
    public ulong Id { get; set; }

    public ulong SupplierId { get; set; }

    public ulong CompanyId { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual Company Company { get; set; } = null!;

    public virtual Supplier Supplier { get; set; } = null!;
}
