using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstTechnicalReportModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var report = model.Entity<SstTechnicalReport>().ToTable("laudo_tecnico", table => table.HasCheckConstraint(db.Table("laudo_recorte_ck"),
            "(worker_id IS NULL OR group_id IS NOT NULL) AND (exposure_from IS NULL OR exposure_to IS NULL OR exposure_from <= exposure_to)"));
        report.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        report.HasAlternateKey(row => row.SequenceNumber);
        report.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        report.HasIndex(row => new { row.CompanyId, row.BranchId, row.CreatorId, row.OperationId }).IsUnique();
        report.HasIndex(row => new { row.CompanyId, row.BranchId, row.Active, row.ClientUnitId });
        report.Property(row => row.Kind).HasMaxLength(40);
        report.Property(row => row.Title).HasMaxLength(120);
        report.Property(row => row.Representative).HasMaxLength(150);
        report.Property(row => row.Method).HasMaxLength(3000);
        report.Property(row => row.Conclusion).HasMaxLength(4000);
        report.Property(row => row.GroupColor).HasMaxLength(7);
        report.Property(row => row.RevisionNote).HasMaxLength(1000);
        report.Property(row => row.PppClassification).HasMaxLength(45);
        report.Property(row => row.PppShiftRotation).HasMaxLength(150);
        report.Property(row => row.CoverName).HasMaxLength(160);
        report.Property(row => row.CoverJpeg).HasColumnType("mediumblob");
        report.Property(row => row.ReferenceDay).HasConversion(date).HasColumnType("date");
        report.Property(row => row.ExposureFrom).HasConversion(date).HasColumnType("date");
        report.Property(row => row.ExposureTo).HasConversion(date).HasColumnType("date");
        report.Property(row => row.Version).IsConcurrencyToken();
        report.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        report.HasOne<SstGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        report.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        report.HasOne<SstProfessional>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProfessionalId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        report.HasOne<DocumentRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.TemplateRevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var revision = model.Entity<SstTechnicalRevision>().ToTable("laudo_tecnico_revisao");
        revision.HasIndex(row => new { row.ReportId, row.Number }).IsUnique();
        revision.HasIndex(row => new { row.ReportId, row.OperationId }).IsUnique();
        revision.HasIndex(row => row.ArchiveDocumentId).IsUnique();
        revision.Property(row => row.Fingerprint).HasMaxLength(64);
        revision.Property(row => row.Snapshot).HasColumnType("json");
        revision.Property(row => row.PublishedWord).HasColumnType("mediumblob");
        revision.Property(row => row.PublishedBy).HasMaxLength(150);
        revision.HasOne<SstTechnicalReport>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReportId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<SstArchiveDocument>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ArchiveDocumentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
