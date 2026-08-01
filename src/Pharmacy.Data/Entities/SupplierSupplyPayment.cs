using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class SupplierSupplyPayment
{
    public ulong Id { get; set; }

    public ulong SupplierSupplyId { get; set; }

    public decimal Amount { get; set; }

    public string? Note { get; set; }

    public DateOnly PaidAt { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public virtual SupplierSupply SupplierSupply { get; set; } = null!;
}
