using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WorkshopExpenseModel
{
    internal static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> date)
    {
        var plan = model.Entity<WorkshopExpensePlan>();
        plan.ToTable("despesa_recorrente_oficina").HasKey(row => new { row.CompanyId, row.BranchId, row.Id });
        plan.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique()
            .HasDatabaseName(db.Table("despesa_recorrente_numero_unico"));
        plan.Property(row => row.Number).HasColumnType("smallint unsigned");
        plan.Property(row => row.Description).HasMaxLength(250);
        plan.Property(row => row.Category).HasMaxLength(80);
        plan.Property(row => row.Reference).HasMaxLength(150);
        plan.Property(row => row.Amount).HasPrecision(16, 2);
        plan.Property(row => row.FirstDue).HasConversion(date).HasColumnType("date");
        plan.Property(row => row.EndsOn).HasConversion(date).HasColumnType("date");
        plan.Property(row => row.Submission).HasMaxLength(64);
        plan.Property(row => row.Version).IsConcurrencyToken();
        plan.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        plan.HasOne<WorkshopSupplier>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SupplierId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var payable = model.Entity<WorkshopPayable>();
        payable.Property(row => row.ExpenseCategory).HasMaxLength(80);
        payable.Property(row => row.ExpenseDueOn).HasConversion(date).HasColumnType("date");
        payable.HasIndex(row => new { row.CompanyId, row.BranchId, row.ExpensePlanId, row.ExpenseDueOn }).IsUnique()
            .HasDatabaseName(db.Table("despesa_recorrente_vencimento_unico"));
        payable.HasOne<WorkshopExpensePlan>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ExpensePlanId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("conta_despesa_recorrente_fk"));
    }
}
