using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WorkshopPurchaseModel
{
    public static void ConfigureSupplier(ModelBuilder model)
    {
        var supplier = model.Entity<WorkshopSupplier>();
        supplier.ToTable("fornecedor_oficina").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        supplier.HasIndex(row => new { row.CompanyId, row.BranchId, row.TaxId }).IsUnique();
        supplier.Property(row => row.Name).HasMaxLength(150);
        supplier.Property(row => row.TaxId).HasMaxLength(14);
        supplier.Property(row => row.Category).HasMaxLength(100);
        supplier.Property(row => row.Phone).HasMaxLength(30);
        supplier.Property(row => row.WhatsApp).HasMaxLength(30);
        supplier.Property(row => row.Email).HasMaxLength(254);
        supplier.Property(row => row.City).HasMaxLength(150);
        supplier.Property(row => row.Address).HasMaxLength(250);
        supplier.Property(row => row.Note).HasMaxLength(1200);
        supplier.Property(row => row.Version).IsConcurrencyToken();
    }

    public static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> date)
    {
        ConfigureSupplier(model);
        var purchase = model.Entity<WorkshopPurchase>();
        purchase.ToTable("compra_oficina").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        purchase.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("compra_oficina_numero_unico"));
        purchase.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        purchase.Property(row => row.SupplierName).HasMaxLength(150);
        purchase.Property(row => row.OrderedOn).HasConversion(date).HasColumnType("date");
        purchase.Property(row => row.ExpectedOn).HasConversion(date).HasColumnType("date");
        purchase.Property(row => row.LastReceivedOn).HasConversion(date).HasColumnType("date");
        purchase.Property(row => row.Total).HasPrecision(16, 2);
        purchase.Property(row => row.Freight).HasPrecision(16, 2);
        purchase.Property(row => row.Payment).HasMaxLength(100);
        purchase.Property(row => row.Status).HasMaxLength(20);
        purchase.Property(row => row.CancelReason).HasMaxLength(350);
        purchase.Property(row => row.Version).IsConcurrencyToken();
        purchase.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderedOn });
        purchase.HasOne<WorkshopSupplier>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SupplierId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var line = model.Entity<WorkshopPurchaseLine>();
        line.ToTable("compra_oficina_item").HasKey(row => new { row.CompanyId, row.BranchId, row.PurchaseId, row.MaterialId });
        line.Property(row => row.MaterialName).HasMaxLength(150);
        line.Property(row => row.Ordered).HasPrecision(16, 3);
        line.Property(row => row.Received).HasPrecision(16, 3);
        line.HasOne<WorkshopPurchase>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PurchaseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        line.HasOne<WorkshopMaterial>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.MaterialId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var receipt = model.Entity<WorkshopPurchaseReceipt>();
        receipt.ToTable("compra_oficina_entrada").HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        receipt.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("compra_oficina_entrada_numero_unico"));
        receipt.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        receipt.Property(row => row.ReceivedOn).HasConversion(date).HasColumnType("date");
        receipt.Property(row => row.Reference).HasMaxLength(200);
        receipt.Property(row => row.Fingerprint).HasMaxLength(64);
        receipt.HasOne<WorkshopPurchase>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PurchaseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        receipt.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
