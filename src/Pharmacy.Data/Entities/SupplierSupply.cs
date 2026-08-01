using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class SupplierSupply
{
    public ulong Id { get; set; }

    public ulong SupplierId { get; set; }

    public string? Reference { get; set; }

    public string? Description { get; set; }

    public decimal TotalAmount { get; set; }

    public decimal PaidAmount { get; set; }

    public decimal RemainingAmount { get; set; }

    public string? ReceiptImage { get; set; }

    public DateOnly? SuppliedAt { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public virtual Supplier Supplier { get; set; } = null!;

    public virtual ICollection<SupplierSupplyPayment> SupplierSupplyPayments { get; set; } = new List<SupplierSupplyPayment>();
}
