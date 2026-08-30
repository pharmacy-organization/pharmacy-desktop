using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using Pharmacy.Data.Entities;

namespace Pharmacy.Data.Context;

public partial class PharmacyDbContext : DbContext
{
    public PharmacyDbContext(DbContextOptions<PharmacyDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<Borrower> Borrowers { get; set; }

    public virtual DbSet<Category> Categories { get; set; }

    public virtual DbSet<Company> Companies { get; set; }

    public virtual DbSet<CompanySupplier> CompanySuppliers { get; set; }

    public virtual DbSet<Customer> Customers { get; set; }

    public virtual DbSet<CustomerPayment> CustomerPayments { get; set; }

    public virtual DbSet<Discount> Discounts { get; set; }

    public virtual DbSet<Expense> Expenses { get; set; }

    public virtual DbSet<Formula> Formulas { get; set; }

    public virtual DbSet<IdempotencyKey> IdempotencyKeys { get; set; }

    public virtual DbSet<Loan> Loans { get; set; }

    public virtual DbSet<LoanPayment> LoanPayments { get; set; }

    public virtual DbSet<ModelHasPermission> ModelHasPermissions { get; set; }

    public virtual DbSet<ModelHasRole> ModelHasRoles { get; set; }

    public virtual DbSet<Notification> Notifications { get; set; }

    public virtual DbSet<Permission> Permissions { get; set; }

    public virtual DbSet<Product> Products { get; set; }

    public virtual DbSet<ProductSearch> ProductSearches { get; set; }

    public virtual DbSet<PurchaseInvoice> PurchaseInvoices { get; set; }

    public virtual DbSet<PurchaseInvoiceItem> PurchaseInvoiceItems { get; set; }

    public virtual DbSet<Quantity> Quantities { get; set; }

    public virtual DbSet<Role> Roles { get; set; }

    public virtual DbSet<Sale> Sales { get; set; }

    public virtual DbSet<SaleItem> SaleItems { get; set; }

    public virtual DbSet<SaleReturn> SaleReturns { get; set; }

    public virtual DbSet<SaleReturnItem> SaleReturnItems { get; set; }

    public virtual DbSet<StockInvoice> StockInvoices { get; set; }

    public virtual DbSet<Supplier> Suppliers { get; set; }

    public virtual DbSet<SupplierSupply> SupplierSupplies { get; set; }

    public virtual DbSet<SupplierSupplyPayment> SupplierSupplyPayments { get; set; }

    public virtual DbSet<User> Users { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder
            .UseCollation("utf8mb4_unicode_ci")
            .HasCharSet("utf8mb4");

        modelBuilder.Entity<Borrower>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("borrowers");

            entity.HasIndex(e => e.Name, "borrowers_name_index");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.DeletedAt)
                .HasColumnType("timestamp")
                .HasColumnName("deleted_at");
            entity.Property(e => e.Name).HasColumnName("name");
            entity.Property(e => e.Note)
                .HasMaxLength(255)
                .HasColumnName("note");
            entity.Property(e => e.Phone)
                .HasMaxLength(255)
                .HasColumnName("phone");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
        });

        modelBuilder.Entity<Category>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("categories");

            entity.HasIndex(e => e.Slug, "categories_slug_unique").IsUnique();

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.AllowsLooseSale).HasColumnName("allows_loose_sale");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.Description)
                .HasColumnType("text")
                .HasColumnName("description");
            entity.Property(e => e.IsActive)
                .IsRequired()
                .HasDefaultValueSql("'1'")
                .HasColumnName("is_active");
            entity.Property(e => e.Name)
                .HasMaxLength(255)
                .HasColumnName("name");
            entity.Property(e => e.Slug).HasColumnName("slug");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
        });

        modelBuilder.Entity<Company>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("companies");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.Name)
                .HasMaxLength(255)
                .HasColumnName("name");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
        });

        modelBuilder.Entity<CompanySupplier>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("company_supplier");

            entity.HasIndex(e => e.CompanyId, "company_supplier_company_id_foreign");

            entity.HasIndex(e => new { e.SupplierId, e.CompanyId }, "company_supplier_supplier_id_company_id_unique").IsUnique();

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CompanyId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("company_id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.SupplierId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("supplier_id");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");

            entity.HasOne(d => d.Company).WithMany(p => p.CompanySuppliers)
                .HasForeignKey(d => d.CompanyId)
                .HasConstraintName("company_supplier_company_id_foreign");

            entity.HasOne(d => d.Supplier).WithMany(p => p.CompanySuppliers)
                .HasForeignKey(d => d.SupplierId)
                .HasConstraintName("company_supplier_supplier_id_foreign");
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("customers");

            entity.HasIndex(e => e.Name, "customers_name_index");

            entity.HasIndex(e => e.Phone, "customers_phone_index");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.DeletedAt)
                .HasColumnType("timestamp")
                .HasColumnName("deleted_at");
            entity.Property(e => e.Name).HasColumnName("name");
            entity.Property(e => e.Note)
                .HasColumnType("text")
                .HasColumnName("note");
            entity.Property(e => e.Phone).HasColumnName("phone");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
        });

        modelBuilder.Entity<CustomerPayment>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("customer_payments");

            entity.HasIndex(e => new { e.CustomerId, e.PaidAt }, "customer_payments_customer_id_paid_at_index");

            entity.HasIndex(e => e.SaleId, "customer_payments_sale_id_foreign");

            entity.HasIndex(e => e.UserId, "customer_payments_user_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.Amount)
                .HasPrecision(12, 2)
                .HasColumnName("amount");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.CustomerId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("customer_id");
            entity.Property(e => e.Note)
                .HasMaxLength(255)
                .HasColumnName("note");
            entity.Property(e => e.PaidAt)
                .HasDefaultValueSql("current_timestamp()")
                .HasColumnType("timestamp")
                .HasColumnName("paid_at");
            entity.Property(e => e.SaleId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("sale_id");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
            entity.Property(e => e.UserId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("user_id");

            entity.HasOne(d => d.Customer).WithMany(p => p.CustomerPayments)
                .HasForeignKey(d => d.CustomerId)
                .HasConstraintName("customer_payments_customer_id_foreign");

            entity.HasOne(d => d.Sale).WithMany(p => p.CustomerPayments)
                .HasForeignKey(d => d.SaleId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("customer_payments_sale_id_foreign");

            entity.HasOne(d => d.User).WithMany(p => p.CustomerPayments)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("customer_payments_user_id_foreign");
        });

        modelBuilder.Entity<Discount>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("discounts");

            entity.HasIndex(e => e.EndsOn, "discounts_ends_on_index");

            entity.HasIndex(e => e.IsActive, "discounts_is_active_index");

            entity.HasIndex(e => e.StartsOn, "discounts_starts_on_index");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.EndsOn).HasColumnName("ends_on");
            entity.Property(e => e.IsActive)
                .IsRequired()
                .HasDefaultValueSql("'1'")
                .HasColumnName("is_active");
            entity.Property(e => e.Name)
                .HasMaxLength(255)
                .HasColumnName("name");
            entity.Property(e => e.StartsOn).HasColumnName("starts_on");
            entity.Property(e => e.Type)
                .HasMaxLength(255)
                .HasDefaultValueSql("'fixed'")
                .HasColumnName("type");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
            entity.Property(e => e.Value)
                .HasPrecision(12, 2)
                .HasColumnName("value");
        });

        modelBuilder.Entity<Expense>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("expenses");

            entity.HasIndex(e => e.SpentOn, "expenses_spent_on_index");

            entity.HasIndex(e => e.UserId, "expenses_user_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.Amount)
                .HasPrecision(12, 2)
                .HasColumnName("amount");
            entity.Property(e => e.Category)
                .HasMaxLength(255)
                .HasDefaultValueSql("'other'")
                .HasColumnName("category");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.Note)
                .HasColumnType("text")
                .HasColumnName("note");
            entity.Property(e => e.SpentOn).HasColumnName("spent_on");
            entity.Property(e => e.Title)
                .HasMaxLength(255)
                .HasColumnName("title");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
            entity.Property(e => e.UserId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("user_id");

            entity.HasOne(d => d.User).WithMany(p => p.Expenses)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("expenses_user_id_foreign");
        });

        modelBuilder.Entity<Formula>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("formulas");

            entity.HasIndex(e => e.Name, "formulas_name_unique").IsUnique();

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.Name).HasColumnName("name");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
        });

        modelBuilder.Entity<IdempotencyKey>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("idempotency_keys");

            entity.HasIndex(e => e.Key, "idempotency_keys_key_unique").IsUnique();

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.Key)
                .HasMaxLength(64)
                .HasColumnName("key");
            entity.Property(e => e.Scope)
                .HasMaxLength(64)
                .HasColumnName("scope");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
        });

        modelBuilder.Entity<Loan>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("loans");

            entity.HasIndex(e => new { e.BorrowerId, e.BorrowedOn }, "loans_borrower_id_borrowed_on_index");

            entity.HasIndex(e => e.UserId, "loans_user_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.Amount)
                .HasPrecision(12, 2)
                .HasColumnName("amount");
            entity.Property(e => e.BorrowedOn).HasColumnName("borrowed_on");
            entity.Property(e => e.BorrowerId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("borrower_id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.DueOn).HasColumnName("due_on");
            entity.Property(e => e.Note)
                .HasMaxLength(255)
                .HasColumnName("note");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
            entity.Property(e => e.UserId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("user_id");

            entity.HasOne(d => d.Borrower).WithMany(p => p.Loans)
                .HasForeignKey(d => d.BorrowerId)
                .HasConstraintName("loans_borrower_id_foreign");

            entity.HasOne(d => d.User).WithMany(p => p.Loans)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("loans_user_id_foreign");
        });

        modelBuilder.Entity<LoanPayment>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("loan_payments");

            entity.HasIndex(e => new { e.LoanId, e.PaidAt }, "loan_payments_loan_id_paid_at_index");

            entity.HasIndex(e => e.UserId, "loan_payments_user_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.Amount)
                .HasPrecision(12, 2)
                .HasColumnName("amount");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.LoanId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("loan_id");
            entity.Property(e => e.Note)
                .HasMaxLength(255)
                .HasColumnName("note");
            entity.Property(e => e.PaidAt)
                .HasDefaultValueSql("current_timestamp()")
                .HasColumnType("timestamp")
                .HasColumnName("paid_at");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
            entity.Property(e => e.UserId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("user_id");

            entity.HasOne(d => d.Loan).WithMany(p => p.LoanPayments)
                .HasForeignKey(d => d.LoanId)
                .HasConstraintName("loan_payments_loan_id_foreign");

            entity.HasOne(d => d.User).WithMany(p => p.LoanPayments)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("loan_payments_user_id_foreign");
        });

        modelBuilder.Entity<ModelHasPermission>(entity =>
        {
            entity.HasKey(e => new { e.PermissionId, e.ModelId, e.ModelType })
                .HasName("PRIMARY")
                .HasAnnotation("MySql:IndexPrefixLength", new[] { 0, 0, 0 });

            entity.ToTable("model_has_permissions");

            entity.HasIndex(e => new { e.ModelId, e.ModelType }, "model_has_permissions_model_id_model_type_index");

            entity.Property(e => e.PermissionId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("permission_id");
            entity.Property(e => e.ModelId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("model_id");
            entity.Property(e => e.ModelType).HasColumnName("model_type");

            entity.HasOne(d => d.Permission).WithMany(p => p.ModelHasPermissions)
                .HasForeignKey(d => d.PermissionId)
                .HasConstraintName("model_has_permissions_permission_id_foreign");
        });

        modelBuilder.Entity<ModelHasRole>(entity =>
        {
            entity.HasKey(e => new { e.RoleId, e.ModelId, e.ModelType })
                .HasName("PRIMARY")
                .HasAnnotation("MySql:IndexPrefixLength", new[] { 0, 0, 0 });

            entity.ToTable("model_has_roles");

            entity.HasIndex(e => new { e.ModelId, e.ModelType }, "model_has_roles_model_id_model_type_index");

            entity.Property(e => e.RoleId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("role_id");
            entity.Property(e => e.ModelId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("model_id");
            entity.Property(e => e.ModelType).HasColumnName("model_type");

            entity.HasOne(d => d.Role).WithMany(p => p.ModelHasRoles)
                .HasForeignKey(d => d.RoleId)
                .HasConstraintName("model_has_roles_role_id_foreign");
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("notifications");

            entity.HasIndex(e => new { e.NotifiableType, e.NotifiableId }, "notifications_notifiable_type_notifiable_id_index");

            entity.Property(e => e.Id).HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.Data)
                .HasColumnType("text")
                .HasColumnName("data");
            entity.Property(e => e.NotifiableId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("notifiable_id");
            entity.Property(e => e.NotifiableType).HasColumnName("notifiable_type");
            entity.Property(e => e.ReadAt)
                .HasColumnType("timestamp")
                .HasColumnName("read_at");
            entity.Property(e => e.Type)
                .HasMaxLength(255)
                .HasColumnName("type");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
        });

        modelBuilder.Entity<Permission>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("permissions");

            entity.HasIndex(e => new { e.Name, e.GuardName }, "permissions_name_guard_name_unique").IsUnique();

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.GuardName).HasColumnName("guard_name");
            entity.Property(e => e.Name).HasColumnName("name");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");

            entity.HasMany(d => d.Roles).WithMany(p => p.Permissions)
                .UsingEntity<Dictionary<string, object>>(
                    "RoleHasPermission",
                    r => r.HasOne<Role>().WithMany()
                        .HasForeignKey("RoleId")
                        .HasConstraintName("role_has_permissions_role_id_foreign"),
                    l => l.HasOne<Permission>().WithMany()
                        .HasForeignKey("PermissionId")
                        .HasConstraintName("role_has_permissions_permission_id_foreign"),
                    j =>
                    {
                        j.HasKey("PermissionId", "RoleId")
                            .HasName("PRIMARY")
                            .HasAnnotation("MySql:IndexPrefixLength", new[] { 0, 0 });
                        j.ToTable("role_has_permissions");
                        j.HasIndex(new[] { "RoleId" }, "role_has_permissions_role_id_foreign");
                        j.IndexerProperty<ulong>("PermissionId")
                            .HasColumnType("bigint(20) unsigned")
                            .HasColumnName("permission_id");
                        j.IndexerProperty<ulong>("RoleId")
                            .HasColumnType("bigint(20) unsigned")
                            .HasColumnName("role_id");
                    });
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("products");

            entity.HasIndex(e => e.CategoryId, "products_category_id_foreign");

            entity.HasIndex(e => e.Code, "products_code_unique").IsUnique();

            entity.HasIndex(e => e.CompanyId, "products_company_id_foreign");

            entity.HasIndex(e => e.FormulaId, "products_formula_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.AllowsLooseSale).HasColumnName("allows_loose_sale");
            entity.Property(e => e.CategoryId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("category_id");
            entity.Property(e => e.Code).HasColumnName("code");
            entity.Property(e => e.CompanyId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("company_id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.DeletedAt)
                .HasColumnType("timestamp")
                .HasColumnName("deleted_at");
            entity.Property(e => e.FormulaId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("formula_id");
            entity.Property(e => e.Image)
                .HasMaxLength(255)
                .HasColumnName("image");
            entity.Property(e => e.LowStockThreshold)
                .HasColumnType("int(10) unsigned")
                .HasColumnName("low_stock_threshold");
            entity.Property(e => e.Name)
                .HasMaxLength(255)
                .HasColumnName("name");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");

            entity.HasOne(d => d.Category).WithMany(p => p.Products)
                .HasForeignKey(d => d.CategoryId)
                .OnDelete(DeleteBehavior.Cascade)
                .HasConstraintName("products_category_id_foreign");

            entity.HasOne(d => d.Company).WithMany(p => p.Products)
                .HasForeignKey(d => d.CompanyId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("products_company_id_foreign");

            entity.HasOne(d => d.Formula).WithMany(p => p.Products)
                .HasForeignKey(d => d.FormulaId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("products_formula_id_foreign");
        });

        modelBuilder.Entity<ProductSearch>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("product_searches");

            entity.HasIndex(e => e.CreatedAt, "product_searches_created_at_index");

            entity.HasIndex(e => e.NormalizedTerm, "product_searches_normalized_term_index");

            entity.HasIndex(e => e.UserId, "product_searches_user_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.NormalizedTerm).HasColumnName("normalized_term");
            entity.Property(e => e.Term)
                .HasMaxLength(255)
                .HasColumnName("term");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
            entity.Property(e => e.UserId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("user_id");

            entity.HasOne(d => d.User).WithMany(p => p.ProductSearches)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("product_searches_user_id_foreign");
        });

        modelBuilder.Entity<PurchaseInvoice>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("purchase_invoices");

            entity.HasIndex(e => e.CompanyId, "purchase_invoices_company_id_foreign");

            entity.HasIndex(e => e.IdempotencyKey, "purchase_invoices_idempotency_key_unique").IsUnique();

            entity.HasIndex(e => e.Reference, "purchase_invoices_reference_unique").IsUnique();

            entity.HasIndex(e => e.SupplierId, "purchase_invoices_supplier_id_foreign");

            entity.HasIndex(e => e.UserId, "purchase_invoices_user_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CompanyId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("company_id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.IdempotencyKey)
                .HasMaxLength(64)
                .HasColumnName("idempotency_key");
            entity.Property(e => e.Reference).HasColumnName("reference");
            entity.Property(e => e.StockSavedAt)
                .HasColumnType("timestamp")
                .HasColumnName("stock_saved_at");
            entity.Property(e => e.Subtotal)
                .HasPrecision(12, 2)
                .HasColumnName("subtotal");
            entity.Property(e => e.SupplierId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("supplier_id");
            entity.Property(e => e.Total)
                .HasPrecision(12, 2)
                .HasColumnName("total");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
            entity.Property(e => e.UserId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("user_id");

            entity.HasOne(d => d.Company).WithMany(p => p.PurchaseInvoices)
                .HasForeignKey(d => d.CompanyId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("purchase_invoices_company_id_foreign");

            entity.HasOne(d => d.Supplier).WithMany(p => p.PurchaseInvoices)
                .HasForeignKey(d => d.SupplierId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("purchase_invoices_supplier_id_foreign");

            entity.HasOne(d => d.User).WithMany(p => p.PurchaseInvoices)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("purchase_invoices_user_id_foreign");
        });

        modelBuilder.Entity<PurchaseInvoiceItem>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("purchase_invoice_items");

            entity.HasIndex(e => e.ProductId, "purchase_invoice_items_product_id_foreign");

            entity.HasIndex(e => e.PurchaseInvoiceId, "purchase_invoice_items_purchase_invoice_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CostPrice)
                .HasPrecision(12, 2)
                .HasColumnName("cost_price");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.LineTotal)
                .HasPrecision(12, 2)
                .HasColumnName("line_total");
            entity.Property(e => e.ProductId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("product_id");
            entity.Property(e => e.ProductName)
                .HasMaxLength(255)
                .HasColumnName("product_name");
            entity.Property(e => e.PurchaseInvoiceId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("purchase_invoice_id");
            entity.Property(e => e.Quantity)
                .HasColumnType("int(11)")
                .HasColumnName("quantity");
            entity.Property(e => e.SellingPrice)
                .HasPrecision(12, 2)
                .HasColumnName("selling_price");
            entity.Property(e => e.UnitsPerPack)
                .HasColumnType("int(11)")
                .HasColumnName("units_per_pack");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");

            entity.HasOne(d => d.Product).WithMany(p => p.PurchaseInvoiceItems)
                .HasForeignKey(d => d.ProductId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("purchase_invoice_items_product_id_foreign");

            entity.HasOne(d => d.PurchaseInvoice).WithMany(p => p.PurchaseInvoiceItems)
                .HasForeignKey(d => d.PurchaseInvoiceId)
                .HasConstraintName("purchase_invoice_items_purchase_invoice_id_foreign");
        });

        modelBuilder.Entity<Quantity>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("quantities");

            entity.HasIndex(e => e.ExpiryDate, "quantities_expiry_date_index");

            entity.HasIndex(e => e.ProductId, "quantities_product_id_foreign");

            entity.HasIndex(e => e.StockInvoiceId, "quantities_stock_invoice_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.Amount)
                .HasPrecision(12, 2)
                .HasColumnName("amount");
            entity.Property(e => e.CostAmount)
                .HasPrecision(12, 2)
                .HasColumnName("cost_amount");
            entity.Property(e => e.CostPrice)
                .HasPrecision(10, 2)
                .HasColumnName("cost_price");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.Discount)
                .HasPrecision(5, 2)
                .HasColumnName("discount");
            entity.Property(e => e.ExpiryDate).HasColumnName("expiry_date");
            entity.Property(e => e.LooseRemaining)
                .HasColumnType("int(11)")
                .HasColumnName("loose_remaining");
            entity.Property(e => e.ProductId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("product_id");
            entity.Property(e => e.Quantity1)
                .HasColumnType("int(11)")
                .HasColumnName("quantity");
            entity.Property(e => e.Remaining)
                .HasColumnType("int(11)")
                .HasColumnName("remaining");
            entity.Property(e => e.RetailPrice)
                .HasPrecision(10, 2)
                .HasColumnName("retail_price");
            entity.Property(e => e.StockInvoiceId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("stock_invoice_id");
            entity.Property(e => e.Tax)
                .HasPrecision(5, 2)
                .HasColumnName("tax");
            entity.Property(e => e.UnitSellingPrice)
                .HasPrecision(10, 2)
                .HasColumnName("unit_selling_price");
            entity.Property(e => e.UnitsPerPack)
                .HasDefaultValueSql("'1'")
                .HasColumnType("int(11)")
                .HasColumnName("units_per_pack");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");

            entity.HasOne(d => d.Product).WithMany(p => p.Quantities)
                .HasForeignKey(d => d.ProductId)
                .HasConstraintName("quantities_product_id_foreign");

            entity.HasOne(d => d.StockInvoice).WithMany(p => p.Quantities)
                .HasForeignKey(d => d.StockInvoiceId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("quantities_stock_invoice_id_foreign");
        });

        modelBuilder.Entity<Role>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("roles");

            entity.HasIndex(e => new { e.Name, e.GuardName }, "roles_name_guard_name_unique").IsUnique();

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.GuardName).HasColumnName("guard_name");
            entity.Property(e => e.Name).HasColumnName("name");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
        });

        modelBuilder.Entity<Sale>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("sales");

            entity.HasIndex(e => e.CustomerId, "sales_customer_id_foreign");

            entity.HasIndex(e => e.DiscountId, "sales_discount_id_index");

            entity.HasIndex(e => e.IdempotencyKey, "sales_idempotency_key_unique").IsUnique();

            entity.HasIndex(e => e.Reference, "sales_reference_unique").IsUnique();

            entity.HasIndex(e => e.UserId, "sales_user_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.AmountPaid)
                .HasPrecision(12, 2)
                .HasColumnName("amount_paid");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.CustomerId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("customer_id");
            entity.Property(e => e.CustomerName)
                .HasMaxLength(255)
                .HasColumnName("customer_name");
            entity.Property(e => e.DiscountAmount)
                .HasPrecision(12, 2)
                .HasColumnName("discount_amount");
            entity.Property(e => e.DiscountId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("discount_id");
            entity.Property(e => e.DiscountType)
                .HasMaxLength(255)
                .HasDefaultValueSql("'fixed'")
                .HasColumnName("discount_type");
            entity.Property(e => e.DiscountValue)
                .HasPrecision(12, 2)
                .HasColumnName("discount_value");
            entity.Property(e => e.IdempotencyKey)
                .HasMaxLength(64)
                .HasColumnName("idempotency_key");
            entity.Property(e => e.IsCredit).HasColumnName("is_credit");
            entity.Property(e => e.IsOnlinePayment).HasColumnName("is_online_payment");
            entity.Property(e => e.OnlineAmount)
                .HasPrecision(12, 2)
                .HasColumnName("online_amount");
            entity.Property(e => e.Reference).HasColumnName("reference");
            entity.Property(e => e.Status)
                .HasMaxLength(255)
                .HasDefaultValueSql("'completed'")
                .HasColumnName("status");
            entity.Property(e => e.Subtotal)
                .HasPrecision(12, 2)
                .HasColumnName("subtotal");
            entity.Property(e => e.TaxAmount)
                .HasPrecision(12, 2)
                .HasColumnName("tax_amount");
            entity.Property(e => e.TaxRate)
                .HasPrecision(5, 2)
                .HasColumnName("tax_rate");
            entity.Property(e => e.Total)
                .HasPrecision(12, 2)
                .HasColumnName("total");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
            entity.Property(e => e.UserId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("user_id");

            entity.HasOne(d => d.Customer).WithMany(p => p.Sales)
                .HasForeignKey(d => d.CustomerId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("sales_customer_id_foreign");

            entity.HasOne(d => d.User).WithMany(p => p.Sales)
                .HasForeignKey(d => d.UserId)
                .HasConstraintName("sales_user_id_foreign");
        });

        modelBuilder.Entity<SaleItem>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("sale_items");

            entity.HasIndex(e => e.BatchId, "sale_items_batch_id_foreign");

            entity.HasIndex(e => e.ProductId, "sale_items_product_id_foreign");

            entity.HasIndex(e => e.SaleId, "sale_items_sale_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.BasePrice)
                .HasPrecision(12, 2)
                .HasColumnName("base_price");
            entity.Property(e => e.BatchId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("batch_id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.LineTotal)
                .HasPrecision(12, 2)
                .HasColumnName("line_total");
            entity.Property(e => e.ProductId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("product_id");
            entity.Property(e => e.ProductName)
                .HasMaxLength(255)
                .HasColumnName("product_name");
            entity.Property(e => e.Quantity)
                .HasDefaultValueSql("'1'")
                .HasColumnType("int(10) unsigned")
                .HasColumnName("quantity");
            entity.Property(e => e.ReturnedQuantity)
                .HasColumnType("int(10) unsigned")
                .HasColumnName("returned_quantity");
            entity.Property(e => e.SaleId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("sale_id");
            entity.Property(e => e.SaleMode)
                .HasMaxLength(255)
                .HasDefaultValueSql("'pack'")
                .HasColumnName("sale_mode");
            entity.Property(e => e.UnitCost)
                .HasPrecision(14, 6)
                .HasColumnName("unit_cost");
            entity.Property(e => e.UnitPrice)
                .HasPrecision(12, 2)
                .HasColumnName("unit_price");
            entity.Property(e => e.UnitsPerPackAtSale)
                .HasColumnType("int(11)")
                .HasColumnName("units_per_pack_at_sale");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");

            entity.HasOne(d => d.Batch).WithMany(p => p.SaleItems)
                .HasForeignKey(d => d.BatchId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("sale_items_batch_id_foreign");

            entity.HasOne(d => d.Product).WithMany(p => p.SaleItems)
                .HasForeignKey(d => d.ProductId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("sale_items_product_id_foreign");

            entity.HasOne(d => d.Sale).WithMany(p => p.SaleItems)
                .HasForeignKey(d => d.SaleId)
                .HasConstraintName("sale_items_sale_id_foreign");
        });

        modelBuilder.Entity<SaleReturn>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("sale_returns");

            entity.HasIndex(e => e.Reference, "sale_returns_reference_unique").IsUnique();

            entity.HasIndex(e => e.SaleId, "sale_returns_sale_id_foreign");

            entity.HasIndex(e => e.UserId, "sale_returns_user_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.Reason)
                .HasMaxLength(255)
                .HasColumnName("reason");
            entity.Property(e => e.Reference).HasColumnName("reference");
            entity.Property(e => e.SaleId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("sale_id");
            entity.Property(e => e.Subtotal)
                .HasPrecision(12, 2)
                .HasColumnName("subtotal");
            entity.Property(e => e.TotalAmount)
                .HasPrecision(12, 2)
                .HasColumnName("total_amount");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
            entity.Property(e => e.UserId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("user_id");

            entity.HasOne(d => d.Sale).WithMany(p => p.SaleReturns)
                .HasForeignKey(d => d.SaleId)
                .HasConstraintName("sale_returns_sale_id_foreign");

            entity.HasOne(d => d.User).WithMany(p => p.SaleReturns)
                .HasForeignKey(d => d.UserId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("sale_returns_user_id_foreign");
        });

        modelBuilder.Entity<SaleReturnItem>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("sale_return_items");

            entity.HasIndex(e => e.ProductId, "sale_return_items_product_id_foreign");

            entity.HasIndex(e => e.SaleItemId, "sale_return_items_sale_item_id_foreign");

            entity.HasIndex(e => e.SaleReturnId, "sale_return_items_sale_return_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.LineTotal)
                .HasPrecision(12, 2)
                .HasColumnName("line_total");
            entity.Property(e => e.ProductId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("product_id");
            entity.Property(e => e.ProductName)
                .HasMaxLength(255)
                .HasColumnName("product_name");
            entity.Property(e => e.Quantity)
                .HasDefaultValueSql("'1'")
                .HasColumnType("int(10) unsigned")
                .HasColumnName("quantity");
            entity.Property(e => e.SaleItemId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("sale_item_id");
            entity.Property(e => e.SaleMode)
                .HasMaxLength(255)
                .HasDefaultValueSql("'pack'")
                .HasColumnName("sale_mode");
            entity.Property(e => e.SaleReturnId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("sale_return_id");
            entity.Property(e => e.UnitPrice)
                .HasPrecision(12, 2)
                .HasColumnName("unit_price");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");

            entity.HasOne(d => d.Product).WithMany(p => p.SaleReturnItems)
                .HasForeignKey(d => d.ProductId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("sale_return_items_product_id_foreign");

            entity.HasOne(d => d.SaleItem).WithMany(p => p.SaleReturnItems)
                .HasForeignKey(d => d.SaleItemId)
                .OnDelete(DeleteBehavior.SetNull)
                .HasConstraintName("sale_return_items_sale_item_id_foreign");

            entity.HasOne(d => d.SaleReturn).WithMany(p => p.SaleReturnItems)
                .HasForeignKey(d => d.SaleReturnId)
                .HasConstraintName("sale_return_items_sale_return_id_foreign");
        });

        modelBuilder.Entity<StockInvoice>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("stock_invoices");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.Name)
                .HasMaxLength(255)
                .HasColumnName("name");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
        });

        modelBuilder.Entity<Supplier>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("suppliers");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.Address)
                .HasColumnType("text")
                .HasColumnName("address");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.DeletedAt)
                .HasColumnType("timestamp")
                .HasColumnName("deleted_at");
            entity.Property(e => e.Email)
                .HasMaxLength(255)
                .HasColumnName("email");
            entity.Property(e => e.IsActive)
                .IsRequired()
                .HasDefaultValueSql("'1'")
                .HasColumnName("is_active");
            entity.Property(e => e.Name)
                .HasMaxLength(255)
                .HasColumnName("name");
            entity.Property(e => e.Notes)
                .HasColumnType("text")
                .HasColumnName("notes");
            entity.Property(e => e.Phone)
                .HasMaxLength(255)
                .HasColumnName("phone");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
        });

        modelBuilder.Entity<SupplierSupply>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("supplier_supplies");

            entity.HasIndex(e => e.SupplierId, "supplier_supplies_supplier_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.DeletedAt)
                .HasColumnType("timestamp")
                .HasColumnName("deleted_at");
            entity.Property(e => e.Description)
                .HasColumnType("text")
                .HasColumnName("description");
            entity.Property(e => e.PaidAmount)
                .HasPrecision(12, 2)
                .HasColumnName("paid_amount");
            entity.Property(e => e.ReceiptImage)
                .HasMaxLength(255)
                .HasColumnName("receipt_image");
            entity.Property(e => e.Reference)
                .HasMaxLength(255)
                .HasColumnName("reference");
            entity.Property(e => e.RemainingAmount)
                .HasPrecision(12, 2)
                .HasColumnName("remaining_amount");
            entity.Property(e => e.SuppliedAt).HasColumnName("supplied_at");
            entity.Property(e => e.SupplierId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("supplier_id");
            entity.Property(e => e.TotalAmount)
                .HasPrecision(12, 2)
                .HasColumnName("total_amount");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");

            entity.HasOne(d => d.Supplier).WithMany(p => p.SupplierSupplies)
                .HasForeignKey(d => d.SupplierId)
                .HasConstraintName("supplier_supplies_supplier_id_foreign");
        });

        modelBuilder.Entity<SupplierSupplyPayment>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("supplier_supply_payments");

            entity.HasIndex(e => e.SupplierSupplyId, "supplier_supply_payments_supplier_supply_id_foreign");

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.Amount)
                .HasPrecision(12, 2)
                .HasColumnName("amount");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.DeletedAt)
                .HasColumnType("timestamp")
                .HasColumnName("deleted_at");
            entity.Property(e => e.Note)
                .HasMaxLength(255)
                .HasColumnName("note");
            entity.Property(e => e.PaidAt).HasColumnName("paid_at");
            entity.Property(e => e.SupplierSupplyId)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("supplier_supply_id");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");

            entity.HasOne(d => d.SupplierSupply).WithMany(p => p.SupplierSupplyPayments)
                .HasForeignKey(d => d.SupplierSupplyId)
                .HasConstraintName("supplier_supply_payments_supplier_supply_id_foreign");
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("PRIMARY");

            entity.ToTable("users");

            entity.HasIndex(e => e.Email, "users_email_unique").IsUnique();

            entity.Property(e => e.Id)
                .HasColumnType("bigint(20) unsigned")
                .HasColumnName("id");
            entity.Property(e => e.CreatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("created_at");
            entity.Property(e => e.DeletedAt)
                .HasColumnType("timestamp")
                .HasColumnName("deleted_at");
            entity.Property(e => e.Email).HasColumnName("email");
            entity.Property(e => e.EmailVerifiedAt)
                .HasColumnType("timestamp")
                .HasColumnName("email_verified_at");
            entity.Property(e => e.Image)
                .HasMaxLength(255)
                .HasColumnName("image");
            entity.Property(e => e.Name)
                .HasMaxLength(255)
                .HasColumnName("name");
            entity.Property(e => e.Password)
                .HasMaxLength(255)
                .HasColumnName("password");
            entity.Property(e => e.RememberToken)
                .HasMaxLength(100)
                .HasColumnName("remember_token");
            entity.Property(e => e.UpdatedAt)
                .HasColumnType("timestamp")
                .HasColumnName("updated_at");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
