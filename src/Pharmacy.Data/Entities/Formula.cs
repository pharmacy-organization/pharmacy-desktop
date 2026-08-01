using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class Formula
{
    public ulong Id { get; set; }

    public string Name { get; set; } = null!;

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual ICollection<Product> Products { get; set; } = new List<Product>();
}
