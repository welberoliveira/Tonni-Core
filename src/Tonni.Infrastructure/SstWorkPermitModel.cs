using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstWorkPermitModel
{
    internal static void Configure(ModelBuilder model)
    {
        var activity = model.Entity<SstCriticalActivity>().ToTable("atividade_critica");
        activity.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        activity.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        activity.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        activity.HasIndex(row => new { row.CompanyId, row.BranchId, row.Kind, row.Title }).IsUnique();
        activity.Property(row => row.Title).HasMaxLength(150);
        activity.Property(row => row.Kind).HasMaxLength(60);
        activity.Property(row => row.Controls).HasMaxLength(2000);
        activity.Property(row => row.Procedure).HasMaxLength(180);
        activity.Property(row => row.Version).IsConcurrencyToken();
        activity.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var permit = model.Entity<SstWorkPermit>().ToTable("permissao_trabalho");
        permit.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        permit.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        permit.HasIndex(row => new { row.CompanyId, row.BranchId, row.OwnerId, row.OperationId }).IsUnique();
        permit.HasIndex(row => new { row.CompanyId, row.BranchId, row.Status, row.Expires });
        permit.Property(row => row.Activity).HasMaxLength(150);
        permit.Property(row => row.ActivityKind).HasMaxLength(60);
        permit.Property(row => row.ReferenceProcedure).HasMaxLength(180);
        permit.Property(row => row.Location).HasMaxLength(180);
        permit.Property(row => row.Responsible).HasMaxLength(150);
        permit.Property(row => row.Reviewer).HasMaxLength(150);
        permit.Property(row => row.Team).HasMaxLength(1000);
        permit.Property(row => row.Controls).HasMaxLength(2000);
        permit.Property(row => row.Analysis).HasMaxLength(180);
        permit.Property(row => row.Risk).HasMaxLength(150);
        permit.Property(row => row.Status).HasMaxLength(36);
        permit.Property(row => row.Version).IsConcurrencyToken();
        permit.HasOne<SstCriticalActivity>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ActivityId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        permit.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        permit.HasOne<SstRisk>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, Id = row.RiskId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.GroupId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        permit.HasOne<Account>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);
        permit.HasOne<Account>().WithMany().HasForeignKey(row => row.ResponsibleId).OnDelete(DeleteBehavior.Restrict);
        permit.HasOne<Account>().WithMany().HasForeignKey(row => row.ReviewerId).OnDelete(DeleteBehavior.Restrict);

        var history = model.Entity<SstWorkPermitEvent>().ToTable("permissao_trabalho_historico");
        history.HasIndex(row => new { row.PermitId, row.OperationId }).IsUnique();
        history.HasIndex(row => new { row.PermitId, row.Version }).IsUnique();
        history.Property(row => row.Actor).HasMaxLength(150);
        history.Property(row => row.Action).HasMaxLength(45);
        history.Property(row => row.Note).HasMaxLength(1000);
        history.Property(row => row.Document).HasColumnType("longblob");
        history.HasOne<SstWorkPermit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PermitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        history.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
