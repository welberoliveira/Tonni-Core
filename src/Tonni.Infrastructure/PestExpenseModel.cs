using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestExpenseModel
{
    public static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> day)
    {
        var supplier = model.Entity<PestExpenseSupplier>().ToTable("manejo_fornecedor");
        supplier.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        supplier.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name });
        supplier.Property(row => row.Name).HasMaxLength(150);
        supplier.Property(row => row.TaxId).HasMaxLength(18);
        supplier.Property(row => row.Phone).HasMaxLength(30);
        supplier.Property(row => row.Email).HasMaxLength(254);
        supplier.Property(row => row.Version).IsConcurrencyToken();

        var category = model.Entity<PestExpenseCategory>().ToTable("manejo_categoria_financeira");
        category.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        category.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
        category.Property(row => row.Name).HasMaxLength(80);
        category.Property(row => row.Version).IsConcurrencyToken();

        var expense = model.Entity<PestExpense>().ToTable("manejo_despesa");
        expense.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        expense.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        expense.HasIndex(row => new { row.CompanyId, row.BranchId, row.CreatorId, row.CreateOperation }).IsUnique();
        expense.HasIndex(row => new { row.CompanyId, row.BranchId, row.DueOn });
        expense.HasIndex(row => new { row.CompanyId, row.BranchId, row.SupplierId }).HasDatabaseName(db.Table("manejo_despesa_fornecedor_idx"));
        expense.HasIndex(row => new { row.CompanyId, row.BranchId, row.CategoryId }).HasDatabaseName(db.Table("manejo_despesa_categoria_idx"));
        expense.Property(row => row.CategoryName).HasMaxLength(80);
        expense.Property(row => row.Kind).HasMaxLength(25);
        expense.Property(row => row.Payee).HasMaxLength(150);
        expense.Property(row => row.Description).HasMaxLength(250);
        expense.Property(row => row.Reference).HasMaxLength(150);
        expense.Property(row => row.CancelReason).HasMaxLength(350);
        expense.Property(row => row.Amount).HasPrecision(16, 2);
        expense.Property(row => row.Paid).HasPrecision(16, 2);
        expense.Property(row => row.IssuedOn).HasConversion(day).HasColumnType("date");
        expense.Property(row => row.DueOn).HasConversion(day).HasColumnType("date");
        expense.Property(row => row.Version).IsConcurrencyToken();
        expense.HasOne<Account>().WithMany().HasForeignKey(row => row.CreatorId).OnDelete(DeleteBehavior.Restrict);
        expense.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        expense.HasOne<WorkshopReceivable>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceivableId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        expense.HasOne<PestExpenseSupplier>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SupplierId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("manejo_despesa_fornecedor_fk"));
        expense.HasOne<PestExpenseCategory>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CategoryId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("manejo_despesa_categoria_fk"));

        var part = model.Entity<PestExpensePart>().ToTable("manejo_despesa_parcela");
        part.HasKey(row => new { row.CompanyId, row.BranchId, row.ExpenseId, row.Number });
        part.HasIndex(row => new { row.CompanyId, row.BranchId, row.DueOn });
        part.Property(row => row.DueOn).HasConversion(day).HasColumnType("date");
        part.Property(row => row.Amount).HasPrecision(16, 2);
        part.Property(row => row.Paid).HasPrecision(16, 2);
        part.HasOne<PestExpense>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ExpenseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var payment = model.Entity<PestExpensePayment>().ToTable("manejo_despesa_baixa");
        payment.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ExpenseId, row.Id });
        payment.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        payment.HasIndex(row => new { row.CompanyId, row.BranchId, row.ExpenseId, row.ReversesId }).IsUnique();
        payment.Property(row => row.Actor).HasMaxLength(150);
        payment.Property(row => row.Method).HasMaxLength(40);
        payment.Property(row => row.Reference).HasMaxLength(350);
        payment.Property(row => row.PartNumber).HasDefaultValue(1);
        payment.Property(row => row.Amount).HasPrecision(16, 2);
        payment.Property(row => row.PaidOn).HasConversion(day).HasColumnType("date");
        payment.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        payment.HasOne<PestExpense>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ExpenseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        payment.HasOne<PestExpensePart>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ExpenseId, Number = row.PartNumber })
            .HasConstraintName(db.Table("manejo_despesa_parcela_baixa_fk")).OnDelete(DeleteBehavior.Restrict);
        payment.HasOne<PestExpensePayment>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ExpenseId, Id = row.ReversesId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ExpenseId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("manejo_despesa_estorno_fk"));

        var file = model.Entity<PestExpenseFile>().ToTable("manejo_despesa_arquivo");
        file.Property(row => row.Actor).HasMaxLength(150);
        file.Property(row => row.Name).HasMaxLength(120);
        file.Property(row => row.Media).HasMaxLength(100);
        file.Property(row => row.ObjectKey).HasMaxLength(250);
        file.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        file.HasOne<PestExpense>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ExpenseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
