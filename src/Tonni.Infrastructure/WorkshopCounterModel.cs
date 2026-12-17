using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WorkshopCounterModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var sale = model.Entity<WorkshopCounterSale>().ToTable("balcao_venda", table => table.HasCheckConstraint(db.Table("balcao_venda_valida"),
            "subtotal > 0 AND discount >= 0 AND total = subtotal - discount AND total > 0 "
            + "AND ((posted IS NULL AND sale_day IS NULL) OR (posted IS NOT NULL AND sale_day IS NOT NULL)) "
            + "AND (refund_day IS NULL OR (sale_day IS NOT NULL AND cancelled IS NOT NULL AND refund_day >= sale_day))"));
        sale.HasAlternateKey(row => row.SequenceNumber);
        sale.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        sale.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        sale.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        sale.HasIndex(row => new { row.CompanyId, row.BranchId, row.SaleDay });
        sale.HasIndex(row => new { row.CompanyId, row.BranchId, row.RefundDay });
        sale.Property(row => row.SaleDay).HasConversion(date).HasColumnType("date");
        sale.Property(row => row.RefundDay).HasConversion(date).HasColumnType("date");
        sale.Property(row => row.Subtotal).HasPrecision(16, 2);
        sale.Property(row => row.Total).HasPrecision(16, 2);
        sale.Property(row => row.Discount).HasPrecision(16, 2);
        sale.Property(row => row.Submission).HasMaxLength(64);
        sale.Property(row => row.Client).HasMaxLength(150);
        sale.Property(row => row.Reference).HasMaxLength(120);
        sale.Property(row => row.ReceiptFooter).HasMaxLength(180);
        sale.Property(row => row.Method).HasMaxLength(30);
        sale.Property(row => row.Cashier).HasMaxLength(150);
        sale.Property(row => row.CancelActor).HasMaxLength(150);
        sale.Property(row => row.CancelReason).HasMaxLength(300);
        sale.Property(row => row.Version).IsConcurrencyToken();
        sale.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        sale.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        sale.HasOne<Account>().WithMany().HasForeignKey(row => row.CashierId).OnDelete(DeleteBehavior.Restrict);

        var item = model.Entity<WorkshopCounterItem>().ToTable("balcao_venda_item", table => table.HasCheckConstraint(db.Table("balcao_item_valido"),
            "number > 0 AND quantity > 0 AND unit_price > 0 AND total > 0 "
            + "AND (movement_id IS NULL OR material_id IS NOT NULL) AND (return_movement_id IS NULL OR movement_id IS NOT NULL)"));
        item.HasKey(row => new { row.CompanyId, row.BranchId, row.SaleId, row.Number });
        item.Property(row => row.MaterialCode).HasMaxLength(40);
        item.Property(row => row.Description).HasMaxLength(150);
        item.Property(row => row.Quantity).HasPrecision(16, 3);
        item.Property(row => row.UnitPrice).HasPrecision(16, 2);
        item.Property(row => row.Total).HasPrecision(16, 2);
        item.HasOne<WorkshopCounterSale>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SaleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<WorkshopMaterial>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.MaterialId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        var movement = model.Entity<WorkshopMaterialMovement>();
        movement.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.MaterialId, row.Id }).HasName(db.Table("mat_mov_balcao_escopo"));
        item.HasOne<WorkshopMaterialMovement>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.MaterialId, Id = row.MovementId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.MaterialId, row.Id }).HasConstraintName(db.Table("balcao_item_saida_fk"))
            .OnDelete(DeleteBehavior.Restrict);
        item.HasOne<WorkshopMaterialMovement>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.MaterialId, Id = row.ReturnMovementId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.MaterialId, row.Id }).HasConstraintName(db.Table("balcao_item_retorno_fk"))
            .OnDelete(DeleteBehavior.Restrict);
    }
}
