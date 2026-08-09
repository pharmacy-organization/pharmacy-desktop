using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class PurchaseInvoiceItem
{
    public ulong Id { get; set; }

    public ulong PurchaseInvoiceId { get; set; }

    public ulong? ProductId { get; set; }

    public string ProductName { get; set; } = null!;

    public int Quantity { get; set; }

    public decimal CostPrice { get; set; }

    public decimal SellingPrice { get; set; }

    public int? UnitsPerPack { get; set; }

    public decimal LineTotal { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual Product? Product { get; set; }

    public virtual PurchaseInvoice PurchaseInvoice { get; set; } = null!;
}
