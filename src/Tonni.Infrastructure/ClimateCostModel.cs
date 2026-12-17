using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateCostModel
{
    public static void Configure(ModelBuilder model)
    {
        var rule = model.Entity<ClimateCommissionRule>().ToTable("regra_comissao_clima");
        rule.Property(row => row.Id).ValueGeneratedNever();
        rule.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasName("climatizacao_regra_comissao_escopo");
        rule.HasIndex(row => new { row.CompanyId, row.BranchId, row.TechnicianId }).IsUnique();
        rule.Property(row => row.Mode).HasMaxLength(30);
        rule.Property(row => row.Rate).HasPrecision(14, 2);
        rule.Property(row => row.Version).IsConcurrencyToken();
        rule.HasOne<Account>().WithMany().HasForeignKey(row => row.TechnicianId).OnDelete(DeleteBehavior.Restrict);
        rule.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        
        var entry = model.Entity<ClimateCostEntry>().ToTable("custo_clima");
        entry.HasAlternateKey(row => row.SequenceNumber);
        entry.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasName("climatizacao_custo_clima_escopo");
        entry.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        entry.Property(row => row.Version).IsConcurrencyToken();
        entry.Property(row => row.Submission).HasMaxLength(64);
        entry.Property(row => row.Category).HasMaxLength(36);
        entry.Property(row => row.Description).HasMaxLength(250);
        entry.Property(row => row.Center).HasMaxLength(120);
        entry.Property(row => row.Beneficiary).HasMaxLength(150);
        entry.Property(row => row.ArchiveReason).HasMaxLength(350);
        entry.Property(row => row.OccurredOn).HasConversion(day => day.ToDateTime(TimeOnly.MinValue), date => DateOnly.FromDateTime(date)).HasColumnType("date");
        entry.Property(row => row.Hours).HasPrecision(12, 2);
        entry.Property(row => row.Distance).HasPrecision(12, 2);
        entry.Property(row => row.UnitRate).HasPrecision(12, 2);
        entry.Property(row => row.Amount).HasPrecision(14, 2);
        entry.Property(row => row.CommissionMode).HasMaxLength(30);
        entry.Property(row => row.CommissionRate).HasPrecision(14, 2);
        entry.Property(row => row.CommissionBasis).HasPrecision(14, 2);
        entry.HasIndex(row => new { row.CompanyId, row.BranchId, row.OccurredOn });
        entry.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.CommissionRuleId }).IsUnique()
            .HasDatabaseName("climatizacao_custo_comissao_ordem");
        entry.HasOne<ClimateCommissionRule>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CommissionRuleId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName("climatizacao_custo_comissao_fk").OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<WorkOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<ClimateCostCenter>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.CostCenterId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict)
            .HasConstraintName("climatizacao_custo_centro_fk");

        var rates = model.Entity<ClimateCostRates>().ToTable("tarifa_custo_clima");
        rates.HasKey(row => new { row.CompanyId, row.BranchId });
        rates.Property(row => row.Version).IsConcurrencyToken();
        rates.Property(row => row.Hourly).HasPrecision(12, 2);
        rates.Property(row => row.Kilometer).HasPrecision(12, 2);
        rates.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
