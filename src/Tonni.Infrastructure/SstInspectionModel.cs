using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstInspectionModel
{
    public static void Configure(ModelBuilder model)
    {
        var checklist = model.Entity<SstChecklist>().ToTable("lista_inspecao");
        checklist.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        checklist.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        checklist.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        checklist.HasIndex(row => new { row.CompanyId, row.BranchId, row.Kind, row.Name }).IsUnique();
        checklist.Property(row => row.Name).HasMaxLength(150);
        checklist.Property(row => row.Kind).HasMaxLength(30);
        checklist.Property(row => row.Version).IsConcurrencyToken();
        checklist.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var revision = model.Entity<SstChecklistRevision>().ToTable("lista_inspecao_revisao");
        revision.HasKey(row => new { row.ChecklistId, row.Revision });
        revision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ChecklistId, row.Revision });
        revision.Property(row => row.Name).HasMaxLength(150);
        revision.Property(row => row.Questions).HasColumnType("json");
        revision.Property(row => row.Author).HasMaxLength(150);
        revision.HasOne<SstChecklist>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ChecklistId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var inspection = model.Entity<SstInspection>().ToTable("inspecao");
        inspection.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id });
        inspection.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        inspection.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        inspection.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        inspection.Property(row => row.Location).HasMaxLength(150);
        inspection.Property(row => row.Responsible).HasMaxLength(150);
        inspection.Property(row => row.Kind).HasMaxLength(30);
        inspection.Property(row => row.Answers).HasColumnType("json");
        inspection.Property(row => row.Deviation).HasMaxLength(1500);
        inspection.Property(row => row.Version).IsConcurrencyToken();
        inspection.Property(row => row.Day).HasConversion(day => day.HasValue ? day.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
            date => date.HasValue ? DateOnly.FromDateTime(date.Value) : null).HasColumnType("date");
        inspection.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        inspection.HasOne<SstGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        inspection.HasOne<SstChecklistRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ChecklistId, Revision = row.ChecklistRevision })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ChecklistId, row.Revision }).OnDelete(DeleteBehavior.Restrict);

        var evidence = model.Entity<SstInspectionEvidence>().ToTable("inspecao_evidencia");
        evidence.HasIndex(row => new { row.InspectionId, row.OperationId }).IsUnique();
        evidence.Property(row => row.Name).HasMaxLength(120);
        evidence.Property(row => row.MediaType).HasMaxLength(80);
        evidence.Property(row => row.ObjectKey).HasMaxLength(180);
        evidence.Property(row => row.Author).HasMaxLength(150);
        evidence.HasOne<SstInspection>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.InspectionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
