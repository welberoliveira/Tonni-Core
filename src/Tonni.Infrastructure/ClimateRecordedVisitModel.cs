using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateRecordedVisitModel
{
    public static void Configure(ModelBuilder model)
    {
        var visit = model.Entity<ClimateRecordedVisit>().ToTable("registro_visita_clima");
        visit.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        visit.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
        visit.HasIndex(row => new { row.CompanyId, row.BranchId, row.Performed });
        visit.Property(row => row.Submission).HasMaxLength(64);
        visit.Property(row => row.Kind).HasMaxLength(40);
        visit.Property(row => row.Performer).HasMaxLength(150);
        visit.Property(row => row.Service).HasMaxLength(300);
        visit.Property(row => row.CleaningProduct).HasMaxLength(120);
        visit.Property(row => row.Parts).HasMaxLength(3000);
        visit.Property(row => row.Note).HasMaxLength(3000);
        visit.Property(row => row.Temperature).HasMaxLength(12);
        visit.Property(row => row.RepairJson).HasColumnType("json");
        visit.Property(row => row.Version).IsConcurrencyToken();
        visit.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<Account>().WithMany().HasForeignKey(row => row.RecorderId).OnDelete(DeleteBehavior.Restrict);

        var batch = model.Entity<ClimateRecordedVisitBatch>().ToTable("visita_preventiva_clima");
        batch.Property(row => row.Id).ValueGeneratedNever();
        batch.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        batch.Property(row => row.Submission).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        batch.HasOne<ClimatePlace>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlaceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        batch.HasOne<Account>().WithMany().HasForeignKey(row => row.RecorderId).OnDelete(DeleteBehavior.Restrict);

        var batchOrder = model.Entity<ClimateRecordedVisitBatchOrder>().ToTable("visita_preventiva_ordem_clima");
        batchOrder.HasKey(row => new { row.CompanyId, row.BranchId, row.BatchId, row.OrderId });
        batchOrder.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
        batchOrder.HasOne<ClimateRecordedVisitBatch>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.BatchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        batchOrder.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var evidence = model.Entity<ClimateVisitEvidence>().ToTable("evidencia_visita_clima");
        evidence.Property(row => row.Name).HasMaxLength(160);
        evidence.Property(row => row.MediaType).HasMaxLength(32);
        evidence.HasOne<ClimateRecordedVisit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.VisitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
