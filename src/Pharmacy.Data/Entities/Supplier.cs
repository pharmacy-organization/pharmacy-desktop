using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class Supplier
{
    public ulong Id { get; set; }

    public string Name { get; set; } = null!;

    public string? Phone { get; set; }

    public string? Email { get; set; }

    public string? Address { get; set; }

    public string? Notes { get; set; }

    public bool? IsActive { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public virtual ICollection<CompanySupplier> CompanySuppliers { get; set; } = new List<CompanySupplier>();

    public virtual ICollection<PurchaseInvoice> PurchaseInvoices { get; set; } = new List<PurchaseInvoice>();

    public virtual ICollection<SupplierSupply> SupplierSupplies { get; set; } = new List<SupplierSupply>();
}
