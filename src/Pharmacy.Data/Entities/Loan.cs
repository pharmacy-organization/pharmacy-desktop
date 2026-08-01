using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class Loan
{
    public ulong Id { get; set; }

    public ulong BorrowerId { get; set; }

    public ulong? UserId { get; set; }

    public decimal Amount { get; set; }

    public DateOnly BorrowedOn { get; set; }

    public DateOnly? DueOn { get; set; }

    public string? Note { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual Borrower Borrower { get; set; } = null!;

    public virtual ICollection<LoanPayment> LoanPayments { get; set; } = new List<LoanPayment>();

    public virtual User? User { get; set; }
}
