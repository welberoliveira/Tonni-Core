using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SolarCommercialModel
{
    internal static void Configure(ModelBuilder model, string opportunityConstraint)
    {
        var asset = model.Entity<SolarCommercialAsset>().ToTable("material_comercial_solar");
        asset.Property(row => row.Id).ValueGeneratedNever();
        asset.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        asset.Property(row => row.Kind).HasMaxLength(30);
        asset.HasAlternateKey(row => row.Number);
        asset.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        asset.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var revision = model.Entity<SolarCommercialRevision>().ToTable("revisao_comercial_solar");
        revision.Property(row => row.Id).ValueGeneratedNever();
        revision.Property(row => row.Version).IsConcurrencyToken();
        revision.Property(row => row.Name).HasMaxLength(150);
        revision.Property(row => row.Channel).HasMaxLength(100);
        revision.Property(row => row.Body).HasMaxLength(6000);
        revision.Property(row => row.ReviewOn)
            .HasConversion(value => value.HasValue ? value.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
                value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null).HasColumnType("date");
        revision.Property(row => row.Author).HasMaxLength(150);
        revision.Property(row => row.Publisher).HasMaxLength(150);
        revision.Property(row => row.CreateHash).HasMaxLength(64);
        revision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.AssetId, row.Number }).IsUnique();
        revision.Property<string?>("ActiveDraft").HasMaxLength(36)
            .HasComputedColumnSql("CASE WHEN published IS NULL AND archived = 0 THEN asset_id ELSE NULL END", stored: true);
        revision.HasIndex(nameof(SolarCommercialRevision.CompanyId), nameof(SolarCommercialRevision.BranchId), "ActiveDraft").IsUnique();
        revision.HasOne<SolarCommercialAsset>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AssetId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        model.Entity<SolarOpportunity>().HasOne<SolarCommercialRevision>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CampaignRevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName(opportunityConstraint)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
