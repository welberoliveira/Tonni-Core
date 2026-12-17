using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class RentalAssetModel
{
    public static void Configure(ModelBuilder model)
    {
        var module = model.Entity<RentalModuleSetting>().ToTable("modulo_locacao");
        module.HasKey(row => new { row.CompanyId, row.BranchId, row.Key });
        module.Property(row => row.Key).HasMaxLength(32);
        module.Property(row => row.Version).IsConcurrencyToken();
        module.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var location = model.Entity<RentalLocation>().ToTable("local_operacional");
        location.Property(row => row.Id).ValueGeneratedNever();
        location.Property(row => row.Name).HasMaxLength(120);
        location.Property(row => row.Address).HasMaxLength(300);
        location.Property(row => row.Version).IsConcurrencyToken();
        location.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
        location.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var category = model.Entity<RentalAssetCategory>().ToTable("categoria_acervo");
        category.Property(row => row.Id).ValueGeneratedNever();
        category.Property(row => row.Name).HasMaxLength(100);
        category.Property(row => row.Description).HasMaxLength(300);
        category.Property(row => row.Version).IsConcurrencyToken();
        category.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        category.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
        category.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var profile = model.Entity<RentalAssetProfile>().ToTable("perfil_acervo_locacao");
        profile.Property(row => row.Id).ValueGeneratedNever();
        profile.Property(row => row.Category).HasMaxLength(100);
        profile.Property(row => row.DamageFee).HasPrecision(14, 2).HasDefaultValue(0m);
        profile.Property(row => row.CleaningFee).HasPrecision(14, 2).HasDefaultValue(0m);
        profile.Property(row => row.PhotoMedia).HasMaxLength(20);
        profile.Property(row => row.PhotoHash).HasMaxLength(64);
        profile.Property(row => row.Photo).HasColumnType("mediumblob");
        profile.HasIndex(row => new { row.CompanyId, row.BranchId, row.Category });
        profile.HasOne<CatalogItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        profile.HasOne(row => row.ManagedCategory).WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AssetCategoryId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("locacao_acervo_categoria_fk");
    }
}
