using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WaterDocumentDeliveryModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var delivery = model.Entity<WaterDocumentDelivery>().ToTable("documento_envio", table =>
            table.HasCheckConstraint(db.Table("documento_envio_origem_v2"),
                "(loan_id IS NOT NULL) + (contract_id IS NOT NULL) + (order_id IS NOT NULL) = 1"));
        delivery.HasIndex(row => row.TokenHash).IsUnique();
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.LoanId, row.Requested });
        delivery.HasIndex(row => new { row.CompanyId, row.BranchId, row.ContractId, row.Requested });
        delivery.Property(row => row.Channel).HasMaxLength(12);
        delivery.Property(row => row.TokenHash).HasMaxLength(64).IsFixedLength();
        delivery.Property(row => row.ProtectedEnvelope).HasMaxLength(1600);
        delivery.Property(row => row.FileName).HasMaxLength(100);
        delivery.Property(row => row.ProtectedPdf).HasColumnType("mediumblob");
        delivery.HasOne<QueuedJob>().WithMany().HasForeignKey(row => row.Id).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<WaterVesselLoan>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.LoanId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName(db.Table("documento_envio_ordem_fk"))
            .OnDelete(DeleteBehavior.Restrict);
        delivery.HasOne<WaterSupplyContract>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ContractId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
