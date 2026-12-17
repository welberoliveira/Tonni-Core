using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class RentalMaintenanceModel
{
    internal static void Configure(ModelBuilder model)
    {
        model.Entity<CatalogItem>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        var visit = model.Entity<RentalMaintenance>().ToTable("manutencao_acervo");
        visit.Property(row => row.Id).ValueGeneratedNever();
        visit.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        visit.HasAlternateKey(row => row.Number);
        visit.Property(row => row.Version).IsConcurrencyToken();
        visit.Property(row => row.Reason).HasMaxLength(200);
        visit.Property(row => row.Notes).HasMaxLength(2000);
        visit.Property(row => row.Resolution).HasMaxLength(1000);
        visit.Property(row => row.CreateHash).HasMaxLength(64);
        visit.Property(row => row.Starts).HasConversion(value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value)).HasColumnType("date");
        visit.Property(row => row.Expected).HasConversion(value => value.HasValue ? value.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
            value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null).HasColumnType("date");
        visit.Property(row => row.ReleasedOn).HasConversion(value => value.HasValue ? value.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
            value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null).HasColumnType("date");
        visit.HasIndex(row => new { row.CompanyId, row.BranchId, row.AssetId, row.Starts });
        visit.Property<string?>("ActiveAsset").HasMaxLength(36)
            .HasComputedColumnSql("CASE WHEN finished IS NULL THEN asset_id ELSE NULL END", stored: true);
        visit.HasIndex(nameof(RentalMaintenance.CompanyId), nameof(RentalMaintenance.BranchId), "ActiveAsset").IsUnique();
        visit.HasOne<CatalogItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AssetId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.InspectionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<Account>().WithMany().HasForeignKey(row => row.ResponsibleId).OnDelete(DeleteBehavior.Restrict);
    }
}
