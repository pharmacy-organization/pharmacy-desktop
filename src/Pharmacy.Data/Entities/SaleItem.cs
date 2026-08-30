using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class SaleItem
{
    public ulong Id { get; set; }

    public ulong SaleId { get; set; }

    public ulong? ProductId { get; set; }

    public ulong? BatchId { get; set; }

    public string ProductName { get; set; } = null!;

    public string SaleMode { get; set; } = null!;

    public decimal UnitPrice { get; set; }

    public decimal? BasePrice { get; set; }

    public decimal? UnitCost { get; set; }

    public int? UnitsPerPackAtSale { get; set; }

    public uint Quantity { get; set; }

    public uint ReturnedQuantity { get; set; }

    public decimal LineTotal { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual Quantity? Batch { get; set; }

    public virtual Product? Product { get; set; }

    public virtual Sale Sale { get; set; } = null!;

    public virtual ICollection<SaleReturnItem> SaleReturnItems { get; set; } = new List<SaleReturnItem>();
}
