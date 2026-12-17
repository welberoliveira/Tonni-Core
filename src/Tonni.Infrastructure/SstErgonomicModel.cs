using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstErgonomicModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var assessment = model.Entity<SstErgonomicAssessment>().ToTable("ergonomia_avaliacao");
        assessment.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        assessment.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, row.Id });
        assessment.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        assessment.HasIndex(row => new { row.CompanyId, row.BranchId, row.AuthorId, row.OperationId }).IsUnique();
        assessment.Property(row => row.Title).HasMaxLength(150);
        assessment.Property(row => row.Kind).HasMaxLength(45);
        assessment.Property(row => row.Day).HasConversion(day => day.ToDateTime(TimeOnly.MinValue), date => DateOnly.FromDateTime(date)).HasColumnType("date");
        assessment.Property(row => row.Findings).HasColumnType("json");
        assessment.Property(row => row.EnvironmentColor).HasMaxLength(7);
        assessment.Property(row => row.CoverName).HasMaxLength(160);
        assessment.Property(row => row.CoverJpeg).HasColumnType("mediumblob");
        assessment.Property(row => row.Version).IsConcurrencyToken();
        assessment.HasOne<SstGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        assessment.HasOne<SstProfessional>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProfessionalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        assessment.HasOne<SstErgonomicAssessment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, Id = row.PreliminaryId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        assessment.HasOne<DocumentRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.TemplateRevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var revision = model.Entity<SstErgonomicRevision>().ToTable("ergonomia_revisao");
        revision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasName(db.Table("ergonomia_revisao_escopo_uk"));
        revision.HasIndex(row => new { row.AssessmentId, row.Number }).IsUnique();
        revision.HasIndex(row => new { row.AssessmentId, row.OperationId }).IsUnique();
        revision.Property(row => row.Author).HasMaxLength(150);
        revision.Property(row => row.Snapshot).HasColumnType("json");
        revision.Property(row => row.Fingerprint).HasMaxLength(64);
        revision.Property(row => row.PdfContent).HasColumnType("mediumblob");
        revision.Property(row => row.WordContent).HasColumnType("mediumblob");
        revision.HasOne<SstErgonomicAssessment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AssessmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var archive = model.Entity<SstErgonomicArchiveLink>().ToTable("ergonomia_arquivo");
        archive.HasKey(row => row.RevisionId);
        archive.HasIndex(row => row.ArchiveDocumentId).IsUnique();
        archive.HasOne<SstErgonomicRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        archive.HasOne<SstArchiveDocument>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ArchiveDocumentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var link = model.Entity<SstErgonomicRiskLink>().ToTable("ergonomia_risco");
        link.HasKey(row => new { row.AssessmentId, row.FindingId });
        link.HasOne<SstErgonomicAssessment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, Id = row.AssessmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        link.HasOne<SstRisk>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, Id = row.RiskId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
