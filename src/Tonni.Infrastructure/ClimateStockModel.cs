using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateStockModel
{
    public static void Configure(ModelBuilder model, string productSourceKey)
    {
        var part = model.Entity<ClimatePart>().ToTable("peca_clima");
        part.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        part.HasAlternateKey(row => row.SequenceNumber);
        part.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        part.Property(row => row.Version).IsConcurrencyToken();
        part.Property(row => row.Name).HasMaxLength(150);
        part.Property(row => row.Location).HasMaxLength(150);
        part.Property(row => row.Supplier).HasMaxLength(150);
        part.Property(row => row.Unit).HasMaxLength(20);
        part.Property(row => row.Balance).HasPrecision(14, 3);
        part.Property(row => row.UnitCost).HasPrecision(14, 2);
        part.HasIndex(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Active });
        part.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        part.HasOne<ClimatePart>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProductSourceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName(productSourceKey).OnDelete(DeleteBehavior.Restrict);
        part.HasOne<ClimateModel>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ModelId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        
        var move = model.Entity<ClimateStockMovement>().ToTable("movimento_peca_clima");
        move.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.PartId, row.Id });
        move.HasIndex(row => new { row.CompanyId, row.BranchId, row.EventId, row.PartId }).IsUnique();
        move.Property(row => row.Kind).HasMaxLength(40);
        move.Property(row => row.Note).HasMaxLength(350);
        move.Property(row => row.LocationSnapshot).HasMaxLength(150);
        move.Property(row => row.WithdrawalRequestHash).HasMaxLength(64);
        move.Property(row => row.RegistrationRequestHash).HasMaxLength(64);
        move.Property(row => row.Quantity).HasPrecision(14, 3);
        move.Property(row => row.BalanceAfter).HasPrecision(14, 3);
        move.Property(row => row.UnitCost).HasPrecision(14, 2);
        move.HasOne<ClimatePart>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PartId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        move.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        move.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        move.HasOne<ClimateStockMovement>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.PartId, Id = row.ReturnOf })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.PartId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        move.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
