using System;
using System.Collections.Generic;

namespace Pharmacy.Data.Entities;

public partial class Sale
{
    public ulong Id { get; set; }

    public string Reference { get; set; } = null!;

    public string? IdempotencyKey { get; set; }

    public ulong UserId { get; set; }

    public ulong? CustomerId { get; set; }

    public string? CustomerName { get; set; }

    public decimal Subtotal { get; set; }

    public string DiscountType { get; set; } = null!;

    public ulong? DiscountId { get; set; }

    public decimal DiscountValue { get; set; }

    public decimal DiscountAmount { get; set; }

    public decimal TaxRate { get; set; }

    public decimal TaxAmount { get; set; }

    public decimal Total { get; set; }

    public decimal AmountPaid { get; set; }

    public bool IsOnlinePayment { get; set; }

    public decimal OnlineAmount { get; set; }

    public bool IsCredit { get; set; }

    public string Status { get; set; } = null!;

    public DateTime? CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual Customer? Customer { get; set; }

    public virtual ICollection<CustomerPayment> CustomerPayments { get; set; } = new List<CustomerPayment>();

    public virtual ICollection<SaleItem> SaleItems { get; set; } = new List<SaleItem>();

    public virtual ICollection<SaleReturn> SaleReturns { get; set; } = new List<SaleReturn>();

    public virtual User User { get; set; } = null!;
}
