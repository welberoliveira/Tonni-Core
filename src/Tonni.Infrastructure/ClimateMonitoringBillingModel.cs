using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateMonitoringBillingModel
{
    internal static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(value => value.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var contract = model.Entity<ClimateMonitoringSubscription>().ToTable("assinatura_monitoramento_clima");
        contract.Property(row => row.Id).ValueGeneratedNever();
        contract.Property(row => row.Version).IsConcurrencyToken();
        contract.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        contract.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        contract.HasIndex(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.EndedAt });
        contract.Property(row => row.PointPrice).HasPrecision(12, 2);
        contract.Property(row => row.PlanCode).HasMaxLength(40).IsUnicode(false);
        contract.Property(row => row.PlanName).HasMaxLength(120);
        contract.Property(row => row.MonthlyAmount).HasPrecision(12, 2);
        contract.Property(row => row.FirstPeriod).HasConversion(date).HasColumnType("date");
        contract.Property(row => row.EndReason).HasMaxLength(40);
        contract.HasOne<ClimateCustomerAccess>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.PayerAccessId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        contract.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var point = model.Entity<ClimateMonitoringSubscriptionPoint>().ToTable("assinatura_monitoramento_ponto_clima");
        point.HasKey(row => new { row.CompanyId, row.BranchId, row.SubscriptionId, row.SensorId });
        point.HasIndex(row => new { row.CompanyId, row.BranchId, row.SensorId });
        point.Property(row => row.Name).HasMaxLength(120);
        point.Property(row => row.Place).HasMaxLength(150);
        point.HasOne<ClimateMonitoringSubscription>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SubscriptionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        point.HasOne<ClimateSensor>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SensorId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var invoice = model.Entity<ClimateMonitoringInvoice>().ToTable("assinatura_monitoramento_fatura_clima");
        invoice.HasIndex(row => new { row.CompanyId, row.BranchId, row.SubscriptionId, row.Period }).IsUnique();
        invoice.HasIndex(row => row.TransactionId).IsUnique();
        invoice.HasIndex(row => row.BankReceipt).IsUnique();
        invoice.Property(row => row.Period).HasConversion(date).HasColumnType("date");
        invoice.Property(row => row.DueOn).HasConversion(date).HasColumnType("date");
        invoice.Property(row => row.Amount).HasPrecision(12, 2);
        invoice.Property(row => row.Receiver).HasMaxLength(25);
        invoice.Property(row => row.City).HasMaxLength(15);
        invoice.Property(row => row.ProtectedKey).HasMaxLength(500);
        invoice.Property(row => row.TransactionId).HasMaxLength(25).IsUnicode(false);
        invoice.Property(row => row.BankReceipt).HasMaxLength(32).IsUnicode(false);
        invoice.Property(row => row.Review).HasMaxLength(120);
        invoice.HasOne<ClimateMonitoringSubscription>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SubscriptionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
