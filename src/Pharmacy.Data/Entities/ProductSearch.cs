using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class ProductSearch
{
    public ulong Id { get; set; }

    public string Term { get; set; } = null!;

    public string NormalizedTerm { get; set; } = null!;

    public ulong? UserId { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual User? User { get; set; }
}
