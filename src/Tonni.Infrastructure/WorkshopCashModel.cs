using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WorkshopCashModel
{
    public static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> date)
    {
        var entry = model.Entity<WorkshopCashEntry>();
        entry.ToTable("caixa_lancamento").HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("caixa_lancamento_numero_unico"));
        entry.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        entry.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        entry.Property(row => row.Kind).HasMaxLength(30);
        entry.Property(row => row.Description).HasMaxLength(250);
        entry.Property(row => row.Reference).HasMaxLength(150);
        entry.Property(row => row.Author).HasMaxLength(150);
        entry.Property(row => row.Amount).HasPrecision(16, 2);
        entry.Property(row => row.Submission).HasMaxLength(64);
        entry.Property(row => row.CancelReason).HasMaxLength(350);
        entry.Property(row => row.Version).IsConcurrencyToken();
        entry.HasIndex(row => new { row.CompanyId, row.BranchId, row.Day });
        entry.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
        if (db.ProductSlug == "locacao")
        {
            var category = model.Entity<RentalFinancialCategory>().ToTable("categoria_financeira");
            category.Property(row => row.Id).ValueGeneratedNever();
            category.Property(row => row.Name).HasMaxLength(80);
            category.Property(row => row.Kind).HasMaxLength(10);
            category.Property(row => row.Description).HasMaxLength(300);
            category.Property(row => row.DreLine).HasMaxLength(24);
            category.Property(row => row.Version).IsConcurrencyToken();
            category.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
            category.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
            category.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
                .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            var adjustment = model.Entity<RentalDreAdjustment>().ToTable("dre_ajuste");
            adjustment.Property(row => row.Id).ValueGeneratedNever();
            adjustment.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("dre_ajuste_numero_unico"));
            adjustment.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
            adjustment.Property(row => row.Day).HasConversion(date).HasColumnType("date");
            adjustment.Property(row => row.Kind).HasMaxLength(16);
            adjustment.Property(row => row.Description).HasMaxLength(200);
            adjustment.Property(row => row.Amount).HasPrecision(16, 2);
            adjustment.Property(row => row.Version).IsConcurrencyToken();
            adjustment.HasIndex(row => new { row.CompanyId, row.BranchId, row.Active, row.Day });
            adjustment.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
                .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
            entry.Property(row => row.Category).HasMaxLength(80);
            entry.HasOne(row => row.ManagedCategory).WithMany()
                .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.FinancialCategoryId })
                .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName(db.Table("caixa_categoria_financeira_fk"));
            entry.Property(row => row.SupplierName).HasMaxLength(150);
            entry.HasOne<WorkshopSupplier>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SupplierId })
                .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        }
        else
        {
            entry.Ignore(row => row.Category);
            entry.Ignore(row => row.FinancialCategoryId);
            entry.Ignore(row => row.ManagedCategory);
            entry.Ignore(row => row.SupplierId);
            entry.Ignore(row => row.SupplierName);
        }

        var closing = model.Entity<WorkshopCashClosing>();
        closing.ToTable("caixa_fechamento").HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("caixa_fechamento_numero_unico"));
        closing.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        closing.Property(row => row.Month).HasConversion(date).HasColumnType("date");
        closing.Property(row => row.Author).HasMaxLength(150);
        closing.Property(row => row.CompanyName).HasMaxLength(150);
        closing.Property(row => row.BranchName).HasMaxLength(150);
        closing.Property(row => row.Fingerprint).HasMaxLength(64);
        closing.Property(row => row.Snapshot).HasColumnType("longtext");
        closing.Property(row => row.ReopenedBy).HasMaxLength(150);
        closing.Property(row => row.ReopenReason).HasMaxLength(350);
        closing.HasIndex(row => new { row.CompanyId, row.BranchId, row.Month, row.Revision }).IsUnique();
        closing.HasIndex(row => new { row.CompanyId, row.BranchId, row.ReopenedAt, row.Month });
        closing.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        closing.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}
