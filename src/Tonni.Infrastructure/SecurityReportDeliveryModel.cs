using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SecurityReportDeliveryModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var settings = model.Entity<SecurityReportDeliverySettings>().ToTable("relatorio_visita_config");
        settings.HasKey(row => row.BranchId);
        settings.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        settings.HasOne<Account>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);

        model.Entity<IssuedStageDocument>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id })
            .HasName(db.Table("relatorio_visita_documento_uk"));
        var delivery = model.Entity<SecurityReportDelivery>().ToTable("relatorio_visita_entrega", table =>
            table.HasCheckConstraint(db.Table("relatorio_visita_canal_ck"),
                "(channel = 'Presencial' AND job_id IS NULL AND token_hash IS NULL AND expires IS NULL AND settings_version IS NULL) OR " +
                "(channel = 'E-mail' AND job_id IS NOT NULL AND token_hash IS NOT NULL AND expires IS NOT NULL)"));
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.DocumentId, row.Requested });
        delivery.HasIndex(row => row.JobId).IsUnique();
        delivery.HasIndex(row => row.TokenHash).IsUnique();
        delivery.Property(row => row.TokenHash).HasMaxLength(64).IsFixedLength();
        delivery.Property(row => row.Stamp).HasMaxLength(64).IsFixedLength();
        delivery.Property(row => row.Channel).HasMaxLength(12);
        delivery.Property(row => row.ProtectedRecipient).HasMaxLength(1600);
        delivery.HasOne<QueuedJob>().WithMany().HasForeignKey(row => row.JobId).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<IssuedStageDocument>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.DocumentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
