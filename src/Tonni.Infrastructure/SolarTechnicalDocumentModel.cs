using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SolarTechnicalDocumentModel
{
    internal static void Configure(ModelBuilder model)
    {
        var document = model.Entity<SolarTechnicalDocument>().ToTable("documento_tecnico_solar");
        document.Property(row => row.Id).ValueGeneratedNever();
        document.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        document.HasAlternateKey(row => row.Number);
        document.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id });
        document.HasIndex(row => new { row.CompanyId, row.BranchId, row.ProjectId });
        document.HasOne<SolarProject>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.ProjectId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var revision = model.Entity<SolarTechnicalRevision>().ToTable("revisao_documento_solar");
        revision.Property(row => row.Id).ValueGeneratedNever();
        revision.Property(row => row.Version).IsConcurrencyToken();
        revision.Property(row => row.Title).HasMaxLength(150);
        revision.Property(row => row.Kind).HasMaxLength(40);
        revision.Property(row => row.Responsible).HasMaxLength(150);
        revision.Property(row => row.ExternalRevision).HasMaxLength(60);
        revision.Property(row => row.Notes).HasMaxLength(1500);
        revision.Property(row => row.FileName).HasMaxLength(160);
        revision.Property(row => row.FileMedia).HasMaxLength(50);
        revision.Property(row => row.FileContent).HasColumnType("mediumblob");
        revision.Property(row => row.MandateSignature).HasColumnType("json");
        revision.Property(row => row.CreateHash).HasMaxLength(64);
        revision.Property(row => row.Author).HasMaxLength(150);
        revision.Property(row => row.Publisher).HasMaxLength(150);
        revision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.DocumentId, row.Id });
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.DocumentId, row.Number }).IsUnique();
        revision.Property<string?>("ActiveDraft").HasMaxLength(36)
            .HasComputedColumnSql("CASE WHEN published IS NULL AND archived = 0 THEN document_id ELSE NULL END", stored: true);
        revision.HasIndex(nameof(SolarTechnicalRevision.CompanyId), nameof(SolarTechnicalRevision.BranchId), "ActiveDraft").IsUnique();
        revision.HasOne<SolarTechnicalDocument>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.DocumentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<SolarTechnicalRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.DocumentId, Id = row.BasedOnId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.DocumentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
