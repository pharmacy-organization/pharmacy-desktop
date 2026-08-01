using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class PurchaseInvoice
{
    public ulong Id { get; set; }

    public string Reference { get; set; } = null!;

    public string? IdempotencyKey { get; set; }

    public ulong? UserId { get; set; }

    public ulong? SupplierId { get; set; }

    public ulong? CompanyId { get; set; }

    public decimal Subtotal { get; set; }

    public decimal Total { get; set; }

    public DateTime? StockSavedAt { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual Company? Company { get; set; }

    public virtual ICollection<PurchaseInvoiceItem> PurchaseInvoiceItems { get; set; } = new List<PurchaseInvoiceItem>();

    public virtual Supplier? Supplier { get; set; }

    public virtual User? User { get; set; }
}
