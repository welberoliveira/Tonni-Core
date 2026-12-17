using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateImportModel
{
    internal static void Configure(ModelBuilder model)
    {
        var import = model.Entity<ClimateAssetImport>().ToTable("importacao_ativo");
        import.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        import.Property(row => row.Kind).HasMaxLength(25);
        import.Property(row => row.Origin).HasMaxLength(150);
        import.Property(row => row.Author).HasMaxLength(150);
        import.Property(row => row.Result).HasColumnType("json");
        import.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        import.HasOne<Account>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
