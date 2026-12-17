using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateServiceCatalogModel
{
    public static void Configure(ModelBuilder model)
    {
        var row = model.Entity<ClimateCatalogService>().ToTable("servico_catalogo_clima");
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.Number }).IsUnique();
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.Name, item.Unit }).IsUnique();
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.Active, item.Name });
        row.Property(item => item.Id).ValueGeneratedNever();
        row.Property(item => item.Name).HasMaxLength(120);
        row.Property(item => item.Unit).HasMaxLength(8);
        row.Property(item => item.DefaultPrice).HasPrecision(14, 2);
        row.Property(item => item.Version).IsConcurrencyToken();
    }
}
