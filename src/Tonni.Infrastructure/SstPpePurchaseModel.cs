using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstPpePurchaseModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var purchase = model.Entity<SstPpePurchase>().ToTable("epi_compra");
        purchase.Property(row => row.Id).ValueGeneratedNever();
        purchase.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        purchase.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        purchase.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderedOn });
        purchase.Property(row => row.Supplier).HasMaxLength(150);
        purchase.Property(row => row.Reference).HasMaxLength(100);
        purchase.Property(row => row.Notes).HasMaxLength(400);
        purchase.Property(row => row.Status).HasMaxLength(30);
        purchase.Property(row => row.CreationHash).HasMaxLength(64);
        purchase.Property(row => row.CancellationReason).HasMaxLength(400);
        purchase.Property(row => row.CanceledBy).HasMaxLength(150);
        purchase.Property(row => row.OrderedOn).HasConversion(date).HasColumnType("date");
        purchase.Property(row => row.ExpectedOn).HasConversion(date).HasColumnType("date");
        purchase.Property(row => row.Version).IsConcurrencyToken();
        purchase.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var item = model.Entity<SstPpePurchaseItem>().ToTable("epi_compra_item", table =>
            table.HasCheckConstraint("epi_compra_quantidade_ck", "quantity > 0 AND received >= 0 AND received <= quantity AND unit_price >= 0"));
        item.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.PurchaseId, row.Id }).HasName("sst_epi_compra_item_escopo");
        item.Property(row => row.Equipment).HasMaxLength(120);
        item.Property(row => row.Approval).HasMaxLength(20);
        item.Property(row => row.UnitPrice).HasPrecision(10, 2);
        item.HasOne<SstPpePurchase>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PurchaseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var receipt = model.Entity<SstPpePurchaseReceipt>().ToTable("epi_compra_recebimento");
        receipt.Property(row => row.Id).ValueGeneratedNever();
        receipt.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.PurchaseId, row.Id }).HasName("sst_epi_compra_rec_escopo");
        receipt.HasIndex(row => new { row.CompanyId, row.BranchId, row.PurchaseId, row.Number }).IsUnique();
        receipt.Property(row => row.Reference).HasMaxLength(100);
        receipt.Property(row => row.InputHash).HasMaxLength(64);
        receipt.Property(row => row.Author).HasMaxLength(150);
        receipt.Property(row => row.ReceivedOn).HasConversion(date).HasColumnType("date");
        receipt.HasOne<SstPpePurchase>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PurchaseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var line = model.Entity<SstPpePurchaseReceiptItem>().ToTable("epi_compra_rec_item", table =>
            table.HasCheckConstraint("epi_compra_rec_quantidade_ck", "quantity > 0"));
        line.HasIndex(row => new { row.ReceiptId, row.ItemId, row.LotId }).IsUnique();
        line.HasIndex(row => row.MovementId).IsUnique();
        line.HasOne<SstPpePurchaseReceipt>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.PurchaseId, Id = row.ReceiptId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.PurchaseId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        line.HasOne<SstPpePurchaseItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.PurchaseId, Id = row.ItemId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.PurchaseId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        line.HasOne<SstPpeMovement>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.LotId, Id = row.MovementId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.LotId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
