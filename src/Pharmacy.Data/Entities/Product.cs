using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class Product
{
    public ulong Id { get; set; }

    public string Name { get; set; } = null!;

    public string? Code { get; set; }

    public ulong? FormulaId { get; set; }

    public string? Image { get; set; }

    public ulong? CategoryId { get; set; }

    public ulong? CompanyId { get; set; }

    public uint? LowStockThreshold { get; set; }

    public bool AllowsLooseSale { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public virtual Category? Category { get; set; }

    public virtual Company? Company { get; set; }

    public virtual Formula? Formula { get; set; }

    public virtual ICollection<PurchaseInvoiceItem> PurchaseInvoiceItems { get; set; } = new List<PurchaseInvoiceItem>();

    public virtual ICollection<Quantity> Quantities { get; set; } = new List<Quantity>();

    public virtual ICollection<SaleItem> SaleItems { get; set; } = new List<SaleItem>();

    public virtual ICollection<SaleReturnItem> SaleReturnItems { get; set; } = new List<SaleReturnItem>();
}
