using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class SaleReturn
{
    public ulong Id { get; set; }

    public string Reference { get; set; } = null!;

    public ulong SaleId { get; set; }

    public ulong? UserId { get; set; }

    public decimal Subtotal { get; set; }

    public decimal TotalAmount { get; set; }

    public string? Reason { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual Sale Sale { get; set; } = null!;

    public virtual ICollection<SaleReturnItem> SaleReturnItems { get; set; } = new List<SaleReturnItem>();

    public virtual User? User { get; set; }
}
