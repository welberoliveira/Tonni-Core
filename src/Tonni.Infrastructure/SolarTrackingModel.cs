using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SolarTrackingModel
{
    internal static void Configure(ModelBuilder model)
    {
        var consent = model.Entity<SolarProposalMeasurement>().ToTable("medicao_proposta_solar");
        consent.HasIndex(row => new { row.CompanyId, row.BranchId, row.ConsentAt });
        consent.Property(row => row.LinkHash).HasMaxLength(64).UseCollation("utf8mb4_bin");
        consent.HasOne<SolarProposalRevision>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.RevisionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
