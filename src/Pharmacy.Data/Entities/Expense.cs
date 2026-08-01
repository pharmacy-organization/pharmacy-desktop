using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class Expense
{
    public ulong Id { get; set; }

    public ulong? UserId { get; set; }

    public string Title { get; set; } = null!;

    public string Category { get; set; } = null!;

    public decimal Amount { get; set; }

    public string? Note { get; set; }

    public DateOnly SpentOn { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual User? User { get; set; }
}
