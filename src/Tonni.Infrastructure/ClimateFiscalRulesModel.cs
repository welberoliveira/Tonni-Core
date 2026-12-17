using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateFiscalRulesModel
{
    public static void Configure(ModelBuilder model)
    {
        var rules = model.Entity<ClimateFiscalRules>().ToTable("nfse_configuracao");
        rules.HasKey(row => new { row.CompanyId, row.BranchId });
        rules.HasOne<FiscalIssuer>().WithOne().HasForeignKey<ClimateFiscalRules>(row => new { row.CompanyId, row.BranchId })
            .OnDelete(DeleteBehavior.Restrict);
        rules.Property(row => row.Cnpj).HasMaxLength(14);
        rules.Property(row => row.Municipality).HasMaxLength(7);
        rules.Property(row => row.ServiceCode).HasMaxLength(6);
        rules.Property(row => row.Nbs).HasMaxLength(9);
        rules.Property(row => row.Version).IsConcurrencyToken();

        var series = model.Entity<ClimateDpsSeries>().ToTable("nfse_serie");
        series.HasKey(row => new { row.CompanyId, row.BranchId, row.Cnpj, row.Municipality, row.Series });
        series.HasOne<FiscalIssuer>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId }).OnDelete(DeleteBehavior.Restrict);
        series.Property(row => row.Cnpj).HasMaxLength(14);
        series.Property(row => row.Municipality).HasMaxLength(7);
    }
}
