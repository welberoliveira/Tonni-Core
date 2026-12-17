using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestMonitoringModel
{
    public static void Configure(ModelBuilder model)
    {
        var asset = model.Entity<PestAsset>().ToTable("manejo_cadastro");
        asset.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id });
        asset.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        asset.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        asset.HasIndex(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Category, row.Active });
        asset.Property(row => row.Category).HasMaxLength(40);
        asset.Property(row => row.Name).HasMaxLength(150);
        asset.Property(row => row.Reference).HasMaxLength(50);
        asset.Property(row => row.Notes).HasMaxLength(1500);
        asset.Property(row => row.Version).IsConcurrencyToken();
        asset.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        asset.HasOne<ClientAddress>().WithMany().HasForeignKey(row => row.AddressId).OnDelete(DeleteBehavior.Restrict);
        asset.HasOne<PestAsset>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.AreaId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var inspection = model.Entity<PestInspection>().ToTable("manejo_inspecao");
        inspection.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        inspection.HasIndex(row => new { row.CompanyId, row.BranchId, row.RecorderId, row.OperationId }).IsUnique();
        inspection.HasIndex(row => new { row.CompanyId, row.BranchId, row.PointId, row.InspectedOn });
        inspection.HasIndex(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.InspectedOn });
        inspection.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId });
        inspection.Property(row => row.Client).HasMaxLength(180);
        inspection.Property(row => row.Site).HasMaxLength(150);
        inspection.Property(row => row.Area).HasMaxLength(205);
        inspection.Property(row => row.Point).HasMaxLength(205);
        inspection.Property(row => row.Pest).HasMaxLength(205);
        inspection.Property(row => row.Recorder).HasMaxLength(150);
        inspection.Property(row => row.Reviewer).HasMaxLength(150);
        inspection.Property(row => row.Evidence).HasMaxLength(35);
        inspection.Property(row => row.Status).HasMaxLength(25);
        inspection.Property(row => row.Action).HasColumnType("text");
        inspection.Property(row => row.Review).HasColumnType("text");
        inspection.Property(row => row.CancellationReason).HasMaxLength(400);
        inspection.Property(row => row.InspectedOn).HasConversion(date).HasColumnType("date");
        inspection.Property(row => row.Version).IsConcurrencyToken();
        inspection.HasOne<PestAsset>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.PointId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        inspection.HasOne<PestAsset>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.AreaId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        inspection.HasOne<PestAsset>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.PestId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        inspection.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        inspection.HasOne<Account>().WithMany().HasForeignKey(row => row.RecorderId).OnDelete(DeleteBehavior.Restrict);
    }
}
