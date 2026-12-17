using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestBillingModel
{
    public static void Configure(ModelBuilder model, ValueConverter<DateOnly, DateTime> date)
    {
        var source = model.Entity<PestReceivableOrigin>().ToTable("manejo_recebivel_origem");
        source.HasKey(row => row.ReceivableId);
        source.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Period }).IsUnique();
        source.HasIndex(row => new { row.CompanyId, row.BranchId, row.VisitId }).IsUnique();
        source.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        source.Property(row => row.ServedOn).HasConversion(date).HasColumnType("date");
        source.Property(row => row.Period).HasConversion(date).HasColumnType("date");
        source.Property(row => row.Contract).HasMaxLength(300);
        source.HasOne<WorkshopReceivable>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceivableId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        source.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        source.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.CertificateEventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        source.HasOne<PestVisit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.VisitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
