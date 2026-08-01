using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class SaleReturnItem
{
    public ulong Id { get; set; }

    public ulong SaleReturnId { get; set; }

    public ulong? SaleItemId { get; set; }

    public ulong? ProductId { get; set; }

    public string ProductName { get; set; } = null!;

    public string SaleMode { get; set; } = null!;

    public decimal UnitPrice { get; set; }

    public uint Quantity { get; set; }

    public decimal LineTotal { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual Product? Product { get; set; }

    public virtual SaleItem? SaleItem { get; set; }

    public virtual SaleReturn SaleReturn { get; set; } = null!;
}
