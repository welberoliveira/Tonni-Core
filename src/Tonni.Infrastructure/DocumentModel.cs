using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class DocumentModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var template = model.Entity<DocumentTemplate>();
        template.ToTable("modelo_documento").HasAlternateKey(row => new { row.CompanyId, row.Id });
        template.HasIndex(row => new { row.CompanyId, row.Kind, row.Name }).IsUnique();
        template.Property(row => row.Name).HasMaxLength(120);
        template.Property(row => row.Kind).HasMaxLength(20);
        template.Property(row => row.Heading).HasMaxLength(180);
        template.Property(row => row.Body).HasMaxLength(6000);
        template.Property(row => row.Note).HasMaxLength(300);
        template.Property(row => row.Version).IsConcurrencyToken();

        var revision = model.Entity<DocumentRevision>();
        revision.ToTable("modelo_revisao").HasAlternateKey(row => new { row.CompanyId, row.Id });
        revision.HasIndex(row => new { row.CompanyId, row.TemplateId, row.Number }).IsUnique();
        revision.Property(row => row.Name).HasMaxLength(120);
        revision.Property(row => row.Heading).HasMaxLength(180);
        revision.Property(row => row.Body).HasMaxLength(6000);
        revision.Property(row => row.Note).HasMaxLength(300);
        revision.Property(row => row.Author).HasMaxLength(150);
        revision.HasOne<DocumentTemplate>().WithMany().HasForeignKey(row => new { row.CompanyId, row.TemplateId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        model.Entity<WorkflowSettings>().HasOne<DocumentRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.DocumentRevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName(db.Table("config_fluxo_modelo_fk"));

        model.Entity<WorkEvent>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id })
            .HasName(db.Table("ordem_evento_escopo_unico"));
        var issued = model.Entity<IssuedStageDocument>();
        issued.ToTable("ordem_documento").HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.EventId, row.Kind }).IsUnique();
        issued.Property(row => row.Kind).HasMaxLength(40);
        issued.Property(row => row.Author).HasMaxLength(150);
        issued.Property(row => row.Name).HasMaxLength(160);
        issued.Property(row => row.Content).HasColumnType("mediumblob");
        issued.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        issued.HasOne<DocumentRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.RevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        issued.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}
