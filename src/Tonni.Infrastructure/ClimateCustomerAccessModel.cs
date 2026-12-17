using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateCustomerAccessModel
{
    internal static void Configure(ModelBuilder model)
    {
        var access = model.Entity<ClimateCustomerAccess>().ToTable("acesso_cliente_clima");
        access.Property(row => row.Id).ValueGeneratedNever();
        access.Property(row => row.Version).IsConcurrencyToken();
        access.Property(row => row.Name).HasMaxLength(150);
        access.Property(row => row.Email).HasMaxLength(254);
        access.Property(row => row.LoginHash).HasMaxLength(64).IsUnicode(false);
        access.HasIndex(row => row.LoginHash).IsUnique();
        access.HasIndex(row => new { row.ClientUnitId, row.Email }).IsUnique();
        access.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id });
        access.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        access.HasOne<ClimatePlace>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.PlaceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var session = model.Entity<ClimateCustomerSession>().ToTable("sessao_cliente_clima");
        session.HasKey(row => row.Hash);
        session.Property(row => row.Hash).HasMaxLength(64).IsUnicode(false);
        session.HasIndex(row => row.Expires);
        session.HasOne<ClimateCustomerAccess>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.AccessId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
