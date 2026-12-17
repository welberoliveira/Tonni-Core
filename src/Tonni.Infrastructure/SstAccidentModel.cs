using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstAccidentModel
{
    public static void Configure(ModelBuilder model)
    {
        var accident = model.Entity<SstAccident>().ToTable("acidente");
        accident.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id });
        accident.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        accident.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.WorkerId, row.Id })
            .HasName("sst_acidente_trabalhador_escopo");
        accident.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        accident.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        accident.Property(row => row.Worker).HasMaxLength(150);
        accident.Property(row => row.Registration).HasMaxLength(150);
        accident.Property(row => row.Employer).HasMaxLength(150);
        accident.Property(row => row.Establishment).HasMaxLength(150);
        accident.Property(row => row.Investigator).HasMaxLength(150);
        accident.Property(row => row.Description).HasMaxLength(1500);
        accident.Property(row => row.Findings).HasMaxLength(2500);
        accident.Property(row => row.AccidentType).HasMaxLength(30);
        accident.Property(row => row.Status).HasMaxLength(25);
        accident.Property(row => row.Version).IsConcurrencyToken();
        accident.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        accident.HasOne<SstGroup>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.GroupId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var file = model.Entity<SstAccidentEvidence>().ToTable("acidente_evidencia");
        file.HasIndex(row => new { row.AccidentId, row.OperationId }).IsUnique();
        file.Property(row => row.Name).HasMaxLength(120);
        file.Property(row => row.MediaType).HasMaxLength(80);
        file.Property(row => row.ObjectKey).HasMaxLength(180);
        file.Property(row => row.Author).HasMaxLength(150);
        file.HasOne<SstAccident>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AccidentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var draft = model.Entity<SstAccidentDraft>().ToTable("acidente_esocial_rascunho");
        draft.HasIndex(row => new { row.AccidentId }).IsUnique();
        draft.Property(row => row.Reviewer).HasMaxLength(150);
        draft.Property(row => row.Snapshot).HasColumnType("json");
        draft.HasOne<SstAccident>().WithOne().HasForeignKey<SstAccidentDraft>(row => new { row.CompanyId, row.BranchId, Id = row.AccidentId })
            .HasPrincipalKey<SstAccident>(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
