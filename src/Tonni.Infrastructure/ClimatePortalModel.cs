using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimatePortalModel
{
    internal static void Configure(ModelBuilder model)
    {
        var day = new ValueConverter<DateOnly, DateTime>(value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var link = model.Entity<ClimatePortalLink>().ToTable("portal_clima_link");
        link.Property(row => row.Id).ValueGeneratedNever();
        link.Property(row => row.Version).IsConcurrencyToken();
        link.Property(row => row.SecretHash).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        link.Property(row => row.Client).HasMaxLength(150);
        link.Property(row => row.Place).HasMaxLength(150);
        link.Property(row => row.Document).HasMaxLength(180);
        link.Property(row => row.Equipment).HasMaxLength(270);
        link.Property(row => row.FileName).HasMaxLength(120);
        link.Property(row => row.Pdf).HasColumnType("mediumblob");
        link.Property(row => row.ExpiresOn).HasConversion(day).HasColumnType("date");
        link.HasIndex(row => row.SecretHash).IsUnique();
        link.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        link.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        link.HasOne<ClimatePlace>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlaceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        link.HasOne<ClimateQuote>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.QuoteId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        link.HasOne<IssuedStageDocument>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.StageDocumentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName("climatizacao_portal_documento_fk").OnDelete(DeleteBehavior.Restrict);
        link.HasOne<ClimateWarranty>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.WarrantyId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName("climatizacao_portal_garantia_fk").OnDelete(DeleteBehavior.Restrict);
        link.HasOne<ClimateSitePmocEdition>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SitePmocEditionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName("climatizacao_portal_pmoc_local_fk").OnDelete(DeleteBehavior.Restrict);
        link.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
        link.ToTable(table => table.HasCheckConstraint("climatizacao_portal_origem_v46",
            "(stage_document_id IS NOT NULL) + (quote_id IS NOT NULL) + (warranty_id IS NOT NULL) + (site_pmoc_edition_id IS NOT NULL) = 1"));
        model.Entity<ClimateWarranty>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasName("climatizacao_garantia_clima_escopo");

        model.Entity<IssuedStageDocument>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasName("climatizacao_ordem_documento_escopo");
    }
}
