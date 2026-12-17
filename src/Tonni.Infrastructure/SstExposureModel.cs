using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstExposureModel
{
    public static void Configure(ModelBuilder model)
    {
        var revision = model.Entity<SstExposureRevision>().ToTable("horas_exposicao_revisao", table =>
            table.HasCheckConstraint("sst_exposicao_valores_ck",
                "`hours` >= 0 AND `from` <= `through` AND `version` > 0 AND ("
                + "(`lost_days` IS NULL AND `debited_days` IS NULL) OR (`lost_days` IS NOT NULL AND `debited_days` IS NOT NULL AND `lost_days` >= 0 AND `debited_days` >= 0))"));
        revision.Property(row => row.Hours).HasPrecision(12, 2);
        revision.Property(row => row.From).HasConversion(day => day.ToDateTime(TimeOnly.MinValue),
            stored => DateOnly.FromDateTime(stored)).HasColumnType("date");
        revision.Property(row => row.Through).HasConversion(day => day.ToDateTime(TimeOnly.MinValue),
            stored => DateOnly.FromDateTime(stored)).HasColumnType("date");
        revision.Property(row => row.Reference).HasMaxLength(200);
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.RecordId, row.Version })
            .HasDatabaseName("sst_exposicao_ficha_revisao_uk").IsUnique();
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).HasDatabaseName("sst_exposicao_operacao_uk").IsUnique();
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.From }).HasDatabaseName("sst_exposicao_periodo_ix");
        revision.HasOne<SstEstablishment>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName("sst_exposicao_estabelecimento_fk").OnDelete(DeleteBehavior.Restrict);
    }
}
