using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestVisitModel
{
    public static void Configure(ModelBuilder model)
    {
        var visit = model.Entity<PestVisit>().ToTable("manejo_visita");
        visit.Property(row => row.TreatedArea).HasPrecision(13, 2);
        visit.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id });
        visit.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        visit.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        visit.HasIndex(row => new { row.CompanyId, row.BranchId, row.TechnicianId, row.Starts });
        visit.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Kind });
        visit.Property(row => row.Kind).HasMaxLength(30);
        visit.Property(row => row.Client).HasMaxLength(180);
        visit.Property(row => row.Site).HasMaxLength(300);
        visit.Property(row => row.Contract).HasMaxLength(300);
        visit.Property(row => row.Reason).HasMaxLength(400);
        visit.Property(row => row.PreviousResult).HasColumnType("text");
        visit.Property(row => row.Result).HasColumnType("text");
        visit.Property(row => row.Cancellation).HasMaxLength(400);
        visit.Property(row => row.Version).IsConcurrencyToken();
        visit.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<PestVisit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.PreviousId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<PestInspection>().WithMany().HasForeignKey(row => row.InspectionId).OnDelete(DeleteBehavior.Restrict);
        visit.HasOne<Account>().WithMany().HasForeignKey(row => row.TechnicianId).OnDelete(DeleteBehavior.Restrict);
    }
}
