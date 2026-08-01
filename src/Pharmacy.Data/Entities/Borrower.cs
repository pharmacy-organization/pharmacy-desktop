using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class Borrower
{
    public ulong Id { get; set; }

    public string Name { get; set; } = null!;

    public string? Phone { get; set; }

    public string? Note { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public virtual ICollection<Loan> Loans { get; set; } = new List<Loan>();
}
