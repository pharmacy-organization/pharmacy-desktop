using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class Customer
{
    public ulong Id { get; set; }

    public string Name { get; set; } = null!;

    public string? Phone { get; set; }

    public string? Note { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public DateTime? DeletedAt { get; set; }

    public virtual ICollection<CustomerPayment> CustomerPayments { get; set; } = new List<CustomerPayment>();

    public virtual ICollection<Sale> Sales { get; set; } = new List<Sale>();
}
