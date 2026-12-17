using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SecurityPmocModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var draft = model.Entity<SecurityPmocDraft>().ToTable("pmoc_preventiva");
        draft.HasIndex(row => new { row.CompanyId, row.BranchId, row.PlanId }).IsUnique();
        draft.Property(row => row.Responsible).HasMaxLength(150);
        draft.Property(row => row.Registration).HasMaxLength(80);
        draft.Property(row => row.Art).HasMaxLength(80);
        draft.Property(row => row.EquipmentJson).HasColumnType("json");
        draft.Property(row => row.Notes).HasMaxLength(1600);
        draft.Property(row => row.Version).IsConcurrencyToken();
        draft.HasOne<SecurityMaintenancePlan>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlanId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName(db.Table("pmoc_preventiva_plano_fk")).OnDelete(DeleteBehavior.Restrict);
        draft.HasOne<InstalledSecuritySystem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.SiteId, Id = row.SystemId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.SiteId, row.Id })
            .HasConstraintName(db.Table("pmoc_preventiva_sistema_fk")).OnDelete(DeleteBehavior.Restrict);

        var edition = model.Entity<SecurityPmocEdition>().ToTable("pmoc_preventiva_emissao");
        edition.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        edition.HasIndex(row => new { row.CompanyId, row.BranchId, row.PlanId, row.PlanVersion, row.DraftVersion, row.Fingerprint }).IsUnique();
        edition.Property(row => row.Fingerprint).HasMaxLength(64);
        edition.Property(row => row.Author).HasMaxLength(150);
        edition.Property(row => row.Content).HasColumnType("mediumblob");
        edition.HasOne<SecurityMaintenancePlan>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlanId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName(db.Table("pmoc_emissao_plano_fk")).OnDelete(DeleteBehavior.Restrict);
        edition.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId)
            .HasConstraintName(db.Table("pmoc_emissao_autor_fk")).OnDelete(DeleteBehavior.Restrict);
    }
}
