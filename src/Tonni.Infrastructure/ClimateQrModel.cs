using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateQrModel
{
    internal static void Configure(ModelBuilder model)
    {
        var link = model.Entity<ClimateQrLink>().ToTable("atendimento_clima_qr");
        link.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        link.HasIndex(row => new { row.CompanyId, row.BranchId, row.EquipmentId }).IsUnique();
        link.HasIndex(row => row.KeyHash).IsUnique();
        link.Property(row => row.KeyHash).HasMaxLength(64).IsFixedLength().IsUnicode(false);
        link.Property(row => row.ProtectedKey).HasMaxLength(512).IsUnicode(false);
        link.Property(row => row.Version).IsConcurrencyToken();
        link.HasOne<ClimateEquipment>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EquipmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        link.HasOne<ClientUnit>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var request = model.Entity<ClimateQrRequest>().ToTable("atendimento_clima_solicitacao");
        request.HasAlternateKey(row => row.SequenceNumber);
        request.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        request.Property(row => row.Contact).HasMaxLength(150);
        request.Property(row => row.Email).HasMaxLength(254);
        request.Property(row => row.Phone).HasMaxLength(30);
        request.Property(row => row.Description).HasMaxLength(2000);
        request.Property(row => row.Reason).HasMaxLength(300);
        request.Property(row => row.Version).IsConcurrencyToken();
        request.HasIndex(row => new { row.LinkId, row.OperationId }).IsUnique();
        request.HasIndex(row => new { row.CompanyId, row.BranchId, row.Decided, row.Created });
        request.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
        request.HasOne<ClimateQrLink>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.LinkId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<ClientUnit>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<WorkOrder>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        request.HasOne<Account>().WithMany().HasForeignKey(row => row.DecidedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
