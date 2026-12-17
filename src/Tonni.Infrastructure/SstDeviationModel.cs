using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstDeviationModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var category = model.Entity<SstDeviationCategory>().ToTable("desvio_categoria");
        category.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        category.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        category.HasIndex(row => new { row.CompanyId, row.BranchId, row.ParentId, row.Name }).IsUnique();
        category.Property(row => row.Name).HasMaxLength(100);
        category.Property(row => row.Version).IsConcurrencyToken();
        category.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        category.HasOne<SstDeviationCategory>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ParentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var goal = model.Entity<SstDeviationGoal>().ToTable("desvio_meta");
        goal.HasIndex(row => new { row.CompanyId, row.BranchId, row.AuditorId, row.Year }).IsUnique();
        goal.Property(row => row.Version).IsConcurrencyToken();
        goal.Property(row => row.Route).HasMaxLength(100);
        goal.Property(row => row.InspectionTargets).HasColumnType("json");
        goal.Property(row => row.DeviationTargets).HasColumnType("json");
        goal.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        goal.HasOne<Account>().WithMany().HasForeignKey(row => row.AuditorId).OnDelete(DeleteBehavior.Restrict);
        goal.HasOne<Account>().WithMany().HasForeignKey(row => row.LeaderId).OnDelete(DeleteBehavior.Restrict);
        goal.HasOne<SstEstablishment>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EstablishmentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var inspection = model.Entity<SstInspection>();
        inspection.Property(row => row.ObservedEmployment).HasMaxLength(20);
        inspection.HasOne<SstDeviationCategory>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.DeviationCategoryId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName(db.Table("inspecao_categoria_desvio_fk"))
            .OnDelete(DeleteBehavior.Restrict);
        inspection.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ObservedContractorId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasConstraintName(db.Table("inspecao_terceira_fk"))
            .OnDelete(DeleteBehavior.Restrict);
    }
}
