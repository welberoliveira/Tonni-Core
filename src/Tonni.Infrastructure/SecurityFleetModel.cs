using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SecurityFleetModel
{
    internal const string VehicleTable = "frota_veiculo";
    internal const string UseTable = "frota_uso";
    internal const string ServiceTable = "frota_registro";

    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var date = new ValueConverter<DateOnly, DateTime>(value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));

        var vehicle = model.Entity<SecurityFleetVehicle>().ToTable(VehicleTable, t =>
            t.HasCheckConstraint(db.Table("frota_veiculo_odometro_ck"), "initial_odometer >= 0 AND odometer >= initial_odometer"));
        vehicle.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        vehicle.HasIndex(row => new { row.CompanyId, row.Plate }).IsUnique();
        vehicle.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        vehicle.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        vehicle.Property(row => row.Number).HasColumnType("smallint unsigned");
        vehicle.Property(row => row.Plate).HasMaxLength(7);
        vehicle.Property(row => row.Name).HasMaxLength(100);
        vehicle.Property(row => row.Model).HasMaxLength(100);
        vehicle.Property(row => row.Note).HasMaxLength(600);
        vehicle.Property(row => row.LastReadingOn).HasConversion(date).HasColumnType("date");
        vehicle.Property(row => row.Version).IsConcurrencyToken();

        var use = model.Entity<SecurityFleetUse>().ToTable(UseTable, t =>
        {
            t.HasCheckConstraint(db.Table("frota_uso_odometro_ck"), "initial_odometer >= 0 AND (final_odometer IS NULL OR final_odometer >= initial_odometer)");
            t.HasCheckConstraint(db.Table("frota_uso_encerramento_ck"),
                "(ended_on IS NULL AND final_odometer IS NULL) OR (ended_on IS NOT NULL AND ended_on >= day AND final_odometer IS NOT NULL)");
        });
        use.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        use.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        use.HasIndex(row => new { row.CompanyId, row.BranchId, row.VehicleId, row.Day });
        use.HasIndex(row => new { row.CompanyId, row.BranchId, row.DriverId, row.EndedOn });
        use.Property(row => row.Number).HasColumnType("smallint unsigned");
        use.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        use.Property(row => row.EndedOn).HasConversion(date).HasColumnType("date");
        use.Property(row => row.Note).HasMaxLength(600);
        use.Property(row => row.CancellationReason).HasMaxLength(300);
        use.Property(row => row.Version).IsConcurrencyToken();
        use.HasOne<SecurityFleetVehicle>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.VehicleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName(db.Table("frota_uso_veiculo_fk")).OnDelete(DeleteBehavior.Restrict);
        use.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName(db.Table("frota_uso_ordem_fk")).OnDelete(DeleteBehavior.Restrict);
        use.HasOne<Account>().WithMany().HasForeignKey(row => row.DriverId).HasConstraintName(db.Table("frota_uso_condutor_fk")).OnDelete(DeleteBehavior.Restrict);

        var service = model.Entity<SecurityFleetServiceRecord>().ToTable(ServiceTable, t =>
        {
            t.HasCheckConstraint(db.Table("frota_registro_tipo_ck"), "kind IN ('abastecimento','manutencao','revisao')");
            t.HasCheckConstraint(db.Table("frota_registro_medidas_ck"),
                "(odometer IS NULL OR odometer >= 0) AND (completed_odometer IS NULL OR completed_odometer >= 0) AND (liters IS NULL OR liters > 0) AND (cost IS NULL OR cost >= 0)");
        });
        service.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        service.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).IsUnique();
        service.HasIndex(row => new { row.CompanyId, row.BranchId, row.VehicleId, row.Day });
        service.Property(row => row.Number).HasColumnType("smallint unsigned");
        service.Property(row => row.Kind).HasMaxLength(15);
        service.Property(row => row.Note).HasMaxLength(600);
        service.Property(row => row.CompletionNote).HasMaxLength(600);
        service.Property(row => row.CancellationReason).HasMaxLength(300);
        service.Property(row => row.Day).HasConversion(date).HasColumnType("date");
        service.Property(row => row.CompletedOn).HasConversion(date).HasColumnType("date");
        service.Property(row => row.Liters).HasPrecision(12, 3);
        service.Property(row => row.Cost).HasPrecision(12, 2);
        service.Property(row => row.Version).IsConcurrencyToken();
        service.HasOne<SecurityFleetVehicle>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.VehicleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName(db.Table("frota_registro_veiculo_fk")).OnDelete(DeleteBehavior.Restrict);
    }
}
