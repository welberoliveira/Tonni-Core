using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ExtinguisherRouteModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var date = new ValueConverter<DateOnly, DateTime>(value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var carrier = model.Entity<WorkshopCarrier>().ToTable("transportadora_oficina");
        carrier.HasKey(row => new { row.CompanyId, row.BranchId, row.Id });
        carrier.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique().HasDatabaseName(db.Table("transportadora_numero_unico"));
        carrier.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name, row.City }).IsUnique().HasDatabaseName(db.Table("transportadora_nome_cidade"));
        carrier.Property(row => row.Number).HasColumnType("smallint unsigned");
        carrier.Property(row => row.Name).HasMaxLength(150);
        carrier.Property(row => row.City).HasMaxLength(100);
        carrier.Property(row => row.Address).HasMaxLength(250);
        carrier.Property(row => row.Phone).HasMaxLength(30);
        carrier.Property(row => row.AlternatePhone).HasMaxLength(30);
        carrier.Property(row => row.Submission).HasMaxLength(64);
        carrier.Property(row => row.Version).IsConcurrencyToken();
        carrier.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var route = model.Entity<ExtinguisherRoute>().ToTable("rota_coleta", table => table.HasCheckConstraint(db.Table("rota_coleta_valida"),
            "(completed IS NULL OR (dispatched IS NOT NULL AND cancelled IS NULL)) AND (distance IS NULL OR distance >= 0)"));
        route.HasAlternateKey(row => row.SequenceNumber);
        route.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        route.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        route.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        route.HasIndex(row => new { row.CompanyId, row.BranchId, row.Day });
        route.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        route.Property(row => row.Distance).HasPrecision(10, 3);
        route.Property(row => row.Technician).HasMaxLength(150);
        route.Property(row => row.CarrierName).HasMaxLength(150);
        route.Property(row => row.CarrierPhone).HasMaxLength(30);
        route.HasOne<WorkshopCarrier>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CarrierId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("rota_transportadora_escopo_fk"));
        route.Property(row => row.CancelReason).HasMaxLength(300);
        route.Property(row => row.Submission).HasMaxLength(64);
        route.Property(row => row.Version).IsConcurrencyToken();
        route.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        route.HasOne<Account>().WithMany().HasForeignKey(row => row.TechnicianId).OnDelete(DeleteBehavior.Restrict);

        var stop = model.Entity<ExtinguisherRouteStop>().ToTable("rota_coleta_parada", table => table.HasCheckConstraint(db.Table("rota_coleta_parada_valida"),
            "position > 0 AND (active_order_id IS NULL OR (active_order_id = order_id AND event_id IS NULL)) "
            + "AND ((event_id IS NULL AND confirmed_on IS NULL) OR (event_id IS NOT NULL AND confirmed_on IS NOT NULL))"));
        stop.HasIndex(row => new { row.RouteId, row.Position }).IsUnique();
        stop.HasIndex(row => new { row.CompanyId, row.BranchId, row.ActiveOrderId }).IsUnique();
        stop.Property(row => row.ConfirmedOn).HasConversion(date).HasColumnType("date");
        stop.Property(row => row.Stage).HasMaxLength(20);
        stop.Property(row => row.Client).HasMaxLength(150);
        stop.Property(row => row.Address).HasMaxLength(600);
        stop.Property(row => row.Window).HasMaxLength(11);
        stop.HasOne<ExtinguisherRoute>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RouteId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        stop.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        stop.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
