using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateMaintenancePlanModel
{
    internal static void Configure(ModelBuilder model)
    {
        var plan = model.Entity<ClimateMaintenancePlan>().ToTable("plano_manutencao_clima");
        plan.Property(row => row.Id).ValueGeneratedNever();
        plan.Property(row => row.Version).IsConcurrencyToken();
        plan.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        plan.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        plan.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var revision = model.Entity<ClimateMaintenancePlanRevision>().ToTable("plano_manutencao_clima_revisao");
        revision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.PlanId, row.Revision }).IsUnique();
        revision.Property(row => row.Name).HasMaxLength(120);
        revision.Property(row => row.Frequency).HasMaxLength(24);
        revision.Property(row => row.Notes).HasMaxLength(1100);
        revision.Property(row => row.Types).HasColumnType("json");
        revision.Property(row => row.Items).HasColumnType("json");
        revision.HasOne<ClimateMaintenancePlan>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlanId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        revision.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var application = model.Entity<ClimateMaintenanceApplication>().ToTable("aplicacao_plano_clima");
        application.Property(row => row.Id).ValueGeneratedNever();
        application.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        application.HasIndex(row => new { row.CompanyId, row.BranchId, row.PlanId, row.EquipmentId, row.Active });
        application.Property(row => row.FirstDay).HasConversion(day => day.ToDateTime(TimeOnly.MinValue), day => DateOnly.FromDateTime(day)).HasColumnType("date");
        revision.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.PlanId, row.Id });
        application.HasOne<ClimateMaintenancePlanRevision>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.PlanId, Id = row.RevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.PlanId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        application.HasOne<ClimateEquipment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EquipmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        application.HasOne<ClimateContract>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ContractId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        application.HasOne<Account>().WithMany().HasForeignKey(row => row.TechnicianId).OnDelete(DeleteBehavior.Restrict);

        model.Entity<ClimateRoutine>().HasOne<ClimateMaintenanceApplication>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlanApplicationId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName("climatizacao_rotina_aplicacao_fk").OnDelete(DeleteBehavior.Restrict);
        model.Entity<ClimateRoutine>().Property(row => row.MeterTarget).HasPrecision(14, 2);

        var meter = model.Entity<ClimateMeterReading>().ToTable("leitura_horimetro_clima");
        meter.Property(row => row.Id).ValueGeneratedNever();
        meter.Property(row => row.Hours).HasPrecision(14, 2);
        meter.HasIndex(row => new { row.CompanyId, row.BranchId, row.EquipmentId, row.Hours });
        meter.HasOne<ClimateEquipment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EquipmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        meter.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}
