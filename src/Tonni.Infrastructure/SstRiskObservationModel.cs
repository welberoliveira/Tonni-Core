using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstRiskObservationModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        model.Entity<SstRisk>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id })
            .HasName(db.Table("risco_informe_estabelecimento_uk"));
        var observation = model.Entity<SstRiskObservation>().ToTable("informe_risco");
        observation.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        observation.HasIndex(row => new { row.CompanyId, row.BranchId, row.AuthorId, row.OperationId }).IsUnique();
        observation.HasIndex(row => new { row.CompanyId, row.BranchId, row.Active, row.Day });
        observation.Property(row => row.Type).HasMaxLength(30);
        observation.Property(row => row.Title).HasMaxLength(150);
        observation.Property(row => row.Description).HasMaxLength(1500);
        observation.Property(row => row.Measure).HasMaxLength(1000);
        observation.Property(row => row.Day).HasConversion(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value))
            .HasColumnType("date");
        observation.Property(row => row.Version).IsConcurrencyToken();
        observation.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        observation.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        observation.HasOne<SstRisk>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.RiskId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        observation.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}
