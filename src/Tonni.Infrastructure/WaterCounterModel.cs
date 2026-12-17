using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WaterCounterModel
{
    public static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> date)
    {
        model.Entity<WaterStockMovement>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasName(db.Table("movimento_entrega_escopo_unico"));
        var sale = model.Entity<WaterCounterSale>().ToTable("balcao_venda", table => table.HasCheckConstraint(db.Table("balcao_venda_valida"),
            "quantity > 0 AND unit_price > 0 AND total = unit_price * quantity AND "
            + "((method IN ('Pix', 'Dinheiro', 'Cartão') AND due_on IS NULL AND receivable_id IS NULL) OR "
            + "(method = 'A prazo' AND due_on IS NOT NULL AND due_on >= day AND client_unit_id IS NOT NULL AND receivable_id IS NOT NULL)) AND "
            + "((cancel_day IS NULL AND cancelled IS NULL AND return_movement_id IS NULL) OR "
            + "(cancel_day IS NOT NULL AND cancel_day >= day AND cancelled IS NOT NULL AND return_movement_id IS NOT NULL))"));
        sale.HasAlternateKey(row => row.SequenceNumber);
        sale.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        sale.HasIndex(row => new { row.CompanyId, row.BranchId, row.ActorId, row.OperationId }).IsUnique();
        sale.HasIndex(row => new { row.CompanyId, row.BranchId, row.Day, row.SequenceNumber });
        sale.HasIndex(row => new { row.CompanyId, row.BranchId, row.CancelDay });
        sale.HasIndex(row => row.ReceivableId).IsUnique();
        sale.HasIndex(row => row.StockMovementId).IsUnique();
        sale.HasIndex(row => row.ReturnMovementId).IsUnique();
        sale.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        sale.Property(row => row.DueOn).HasConversion(date).HasColumnType("date");
        sale.Property(row => row.CancelDay).HasConversion(date).HasColumnType("date");
        sale.Property(row => row.UnitPrice).HasPrecision(16, 2);
        sale.Property(row => row.Total).HasPrecision(16, 2);
        sale.Property(row => row.ProductCode).HasMaxLength(300);
        sale.Property(row => row.ProductName).HasMaxLength(150);
        sale.Property(row => row.ClientName).HasMaxLength(150);
        sale.Property(row => row.Method).HasMaxLength(30);
        sale.Property(row => row.Actor).HasMaxLength(150);
        sale.Property(row => row.CancelActor).HasMaxLength(150);
        sale.Property(row => row.CancelReason).HasMaxLength(300);
        sale.Property(row => row.Submission).HasMaxLength(64);
        sale.Property(row => row.ReceiptFooter).HasMaxLength(180);
        sale.Property(row => row.Version).IsConcurrencyToken();
        sale.HasOne<StockItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProductId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        sale.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        sale.HasOne<WorkshopReceivable>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceivableId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        sale.HasOne<WaterStockMovement>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.StockMovementId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        sale.HasOne<WaterStockMovement>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReturnMovementId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        sale.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
