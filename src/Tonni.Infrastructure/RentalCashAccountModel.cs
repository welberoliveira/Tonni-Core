using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class RentalCashAccountModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var account = model.Entity<RentalCashAccount>().ToTable("caixa_conta");
        account.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        account.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
        account.Property(row => row.Name).HasMaxLength(100);
        account.Property(row => row.Kind).HasMaxLength(24);
        account.Property(row => row.Version).IsConcurrencyToken();
        account.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        model.Entity<WorkshopCashEntry>().HasOne<RentalCashAccount>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CashAccountId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("caixa_conta_lanc_fk"));
        model.Entity<WorkshopReceiptPayment>().HasOne<RentalCashAccount>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CashAccountId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("caixa_conta_baixa_fk"));
        model.Entity<WorkshopPayablePayment>().HasOne<RentalCashAccount>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CashAccountId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("caixa_conta_pgto_fk"));
    }
}
