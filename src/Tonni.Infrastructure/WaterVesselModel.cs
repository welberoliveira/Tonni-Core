using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WaterVesselModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var type = model.Entity<WaterVesselType>().ToTable("vasilhame_tipo");
        type.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        type.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
        type.Property(row => row.Name).HasMaxLength(120);
        type.Property(row => row.Version).IsConcurrencyToken();

        var link = model.Entity<WaterVesselProduct>().ToTable("vasilhame_produto");
        link.HasKey(row => new { row.CompanyId, row.BranchId, row.ProductId });
        link.HasOne<StockItem>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProductId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        link.HasOne<WaterVesselType>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.TypeId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var loan = model.Entity<WaterVesselLoan>().ToTable("vasilhame_comodato", table => table.HasCheckConstraint(db.Table("comodato_valido"),
            "quantity > 0 AND returned BETWEEN 0 AND quantity AND due >= delivery_day AND (issued IS NULL OR cancelled IS NULL)"));
        loan.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        loan.HasAlternateKey(row => row.SequenceNumber);
        loan.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        loan.HasIndex(row => new { row.CompanyId, row.BranchId, row.CreatedBy, row.CreateOperation }).IsUnique();
        loan.HasIndex(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Due });
        loan.Property(row => row.Version).IsConcurrencyToken();
        loan.Property(row => row.ClientName).HasMaxLength(150);
        loan.Property(row => row.TypeName).HasMaxLength(120);
        loan.Property(row => row.Responsible).HasMaxLength(150);
        loan.Property(row => row.Terms).HasMaxLength(1500);
        loan.Property(row => row.CancelReason).HasMaxLength(300);
        loan.Property(row => row.CreateStamp).HasMaxLength(64);
        loan.Property(row => row.ReplacementValue).HasPrecision(16, 2);
        loan.Property(row => row.DeliveryDay).HasConversion(date).HasColumnType("date");
        loan.Property(row => row.Due).HasConversion(date).HasColumnType("date");
        loan.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        loan.HasOne<WaterVesselType>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.TypeId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        loan.HasOne<Account>().WithMany().HasForeignKey(row => row.CreatedBy).OnDelete(DeleteBehavior.Restrict);

        var movement = model.Entity<WaterVesselMovement>().ToTable("vasilhame_movimento", table => table.HasCheckConstraint(db.Table("vasilhame_movimento_valido"),
            "quantity > 0 AND ABS(pending_delta) <= quantity AND ABS(loan_delta) <= quantity AND (pending_delta = 0 OR loan_delta = 0)"));
        movement.HasAlternateKey(row => row.SequenceNumber);
        movement.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.ActorId, row.Operation }).IsUnique();
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.EventId, row.Kind }).IsUnique();
        movement.HasIndex(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.TypeId, row.Recorded });
        movement.Property(row => row.Kind).HasMaxLength(20);
        movement.Property(row => row.Condition).HasMaxLength(300);
        movement.Property(row => row.InputStamp).HasMaxLength(64);
        movement.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<WaterVesselType>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.TypeId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<WorkEvent>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.EventId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<WaterVesselLoan>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.LoanId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        movement.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
