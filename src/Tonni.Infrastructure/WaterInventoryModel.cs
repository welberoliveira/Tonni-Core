using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WaterInventoryModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var profile = model.Entity<WaterProductProfile>().ToTable("perfil_produto_entrega", table =>
            table.HasCheckConstraint(db.Table("perfil_produto_entrega_valido"), "minimum_stock >= 0"));
        profile.Property(row => row.Category).HasMaxLength(20);
        profile.Property(row => row.Packaging).HasMaxLength(100);
        profile.Property(row => row.Capacity).HasMaxLength(50);
        profile.HasOne<StockItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var supplier = model.Entity<WaterSupplier>().ToTable("fornecedor_entrega");
        supplier.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        supplier.HasAlternateKey(row => row.SequenceNumber).HasName(db.Table("fornecedor_entrega_numero_unico"));
        supplier.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        supplier.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
        supplier.Property(row => row.Name).HasMaxLength(150);
        supplier.Property(row => row.Phone).HasMaxLength(30);
        supplier.Property(row => row.TaxId).HasMaxLength(14);
        supplier.Property(row => row.WhatsApp).HasMaxLength(16);
        supplier.Property(row => row.BusinessArea).HasMaxLength(150);
        supplier.Property(row => row.Version).IsConcurrencyToken();

        var purchase = model.Entity<WaterPurchase>().ToTable("compra_entrega", table =>
            table.HasCheckConstraint(db.Table("compra_entrega_valida"), "quantity > 0 AND (value IS NULL OR value >= 0) AND (received IS NULL OR cancelled IS NULL)"));
        purchase.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        purchase.HasAlternateKey(row => row.SequenceNumber);
        purchase.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        purchase.HasIndex(row => new { row.CompanyId, row.BranchId, row.CreatedBy, row.CreateOperation }).IsUnique();
        purchase.HasIndex(row => new { row.CompanyId, row.BranchId, row.SupplierId, row.Received, row.Cancelled });
        purchase.Property(row => row.Value).HasPrecision(16, 2);
        purchase.Property(row => row.Expected).HasConversion(date).HasColumnType("date");
        purchase.Property(row => row.Received).HasConversion(date).HasColumnType("date");
        purchase.Property(row => row.Version).IsConcurrencyToken();
        purchase.Property(row => row.CreateStamp).HasMaxLength(64);
        purchase.Property(row => row.SupplierName).HasMaxLength(150);
        purchase.Property(row => row.CancelReason).HasMaxLength(300);
        purchase.HasOne<WaterSupplier>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SupplierId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        purchase.HasOne<StockItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProductId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        purchase.HasOne<Account>().WithMany().HasForeignKey(row => row.CreatedBy).OnDelete(DeleteBehavior.Restrict);

        var movement = model.Entity<WaterStockMovement>().ToTable("movimento_entrega", table =>
            table.HasCheckConstraint(db.Table("movimento_entrega_valido"), "quantity >= 0 AND `before` >= 0 AND `after` >= 0 AND `after` - `before` = delta"));
        movement.HasAlternateKey(row => row.SequenceNumber);
        movement.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasName(db.Table("movimento_entrega_escopo_unico"));
        movement.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.ActorId, row.OperationId }).IsUnique();
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.EventId, row.Kind }).IsUnique();
        movement.HasIndex(row => row.PurchaseId).IsUnique();
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProductId, row.Day, row.SequenceNumber });
        movement.Property(row => row.Kind).HasMaxLength(20);
        movement.Property(row => row.Note).HasMaxLength(300);
        movement.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        movement.HasOne<StockItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProductId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<WaterPurchase>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PurchaseId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);

        var cost = model.Entity<WaterStockCost>().ToTable("custo_entrada_entrega", table =>
            table.HasCheckConstraint(db.Table("custo_entrada_entrega_valido"), "total >= 0"));
        cost.Property(row => row.Id).ValueGeneratedNever();
        cost.Property(row => row.Total).HasPrecision(16, 2);
        cost.Property(row => row.Note).HasMaxLength(300);
        cost.Property(row => row.Version).IsConcurrencyToken();
        cost.HasOne<WaterStockMovement>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        cost.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
