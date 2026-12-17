using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class RentalPublicCatalogModel
{
    internal static void Configure(ModelBuilder model, ValueConverter<DateOnly, DateTime> day)
    {
        var publication = model.Entity<RentalPublication>().ToTable("catalogo_publicacao");
        publication.Property(row => row.Id).ValueGeneratedNever();
        publication.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        publication.HasIndex(row => new { row.CompanyId, row.BranchId }).IsUnique();
        publication.Property(row => row.Version).IsConcurrencyToken();
        publication.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var storefront = model.Entity<RentalStorefront>().ToTable("catalogo_apresentacao");
        storefront.Property(row => row.Id).ValueGeneratedNever();
        storefront.Property(row => row.Version).IsConcurrencyToken();
        storefront.Property(row => row.Draft).HasColumnType("json");
        storefront.Property(row => row.Published).HasColumnType("json");
        storefront.Property(row => row.DraftBanner).HasColumnType("mediumblob");
        storefront.Property(row => row.PublicBanner).HasColumnType("mediumblob");
        storefront.Property(row => row.DraftBannerType).HasMaxLength(25);
        storefront.Property(row => row.PublicBannerType).HasMaxLength(25);
        storefront.HasOne<RentalPublication>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var equipment = model.Entity<RentalPublishedEquipment>().ToTable("catalogo_equipamento");
        equipment.Property(row => row.Id).ValueGeneratedNever();
        equipment.Property(row => row.Category).HasMaxLength(80);
        equipment.Property(row => row.Description).HasMaxLength(1000);
        equipment.Property(row => row.Contact).HasMaxLength(150);
        equipment.Property(row => row.CreateHash).HasMaxLength(64);
        equipment.Property(row => row.Version).IsConcurrencyToken();
        equipment.HasIndex(row => new { row.CompanyId, row.BranchId, row.AssetId }).IsUnique();
        equipment.HasOne<RentalPublication>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PublicationId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        equipment.HasOne<CatalogItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AssetId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var request = model.Entity<RentalPublicRequest>().ToTable("catalogo_solicitacao");
        request.Property(row => row.Id).ValueGeneratedNever();
        request.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        request.HasAlternateKey(row => row.Number);
        request.HasIndex(row => new { row.PublicationId, row.OperationId }).IsUnique();
        request.HasIndex(row => new { row.CompanyId, row.BranchId, row.Decided, row.Number });
        request.HasIndex(row => row.QuoteId).IsUnique();
        request.Property(row => row.Starts).HasConversion(day).HasColumnType("date");
        request.Property(row => row.Ends).HasConversion(day).HasColumnType("date");
        request.Property(row => row.Estimate).HasPrecision(14, 2);
        request.Property(row => row.Equipment).HasMaxLength(150);
        request.Property(row => row.Customer).HasMaxLength(150);
        request.Property(row => row.Phone).HasMaxLength(30);
        request.Property(row => row.Site).HasMaxLength(300);
        request.Property(row => row.Notes).HasMaxLength(1000);
        request.Property(row => row.SubmissionHash).HasMaxLength(64);
        request.Property(row => row.Rejection).HasMaxLength(300);
        request.Property(row => row.Version).IsConcurrencyToken();
        request.HasOne<RentalPublication>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PublicationId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<CatalogItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AssetId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<RentalQuote>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.QuoteId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<Account>().WithMany().HasForeignKey(row => row.DecidedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
