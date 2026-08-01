using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class StockInvoice
{
    public ulong Id { get; set; }

    public string Name { get; set; } = null!;

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual ICollection<Quantity> Quantities { get; set; } = new List<Quantity>();
}
