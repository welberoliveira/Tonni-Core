using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SolarCompanyExportModel
{
    internal static void Configure(ModelBuilder model, TonniDb db)
    {
        var export = model.Entity<SolarCompanyExport>().ToTable("empresa_exportacao_solar");
        export.Property(row => row.Id).ValueGeneratedNever();
        export.Property(row => row.Number).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        export.HasAlternateKey(row => row.Number);
        export.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        export.HasIndex(row => new { row.CompanyId, row.RequestedBy, row.Requested });
        export.HasIndex(row => row.Expires);
        export.Property(row => row.BranchScope).HasMaxLength(64).UseCollation("utf8mb4_bin");
        export.Property(row => row.Digest).HasMaxLength(64).UseCollation("utf8mb4_bin");
        export.HasOne<Account>().WithMany().HasForeignKey(row => row.RequestedBy).OnDelete(DeleteBehavior.Restrict);
        var part = model.Entity<SolarCompanyExportPart>().ToTable("empresa_exportacao_solar_parte");
        part.HasKey(row => new { row.CompanyId, row.BranchId, row.ExportId, row.Position });
        part.Property(row => row.Content).HasColumnType("mediumblob");
        part.HasOne<SolarCompanyExport>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ExportId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id })
            .HasConstraintName(db.Table("empresa_exportacao_solar_parte_fk")).OnDelete(DeleteBehavior.Cascade);
    }
}
