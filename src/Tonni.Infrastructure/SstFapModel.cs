using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstFapModel
{
    public static void Configure(ModelBuilder model)
    {
        var revision = model.Entity<SstFapRevision>().ToTable("fap_revisao", table =>
            table.HasCheckConstraint("sst_fap_fator_check", "`factor` BETWEEN 0.5000 AND 2.0000 AND `year` >= 2010 AND `version` > 0"));
        revision.Property(row => row.Factor).HasPrecision(5, 4);
        revision.Property(row => row.ConsultedOn).HasConversion(day => day.ToDateTime(TimeOnly.MinValue),
            stored => DateOnly.FromDateTime(stored)).HasColumnType("date");
        revision.Property(row => row.Reference).HasMaxLength(200);
        revision.Property(row => row.Change).HasMaxLength(20);
        revision.Property(row => row.Author).HasMaxLength(150);
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.OperationId }).HasDatabaseName("sst_fap_operacao_uk").IsUnique();
        revision.HasIndex(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Year, row.Version })
            .HasDatabaseName("sst_fap_vigencia_revisao_uk").IsUnique();
        revision.HasOne<SstEstablishment>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName("sst_fap_estabelecimento_fk").OnDelete(DeleteBehavior.Restrict);
    }
}
