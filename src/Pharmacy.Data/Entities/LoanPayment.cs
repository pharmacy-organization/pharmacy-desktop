using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class LoanPayment
{
    public ulong Id { get; set; }

    public ulong LoanId { get; set; }

    public ulong? UserId { get; set; }

    public decimal Amount { get; set; }

    public string? Note { get; set; }

    public DateTime PaidAt { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual Loan Loan { get; set; } = null!;

    public virtual User? User { get; set; }
}
