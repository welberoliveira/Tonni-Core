using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

public static class WaterDeliveryRouteModel
{
    internal static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> date)
    {
        var route = model.Entity<WaterDeliveryRoute>().ToTable("rota_entrega", table => table.HasCheckConstraint(db.Table("rota_entrega_valida"),
            "(completed IS NULL OR dispatched IS NOT NULL) AND (cancelled IS NULL OR dispatched IS NULL) AND (distance IS NULL OR distance >= 0)"));
        route.HasAlternateKey(row => row.SequenceNumber);
        route.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        route.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        route.HasIndex(row => new { row.CompanyId, row.BranchId, row.Day });
        route.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        route.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        route.Property(row => row.Courier).HasMaxLength(150);
        route.Property(row => row.Vehicle).HasMaxLength(100);
        route.Property(row => row.Distance).HasPrecision(10, 3);
        route.Property(row => row.CancelReason).HasMaxLength(300);
        route.Property(row => row.Submission).HasMaxLength(64);
        route.Property(row => row.DispatchConfirmation).HasMaxLength(64);
        route.Property(row => row.Version).IsConcurrencyToken();
        route.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        route.HasOne<Account>().WithMany().HasForeignKey(row => row.CourierId).OnDelete(DeleteBehavior.Restrict);

        var stop = model.Entity<WaterDeliveryStop>().ToTable("rota_entrega_parada", table =>
        {
            table.HasCheckConstraint(db.Table("rota_entrega_parada_valida"), "position > 0 AND (active_order_id IS NULL OR active_order_id = order_id)");
            table.HasCheckConstraint(db.Table("rota_entrega_falha_ck"), FailureCheck);
        });
        stop.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id })
            .HasName(db.Table("rota_entrega_parada_ordem_uk"));
        stop.HasIndex(row => new { row.RouteId, row.Position }).IsUnique();
        stop.HasIndex(row => new { row.CompanyId, row.BranchId, row.ActiveOrderId }).IsUnique();
        stop.HasIndex(row => new { row.CompanyId, row.BranchId, row.FailureOperation }).HasDatabaseName(db.Table("rota_entrega_falha_uk")).IsUnique();
        stop.Property(row => row.Address).HasMaxLength(300);
        stop.Property(row => row.District).HasMaxLength(100);
        stop.Property(row => row.Window).HasMaxLength(11);
        stop.Property(row => row.FailureAuthor).HasMaxLength(180);
        stop.Property(row => row.FailureReason).HasMaxLength(300);
        stop.HasOne<WaterDeliveryRoute>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RouteId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        stop.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        stop.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.SeparationEventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public const string FailureCheck = "(failed_at IS NULL AND failure_operation IS NULL AND failure_actor_id IS NULL AND failure_author IS NULL AND failure_reason IS NULL) OR "
        + "(failed_at IS NOT NULL AND active_order_id IS NULL AND failure_operation IS NOT NULL AND failure_actor_id IS NOT NULL AND failure_author IS NOT NULL AND failure_reason IS NOT NULL)";
}
