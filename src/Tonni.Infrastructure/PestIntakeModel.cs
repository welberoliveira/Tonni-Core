using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestIntakeModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var form = model.Entity<PestIntakeForm>().ToTable("captacao_formulario");
        form.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        form.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        form.HasIndex(row => row.KeyHash).IsUnique();
        form.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        form.HasIndex(row => new { row.CompanyId, row.BranchId, row.Title });
        form.Property(row => row.Title).HasMaxLength(120);
        form.Property(row => row.Introduction).HasMaxLength(450);
        form.Property(row => row.KeyHash).HasMaxLength(64);
        form.Property(row => row.ProtectedKey).HasMaxLength(350);
        form.Property(row => row.Version).IsConcurrencyToken();

        var request = model.Entity<PestIntakeRequest>().ToTable("captacao_solicitacao", table =>
            table.HasCheckConstraint(db.Table("captacao_origem_ck"), "(form_id IS NULL) <> (external_message_key IS NULL)"));
        request.HasIndex(row => new { row.CompanyId, row.BranchId, row.FormId, row.OperationId }).IsUnique();
        request.HasIndex(row => row.ExternalMessageKey).IsUnique().HasDatabaseName(db.Table("captacao_mensagem_uk"));
        request.HasIndex(row => new { row.CompanyId, row.BranchId, row.SequenceNumber }).IsUnique();
        request.HasIndex(row => new { row.CompanyId, row.BranchId, row.OpportunityId }).IsUnique();
        request.HasOne<PestIntakeForm>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.FormId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName(db.Table("captacao_formulario_fk"))
            .OnDelete(DeleteBehavior.Restrict);
        request.HasOne<PestOpportunity>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.OpportunityId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        request.Property(row => row.FormTitle).HasMaxLength(120);
        request.Property(row => row.ExternalMessageKey).HasMaxLength(64);
        request.Property(row => row.WhatsAppUserId).HasMaxLength(64);
        request.Property(row => row.Name).HasMaxLength(150);
        request.Property(row => row.Phone).HasMaxLength(35);
        request.Property(row => row.Email).HasMaxLength(254);
        request.Property(row => row.Site).HasMaxLength(240);
        request.Property(row => row.Demand).HasColumnType("text");
        request.Property(row => row.DecisionStamp).HasMaxLength(64);
        request.Property(row => row.Reason).HasMaxLength(350);
        request.Property(row => row.Version).IsConcurrencyToken();
    }
}
