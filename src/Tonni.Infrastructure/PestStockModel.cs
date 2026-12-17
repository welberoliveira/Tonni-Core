using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestStockModel
{
    public static void Configure(ModelBuilder model)
    {
        model.Entity<WorkOrder>().Property(row => row.UsesPestStock).HasDefaultValue(false);
        var lot = model.Entity<PestStockLot>().ToTable("manejo_lote");
        lot.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        lot.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        lot.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        lot.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProductId, row.Batch, row.Depot }).IsUnique();
        lot.Property(row => row.Batch).HasMaxLength(80);
        lot.Property(row => row.Depot).HasMaxLength(120);
        lot.Property(row => row.Unit).HasMaxLength(20);
        lot.Property(row => row.Supplier).HasMaxLength(150);
        lot.Property(row => row.Version).IsConcurrencyToken();
        lot.Property(row => row.Balance).HasPrecision(16, 3);
        lot.Property(row => row.ExpiresOn).HasConversion(new ValueConverter<DateOnly, DateTime>(
            day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value))).HasColumnType("date");
        lot.HasOne<CatalogItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProductId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var movement = model.Entity<PestStockMovement>().ToTable("manejo_movimento");
        movement.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.LotId, row.Id }).HasName("dedet_movimento_lote_escopo");
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.EventId }).IsUnique();
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.LotId, row.Created });
        movement.Property(row => row.Kind).HasMaxLength(24);
        movement.Property(row => row.Product).HasMaxLength(150);
        movement.Property(row => row.Batch).HasMaxLength(80);
        movement.Property(row => row.Depot).HasMaxLength(120);
        movement.Property(row => row.Unit).HasMaxLength(20);
        movement.Property(row => row.Reason).HasMaxLength(400);
        movement.Property(row => row.Quantity).HasPrecision(16, 3);
        movement.Property(row => row.Balance).HasPrecision(16, 3);
        movement.HasOne<PestStockLot>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.LotId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<PestAsset>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.PointId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);

        var purchase = model.Entity<PestProductPurchase>().ToTable("manejo_compra_produto");
        purchase.Property(row => row.Id).ValueGeneratedNever();
        purchase.HasIndex(row => new { row.CompanyId, row.BranchId, row.Day });
        purchase.Property(row => row.Day).HasConversion(new ValueConverter<DateOnly, DateTime>(
            day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value))).HasColumnType("date");
        purchase.Property(row => row.Supplier).HasMaxLength(150);
        purchase.Property(row => row.Reference).HasMaxLength(100);
        purchase.Property(row => row.UnitCost).HasPrecision(13, 4);
        purchase.Property(row => row.Amount).HasPrecision(16, 2);
        purchase.HasOne<PestStockMovement>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.LotId, row.Id })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.LotId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        purchase.HasOne<PestStockMovement>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.LotId, Id = row.ReversalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.LotId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var reference = model.Entity<PestServiceCost>().ToTable("manejo_servico_custo");
        reference.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
        reference.Property(row => row.Name).HasMaxLength(150);
        reference.Property(row => row.Minimum).HasPrecision(13, 2);
        reference.Property(row => row.PerArea).HasPrecision(13, 4);
        reference.Property(row => row.Version).IsConcurrencyToken();

        var file = model.Entity<PestLotFile>().ToTable("manejo_lote_arquivo");
        file.HasIndex(row => new { row.CompanyId, row.BranchId, row.LotId, row.OperationId }).IsUnique();
        file.Property(row => row.Name).HasMaxLength(150);
        file.Property(row => row.MediaType).HasMaxLength(80);
        file.Property(row => row.ObjectKey).HasMaxLength(350);
        file.HasOne<PestStockLot>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.LotId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
