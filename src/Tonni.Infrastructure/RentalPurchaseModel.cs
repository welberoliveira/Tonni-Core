using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class RentalPurchaseModel
{
    public static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> date)
    {
        var purchase = model.Entity<RentalPurchase>();
        purchase.ToTable("compra_locacao").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        purchase.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("compra_locacao_numero_unico"));
        purchase.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        purchase.Property(row => row.OrderedOn).HasConversion(date).HasColumnType("date");
        purchase.Property(row => row.DueOn).HasConversion(date).HasColumnType("date");
        purchase.Property(row => row.LastReceivedOn).HasConversion(date).HasColumnType("date");
        purchase.Property(row => row.Supplier).HasMaxLength(150);
        purchase.Property(row => row.Reference).HasMaxLength(150);
        purchase.Property(row => row.Status).HasMaxLength(32);
        purchase.Property(row => row.Reason).HasMaxLength(350);
        purchase.Property(row => row.Submission).HasMaxLength(64);
        purchase.Property(row => row.Total).HasPrecision(16, 2);
        purchase.Property(row => row.ReceivedTotal).HasPrecision(16, 2);
        purchase.Property(row => row.Version).IsConcurrencyToken();
        purchase.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderedOn });
        purchase.HasIndex(row => new { row.CompanyId, row.BranchId, row.SupplierId, row.Status });
        purchase.HasOne<WorkshopSupplier>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SupplierId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        purchase.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var line = model.Entity<RentalPurchaseLine>();
        line.ToTable("compra_locacao_item").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.PurchaseId, row.Id });
        line.HasIndex(row => new { row.CompanyId, row.BranchId, row.PurchaseId, row.Number }).IsUnique();
        line.Property(row => row.Description).HasMaxLength(150);
        line.Property(row => row.UnitPrice).HasPrecision(16, 2);
        line.HasOne<RentalPurchase>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PurchaseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var receipt = model.Entity<RentalPurchaseReceipt>();
        receipt.ToTable("compra_locacao_recebimento").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        receipt.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("compra_locacao_rec_numero_unico"));
        receipt.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        receipt.Property(row => row.ReceivedOn).HasConversion(date).HasColumnType("date");
        receipt.Property(row => row.Author).HasMaxLength(150);
        receipt.Property(row => row.Reference).HasMaxLength(150);
        receipt.Property(row => row.Submission).HasMaxLength(64);
        receipt.HasOne<RentalPurchaseLine>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.PurchaseId, Id = row.LineId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.PurchaseId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        receipt.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var asset = model.Entity<RentalPurchasedAsset>();
        asset.ToTable("compra_locacao_acervo").HasKey(row => row.Id);
        asset.Property(row => row.Id).ValueGeneratedNever();
        asset.Property(row => row.Code).HasMaxLength(150);
        asset.HasOne<CatalogItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        asset.HasOne<RentalPurchaseReceipt>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceiptId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
