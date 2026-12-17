using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateSitradModel
{
    internal static void Configure(ModelBuilder model)
    {
        var connection = model.Entity<ClimateSitradConnection>().ToTable("conexao_sitrad_clima");
        connection.Property(row => row.Id).ValueGeneratedNever();
        connection.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        connection.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        connection.HasIndex(row => new { row.CompanyId, row.BranchId, row.Name }).IsUnique();
        connection.Property(row => row.Name).HasMaxLength(120);
        connection.Property(row => row.Server).HasMaxLength(300);
        connection.Property(row => row.Username).HasMaxLength(120);
        connection.Property(row => row.ProtectedPassword).HasMaxLength(1600);
        connection.Property(row => row.CertificateSha256).HasMaxLength(64);
        connection.Property(row => row.CollectorKeyHash).HasMaxLength(64);
        connection.Property(row => row.Version).IsConcurrencyToken();
        connection.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        connection.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        connection.HasOne<Account>().WithMany().HasForeignKey(row => row.CollectorOwnerId).OnDelete(DeleteBehavior.Restrict);

        var point = model.Entity<ClimateSitradPoint>().ToTable("ponto_sitrad_clima");
        point.HasKey(row => new { row.CompanyId, row.BranchId, row.SensorId });
        point.HasIndex(row => new { row.CompanyId, row.BranchId, row.ConnectionId, row.Instrument, row.Channel }).IsUnique();
        point.Property(row => row.Channel).HasMaxLength(60);
        point.Property(row => row.Version).IsConcurrencyToken();
        point.HasOne<ClimateSitradConnection>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ConnectionId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        point.HasOne<ClimateSensor>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.SensorId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
