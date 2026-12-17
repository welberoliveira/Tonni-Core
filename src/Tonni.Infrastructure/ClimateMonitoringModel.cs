using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateMonitoringModel
{
    public static void Configure(ModelBuilder model)
    {
        var sensor = model.Entity<ClimateSensor>().ToTable("sensor_clima");
        sensor.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        sensor.HasIndex(row => new { row.CompanyId, row.BranchId, row.RoomId, row.Name }).IsUnique();
        sensor.HasIndex(row => new { row.CompanyId, row.BranchId, row.Connection, row.Hardware });
        sensor.Property(row => row.Name).HasMaxLength(120);
        sensor.Property(row => row.Connection).HasMaxLength(20);
        sensor.Property(row => row.Hardware).HasMaxLength(100);
        sensor.Property(row => row.Unit).HasMaxLength(2);
        sensor.Property(row => row.Version).IsConcurrencyToken();
        sensor.Property(row => row.Minimum).HasPrecision(8, 3);
        sensor.Property(row => row.Maximum).HasPrecision(8, 3);
        sensor.Property(row => row.Offset).HasPrecision(8, 3);
        sensor.Property(row => row.Setpoint).HasPrecision(8, 3);
        sensor.HasOne<ClimateRoom>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RoomId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        sensor.HasOne<ClimateEquipment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EquipmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var board = model.Entity<ClimateBoard>().ToTable("placa_clima");
        board.HasIndex(row => row.SensorId).IsUnique();
        board.HasIndex(row => new { row.CompanyId, row.BranchId, row.Hardware }).IsUnique();
        board.HasIndex(row => new { row.CompanyId, row.BranchId, row.Serial }).IsUnique();
        board.Property(row => row.Hardware).HasMaxLength(100);
        board.Property(row => row.Model).HasMaxLength(120);
        board.Property(row => row.Serial).HasMaxLength(100);
        board.Property(row => row.KeyHash).HasMaxLength(64);
        board.Property(row => row.Firmware).HasMaxLength(80);
        board.Property(row => row.Version).IsConcurrencyToken();
        board.HasOne<ClimateSensor>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SensorId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        board.HasOne<Account>().WithMany().HasForeignKey(row => row.OwnerId).OnDelete(DeleteBehavior.Restrict);

        var reading = model.Entity<ClimateReading>().ToTable("leitura_sensor_clima");
        reading.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        reading.HasIndex(row => new { row.CompanyId, row.BranchId, row.SensorId, row.OperationId }).IsUnique();
        reading.HasIndex(row => new { row.CompanyId, row.BranchId, row.SensorId, row.Measured }).IsUnique();
        reading.Property(row => row.Source).HasMaxLength(20);
        reading.Property(row => row.Raw).HasPrecision(8, 3);
        reading.Property(row => row.Temperature).HasPrecision(8, 3);
        reading.HasOne<ClimateSensor>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SensorId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        reading.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);

        var rule = model.Entity<ClimateAlarmRule>().ToTable("regra_alarme_clima");
        rule.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        rule.HasIndex(row => new { row.CompanyId, row.BranchId, row.SensorId, row.Name }).IsUnique();
        rule.HasIndex(row => new { row.Scenario, row.Active });
        rule.Property(row => row.Name).HasMaxLength(120);
        rule.Property(row => row.Scenario).HasMaxLength(30);
        rule.Property(row => row.Variation).HasPrecision(8, 3);
        rule.Property(row => row.Direction).HasMaxLength(12);
        rule.Property(row => row.Minimum).HasPrecision(8, 3);
        rule.Property(row => row.Maximum).HasPrecision(8, 3);
        rule.Property(row => row.Version).IsConcurrencyToken();
        rule.HasOne<ClimateSensor>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SensorId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        rule.HasOne<Account>().WithMany().HasForeignKey(row => row.AssigneeId).OnDelete(DeleteBehavior.Restrict);
        rule.HasOne<Account>().WithMany().HasForeignKey(row => row.MonitorOwnerId).OnDelete(DeleteBehavior.Restrict);

        var alarm = model.Entity<ClimateAlarm>().ToTable("alarme_clima");
        alarm.HasIndex(row => new { row.CompanyId, row.BranchId, row.RuleId, row.ReadingId }).IsUnique();
        alarm.HasIndex(row => new { row.CompanyId, row.BranchId, row.Triggered });
        alarm.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId }).IsUnique();
        alarm.HasIndex(row => new { row.CompanyId, row.BranchId, row.RuleId, row.Ended });
        alarm.Property(row => row.RuleName).HasMaxLength(120);
        alarm.Property(row => row.Direction).HasMaxLength(12);
        alarm.Property(row => row.Minimum).HasPrecision(8, 3);
        alarm.Property(row => row.Maximum).HasPrecision(8, 3);
        alarm.Property(row => row.Temperature).HasPrecision(8, 3);
        alarm.Property(row => row.Unit).HasMaxLength(2);
        alarm.Property(row => row.EndReason).HasMaxLength(100);
        alarm.Property(row => row.Note).HasMaxLength(400);
        alarm.Property(row => row.OrderIssue).HasMaxLength(250);
        alarm.Property(row => row.AutomaticOrderDecision).HasMaxLength(140);
        alarm.Property(row => row.Scenario).HasMaxLength(30);
        alarm.Property(row => row.ScenarioEvidence).HasMaxLength(280);
        alarm.Property(row => row.OrderDiagnosis).HasMaxLength(400);
        alarm.Property(row => row.Version).IsConcurrencyToken();
        alarm.HasOne<ClimateAlarmRule>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.RuleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        alarm.HasOne<ClimateReading>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReadingId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        alarm.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        alarm.HasOne<Account>().WithMany().HasForeignKey(row => row.AcknowledgedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
