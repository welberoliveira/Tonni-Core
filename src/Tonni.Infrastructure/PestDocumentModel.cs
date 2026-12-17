using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestDocumentModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        model.Entity<PestInspection>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasName(db.Table("manejo_inspecao_escopo_unico"));
        var document = model.Entity<PestDocument>().ToTable("manejo_documento");
        document.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        document.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        document.HasIndex(row => new { row.CompanyId, row.BranchId, row.CreatorId, row.OperationId }).IsUnique();
        document.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Kind });
        document.Property(row => row.Kind).HasMaxLength(25);
        document.Property(row => row.Mode).HasMaxLength(25);
        document.Property(row => row.Title).HasMaxLength(160);
        document.Property(row => row.Client).HasMaxLength(180);
        document.Property(row => row.Responsible).HasMaxLength(150);
        document.Property(row => row.RegisteredBy).HasMaxLength(150);
        document.Property(row => row.RevisionLabel).HasMaxLength(170);
        document.Property(row => row.Notes).HasColumnType("text");
        document.Property(row => row.Version).IsConcurrencyToken();
        document.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        document.HasOne<PestInspection>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.InspectionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        document.HasOne<DocumentRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.RevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        document.HasOne<Account>().WithMany().HasForeignKey(row => row.ResponsibleId).OnDelete(DeleteBehavior.Restrict);
        document.HasOne<Account>().WithMany().HasForeignKey(row => row.CreatorId).OnDelete(DeleteBehavior.Restrict);

        var file = model.Entity<PestDocumentFile>().ToTable("manejo_documento_arquivo");
        file.HasIndex(row => new { row.CompanyId, row.BranchId, row.DocumentId, row.Revision }).IsUnique();
        file.HasIndex(row => new { row.CompanyId, row.BranchId, row.DocumentId, row.OperationId }).IsUnique();
        file.Property(row => row.Name).HasMaxLength(120);
        file.Property(row => row.Media).HasMaxLength(100);
        file.Property(row => row.Actor).HasMaxLength(150);
        file.Property(row => row.ObjectKey).HasMaxLength(250);
        file.HasOne<PestDocument>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.DocumentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        file.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
