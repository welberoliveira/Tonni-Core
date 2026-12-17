using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateServiceVisitModel
{
    public static void Configure(ModelBuilder model)
    {
        var day = new ValueConverter<DateOnly, DateTime>(value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var visit = model.Entity<ClimateServiceVisit>().ToTable("visita_conjunta_clima");
        visit.Property(row => row.Id).ValueGeneratedNever();
        visit.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        visit.HasAlternateKey(row => row.SequenceNumber).HasName("climatizacao_visita_conjunta_numero");
        visit.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        visit.Property(row => row.Version).IsConcurrencyToken();
        visit.Property(row => row.PlannedOn).HasConversion(day).HasColumnType("date");
        visit.Property(row => row.Note).HasMaxLength(1000);
        visit.Property(row => row.Submission).HasMaxLength(64);
        visit.Property(row => row.Signer).HasMaxLength(150);
        visit.Property(row => row.Conclusion).HasMaxLength(1200);
        visit.Property(row => row.ClosingProof).HasMaxLength(64);
        visit.Property(row => row.Report).HasColumnType("mediumblob");
        visit.Property<string?>("AutomaticBucket").HasColumnType("varchar(36)")
            .HasComputedColumnSql("CASE WHEN automatic = 1 AND arrived IS NULL AND cancelled IS NULL THEN technician_id ELSE NULL END", stored: true);
        visit.HasIndex("CompanyId", "BranchId", "PlaceId", "PlannedOn", "AutomaticBucket").IsUnique()
            .HasDatabaseName("climatizacao_visita_conjunta_auto");
        visit.HasIndex(row => new { row.CompanyId, row.BranchId, row.TechnicianId, row.Starts })
            .HasDatabaseName("climatizacao_visita_conjunta_agenda");
        visit.HasIndex(row => new { row.CompanyId, row.BranchId, row.PlannedOn, row.SequenceNumber })
            .HasDatabaseName("climatizacao_visita_conjunta_listagem");
        visit.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<ClimatePlace>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlaceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<Account>().WithMany().HasForeignKey(row => row.TechnicianId).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<Account>().WithMany().HasForeignKey(row => row.ArrivalActorId).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<Account>().WithMany().HasForeignKey(row => row.ClosingActorId).OnDelete(DeleteBehavior.Restrict);

        var link = model.Entity<ClimateServiceVisitOrder>().ToTable("visita_conjunta_ordem_clima");
        link.Property(row => row.Id).ValueGeneratedNever();
        link.Property<string?>("ActiveOrder").HasColumnType("varchar(36)")
            .HasComputedColumnSql("CASE WHEN released IS NULL THEN order_id ELSE NULL END", stored: true);
        link.HasIndex("CompanyId", "BranchId", "ActiveOrder").IsUnique().HasDatabaseName("climatizacao_visita_conjunta_ordem_ativa");
        link.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        link.HasOne<ClimateServiceVisit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.VisitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
