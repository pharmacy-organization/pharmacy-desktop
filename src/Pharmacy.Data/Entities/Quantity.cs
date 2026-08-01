using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class Quantity
{
    public ulong Id { get; set; }

    public ulong ProductId { get; set; }

    public ulong? StockInvoiceId { get; set; }

    public int Quantity1 { get; set; }

    public int Remaining { get; set; }

    public int UnitsPerPack { get; set; }

    public int LooseRemaining { get; set; }

    public decimal CostPrice { get; set; }

    public decimal Tax { get; set; }

    public decimal Discount { get; set; }

    public decimal RetailPrice { get; set; }

    public decimal UnitSellingPrice { get; set; }

    public decimal Amount { get; set; }

    public decimal CostAmount { get; set; }

    public DateOnly? ExpiryDate { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual Product Product { get; set; } = null!;

    public virtual ICollection<SaleItem> SaleItems { get; set; } = new List<SaleItem>();

    public virtual StockInvoice? StockInvoice { get; set; }
}
