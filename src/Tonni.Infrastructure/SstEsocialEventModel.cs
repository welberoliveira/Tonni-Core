using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstEsocialEventModel
{
    public static void Configure(ModelBuilder model)
    {
        var record = model.Entity<SstEsocialEvent>().ToTable("esocial_evento", table =>
            table.HasCheckConstraint("sst_esocial_termino_check",
                "(`absence_start_id` IS NULL AND `absence_end_on` IS NULL) OR (`kind` = 'S-2230' AND `absence_start_id` IS NOT NULL AND `absence_end_on` IS NOT NULL)"));
        record.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        record.HasAlternateKey(row => row.SequenceNumber);
        record.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        record.Property(row => row.Kind).HasMaxLength(6);
        record.Property(row => row.Environment).HasMaxLength(20);
        record.Property(row => row.Reference).HasMaxLength(150);
        record.Property(row => row.Version).IsConcurrencyToken();
        record.Property(row => row.AbsenceEndOn)
            .HasConversion(day => day.HasValue ? day.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
                value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null).HasColumnType("date");
        record.Property<bool>("IsAbsenceEnd").HasColumnName("is_absence_end")
            .HasComputedColumnSql("(`absence_start_id` IS NOT NULL)", stored: true);
        record.HasIndex("CompanyId", "BranchId", "Kind", "SourceId", "Environment", "IsAbsenceEnd")
            .HasDatabaseName("sst_esocial_origem_etapa_unica").IsUnique();
        record.HasOne<SstEsocialEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AbsenceStartId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName("sst_esocial_termino_inicio_fk")
            .OnDelete(DeleteBehavior.Restrict);
        record.HasIndex(row => new { row.CompanyId, row.BranchId, row.CreatorId, row.OperationId }).IsUnique();
        record.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EmployerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        record.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var revision = model.Entity<SstEsocialEventRevision>().ToTable("esocial_evento_revisao");
        revision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        revision.HasIndex(row => new { row.EventId, row.Number }).IsUnique();
        revision.HasIndex(row => row.SendJobId).IsUnique();
        revision.Property(row => row.Reviewer).HasMaxLength(150);
        revision.Property(row => row.XmlId).HasMaxLength(36);
        revision.Property(row => row.Reason).HasMaxLength(500);
        revision.Property(row => row.PreviousReceipt).HasMaxLength(50);
        revision.Property(row => row.Status).HasMaxLength(40);
        revision.Property(row => row.Protocol).HasMaxLength(50);
        revision.Property(row => row.Receipt).HasMaxLength(50);
        revision.HasOne<SstEsocialEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var job = model.Entity<SstEsocialEventJob>().ToTable("esocial_evento_consulta");
        job.HasOne<SstEsocialEventRevision>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
