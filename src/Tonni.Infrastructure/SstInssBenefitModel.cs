using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstInssBenefitModel
{
    public static void Configure(ModelBuilder model)
    {
        var benefit = model.Entity<SstInssBenefit>().ToTable("beneficio_inss");
        benefit.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        benefit.Property(row => row.Number).HasColumnType("smallint unsigned");
        benefit.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).HasDatabaseName("sst_beneficio_inss_numero_uk").IsUnique();
        benefit.HasOne<SstWorker>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id })
            .HasConstraintName("sst_beneficio_inss_trabalhador_fk").OnDelete(DeleteBehavior.Restrict);
        benefit.HasOne<Account>().WithMany().HasForeignKey(row => row.RecorderId)
            .HasConstraintName("sst_beneficio_inss_registrador_fk").OnDelete(DeleteBehavior.Restrict);

        var revision = model.Entity<SstInssBenefitRevision>().ToTable("beneficio_inss_revisao", table =>
            table.HasCheckConstraint("sst_beneficio_inss_validade_check",
                "`version` > 0 AND `kind` IN ('B91','B92','B93','B94','B95') AND (`ends_on` IS NULL OR `ends_on` >= `starts_on`)"));
        revision.Property(row => row.Kind).HasMaxLength(3);
        revision.Property(row => row.StartsOn).HasConversion(day => day.ToDateTime(TimeOnly.MinValue),
            stored => DateOnly.FromDateTime(stored)).HasColumnType("date");
        revision.Property(row => row.EndsOn)
            .HasConversion(day => day.HasValue ? day.Value.ToDateTime(TimeOnly.MinValue) : (DateTime?)null,
                stored => stored.HasValue ? DateOnly.FromDateTime(stored.Value) : (DateOnly?)null).HasColumnType("date");
        revision.Property(row => row.Change).HasMaxLength(20);
        revision.Property(row => row.Author).HasMaxLength(150);
        revision.Property(row => row.ProtectedNumber).HasMaxLength(500);
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).HasDatabaseName("sst_beneficio_inss_operacao_uk").IsUnique();
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.BenefitId, row.Version })
            .HasDatabaseName("sst_beneficio_inss_revisao_uk").IsUnique();
        revision.HasOne<SstInssBenefit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.BenefitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName("sst_beneficio_inss_revisao_fk").OnDelete(DeleteBehavior.Restrict);
    }
}
