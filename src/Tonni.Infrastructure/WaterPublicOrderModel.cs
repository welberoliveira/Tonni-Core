using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WaterPublicOrderModel
{
    public static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> date)
    {
        var link = model.Entity<WaterPublicLink>().ToTable("pedido_publico_link");
        link.HasAlternateKey(row => row.SequenceNumber);
        link.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        link.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        link.HasIndex(row => row.Key).IsUnique();
        link.HasIndex(row => new { row.CompanyId, row.BranchId, row.Active, row.Reference });
        link.Property(row => row.Key).HasMaxLength(32).IsUnicode(false);
        link.Property(row => row.Reference).HasMaxLength(150);
        link.Property(row => row.Placement).HasMaxLength(150);
        link.Property(row => row.Version).IsConcurrencyToken();
        link.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        link.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var item = model.Entity<WaterPublicLinkProduct>().ToTable("pedido_publico_produto");
        item.HasIndex(row => new { row.LinkId, row.ProductId }).IsUnique();
        item.HasOne<WaterPublicLink>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.LinkId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        item.HasOne<StockItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProductId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var request = model.Entity<WaterPublicRequest>().ToTable("pedido_publico_solicitacao", table => table.HasCheckConstraint(db.Table("pedido_publico_solicitacao_valida"),
            "quantity > 0 AND unit_price >= 0 AND fee >= 0 AND total = quantity * unit_price + fee AND "
            + "((decided IS NULL AND decided_by IS NULL AND order_id IS NULL AND address_id IS NULL AND reason = '') OR "
            + "(decided IS NOT NULL AND decided_by IS NOT NULL AND ((order_id IS NULL AND address_id IS NULL AND reason <> '') OR "
            + "(order_id IS NOT NULL AND address_id IS NOT NULL AND client_unit_id IS NOT NULL AND reason = ''))))"));
        request.HasAlternateKey(row => row.SequenceNumber);
        request.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        request.HasIndex(row => new { row.LinkId, row.OperationId }).IsUnique();
        request.HasIndex(row => row.OrderId).IsUnique();
        request.HasIndex(row => new { row.CompanyId, row.BranchId, row.Decided, row.Created });
        request.Property(row => row.ProductName).HasMaxLength(150);
        request.Property(row => row.Submission).HasMaxLength(64);
        request.Property(row => row.Customer).HasMaxLength(150);
        request.Property(row => row.Phone).HasMaxLength(30);
        request.Property(row => row.PostalCode).HasMaxLength(9);
        request.Property(row => row.Street).HasMaxLength(150);
        request.Property(row => row.Number).HasMaxLength(20);
        request.Property(row => row.District).HasMaxLength(100);
        request.Property(row => row.City).HasMaxLength(100);
        request.Property(row => row.State).HasMaxLength(2);
        request.Property(row => row.Mode).HasMaxLength(30);
        request.Property(row => row.Payment).HasMaxLength(30);
        request.Property(row => row.Reason).HasMaxLength(300);
        request.Property(row => row.PriceStartsOn).HasConversion(date).HasColumnType("date");
        request.Property(row => row.UnitPrice).HasPrecision(16, 2);
        request.Property(row => row.Fee).HasPrecision(16, 2);
        request.Property(row => row.Total).HasPrecision(16, 2);
        request.Property(row => row.Version).IsConcurrencyToken();
        request.HasOne<WaterPublicLink>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.LinkId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<StockItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProductId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<ClientAddress>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AddressId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<Account>().WithMany().HasForeignKey(row => row.DecidedBy).OnDelete(DeleteBehavior.Restrict);
        model.Entity<ClientAddress>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasName(db.Table("endereco_cliente_escopo_unico"));
    }
}
