using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateOrderPartNeedModel
{
    internal static void Configure(ModelBuilder model)
    {
        var need = model.Entity<ClimateOrderPartNeed>().ToTable("pendencia_peca_ordem_clima");
        need.Property(row => row.Id).ValueGeneratedNever();
        need.Property(row => row.Version).IsConcurrencyToken();
        need.Property(row => row.PartName).HasMaxLength(150);
        need.Property(row => row.Unit).HasMaxLength(10);
        need.Property(row => row.Quantity).HasPrecision(12, 3);
        need.Property(row => row.Note).HasMaxLength(400);
        need.Property(row => row.Outcome).HasMaxLength(18);
        need.Property(row => row.Resolution).HasMaxLength(400);
        need.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Closed });
        need.HasIndex(row => new { row.CompanyId, row.BranchId, row.CloseOperationId }).IsUnique();
        need.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        need.HasOne<ClimatePart>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PartId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        need.HasOne<Account>().WithMany().HasForeignKey(row => row.OpenedBy).OnDelete(DeleteBehavior.Restrict);
        need.HasOne<Account>().WithMany().HasForeignKey(row => row.ClosedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
