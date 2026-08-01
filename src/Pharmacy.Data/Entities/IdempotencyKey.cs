using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class IdempotencyKey
{
    public ulong Id { get; set; }

    public string Key { get; set; } = null!;

    public string? Scope { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }
}
