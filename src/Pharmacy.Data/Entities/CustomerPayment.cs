using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class CustomerPayment
{
    public ulong Id { get; set; }

    public ulong CustomerId { get; set; }

    public ulong? SaleId { get; set; }

    public ulong? UserId { get; set; }

    public decimal Amount { get; set; }

    public string? Note { get; set; }

    public DateTime PaidAt { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual Customer Customer { get; set; } = null!;

    public virtual Sale? Sale { get; set; }

    public virtual User? User { get; set; }
}
