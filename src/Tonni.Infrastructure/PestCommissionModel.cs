using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestCommissionModel
{
    public static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> date)
    {
        var closing = model.Entity<PestCommissionClosing>().ToTable("manejo_comissao_fechamento");
        closing.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        closing.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        closing.HasIndex(row => new { row.CompanyId, row.BranchId, row.Month });
        closing.Property(row => row.Id).ValueGeneratedNever();
        closing.Property(row => row.Month).HasConversion(date).HasColumnType("date");
        closing.Property(row => row.PersonKey).HasMaxLength(160);
        closing.Property(row => row.Payee).HasMaxLength(150);
        closing.Property(row => row.Actor).HasMaxLength(150);
        closing.Property(row => row.ReopenedBy).HasMaxLength(150);
        closing.Property(row => row.ReopenReason).HasMaxLength(350);
        closing.Property(row => row.Version).IsConcurrencyToken();
        closing.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);

        var item = model.Entity<PestCommissionClosingItem>().ToTable("manejo_comissao_item");
        item.HasKey(row => new { row.CompanyId, row.BranchId, row.ClosingId, row.ExpenseId });
        item.Property(row => row.Category).HasMaxLength(20);
        item.Property(row => row.Description).HasMaxLength(250);
        item.Property(row => row.Amount).HasPrecision(16, 2);
        item.HasOne<PestCommissionClosing>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClosingId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<PestExpense>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ExpenseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var payout = model.Entity<PestCommissionPayout>().ToTable("manejo_comissao_repasse");
        payout.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        payout.Property(row => row.Id).ValueGeneratedNever();
        payout.Property(row => row.PaidOn).HasConversion(date).HasColumnType("date");
        payout.Property(row => row.Actor).HasMaxLength(150);
        payout.Property(row => row.Method).HasMaxLength(40);
        payout.Property(row => row.Reference).HasMaxLength(150);
        payout.Property(row => row.Amount).HasPrecision(16, 2);
        payout.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        payout.HasOne<PestCommissionClosing>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClosingId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var expense = model.Entity<PestExpense>();
        expense.Property(row => row.CommissionMonth).HasConversion(date).HasColumnType("date");
        expense.Property(row => row.CommissionCategory).HasMaxLength(20);
        expense.HasIndex(row => new { row.CompanyId, row.BranchId, row.Kind, row.CommissionMonth })
            .HasDatabaseName(db.Table("manejo_comissao_periodo_idx"));
        expense.HasOne<Account>().WithMany().HasForeignKey(row => row.CommissionPersonId)
            .HasConstraintName(db.Table("manejo_comissao_pessoa_fk")).OnDelete(DeleteBehavior.Restrict);
        expense.HasOne<PestCommissionClosing>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CommissionClosingId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName(db.Table("manejo_comissao_despesa_fk")).OnDelete(DeleteBehavior.Restrict);
        model.Entity<PestExpensePayment>().HasOne<PestCommissionPayout>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CommissionPayoutId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName(db.Table("manejo_comissao_baixa_fk")).OnDelete(DeleteBehavior.Restrict);
    }
}
