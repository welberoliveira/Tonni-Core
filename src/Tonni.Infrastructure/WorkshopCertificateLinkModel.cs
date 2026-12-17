using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WorkshopCertificateLinkModel
{
    internal static void Configure(ModelBuilder model, TonniDb db)
    {
        model.Entity<IssuedStageDocument>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id })
            .HasName(db.Table("ordem_documento_ordem_uk"));
        var link = model.Entity<WorkshopCertificateLink>().ToTable("certificado_link");
        link.Property(row => row.SecretHash).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        link.Property(row => row.ProtectedSecret).HasMaxLength(500);
        link.Property(row => row.Observation).HasMaxLength(400);
        link.Property(row => row.ExpiresOn).HasConversion(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value)).HasColumnType("date");
        link.Property(row => row.Version).IsConcurrencyToken();
        link.HasIndex(row => row.SecretHash).IsUnique();
        link.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        link.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.DocumentId }).IsUnique();
        link.HasOne<IssuedStageDocument>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.DocumentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id })
            .HasConstraintName(db.Table("certificado_link_emissao_fk")).OnDelete(DeleteBehavior.Restrict);
        link.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
        link.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasName(db.Table("certificado_link_escopo_uk"));

        var delivery = model.Entity<WorkshopCertificateDelivery>().ToTable("certificado_envio");
        delivery.Property(row => row.LinkHash).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        delivery.Property(row => row.Channel).HasMaxLength(12).HasDefaultValue("E-mail");
        delivery.Property(row => row.ProtectedEmail).HasMaxLength(500);
        delivery.Property(row => row.ProtectedPhone).HasMaxLength(500).HasDefaultValue("");
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.LinkId, row.OperationId }).IsUnique();
        delivery.HasIndex(row => row.JobId).IsUnique();
        delivery.HasOne<WorkshopCertificateLink>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.LinkId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName(db.Table("certificado_envio_link_fk"))
            .OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<QueuedJob>().WithMany().HasForeignKey(row => row.JobId).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
