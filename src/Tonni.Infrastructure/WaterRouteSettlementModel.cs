using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WaterRouteSettlementModel
{
    public static void Configure(ModelBuilder model, TonniDb db, ValueConverter<DateOnly, DateTime> date)
    {
        var settlement = model.Entity<WaterRouteSettlement>().ToTable("rota_entrega_fechamento", table =>
            table.HasCheckConstraint(db.Table("rota_fechamento_valido"),
                "revision > 0 AND ((reopened_at IS NULL AND reopened_by_id IS NULL AND reopen_reason IS NULL) OR "
                + "(reopened_at IS NOT NULL AND reopened_by_id IS NOT NULL AND CHAR_LENGTH(reopen_reason) > 0))"));
        settlement.HasIndex(row => new { row.CompanyId, row.BranchId, row.RouteId, row.Revision }).IsUnique();
        settlement.Property<Guid?>("ActiveRouteId").HasComputedColumnSql("CASE WHEN reopened_at IS NULL THEN route_id ELSE NULL END", stored: true);
        settlement.HasIndex("CompanyId", "BranchId", "ActiveRouteId").IsUnique();
        settlement.Property(row => row.Cutoff).HasConversion(date).HasColumnType("date");
        settlement.Property(row => row.Author).HasMaxLength(150);
        settlement.Property(row => row.Fingerprint).HasMaxLength(64);
        settlement.Property(row => row.Snapshot).HasColumnType("longtext");
        settlement.Property(row => row.ReopenedBy).HasMaxLength(150);
        settlement.Property(row => row.ReopenReason).HasMaxLength(350);
        settlement.HasOne<WaterDeliveryRoute>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RouteId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        settlement.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
        settlement.HasOne<Account>().WithMany().HasForeignKey(row => row.ReopenedById).OnDelete(DeleteBehavior.Restrict);
    }
}
