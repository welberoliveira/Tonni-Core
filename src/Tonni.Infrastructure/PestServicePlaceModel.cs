using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class PestServicePlaceModel
{
    public static void Configure(ModelBuilder model)
    {
        var address = model.Entity<ClientAddress>();
        address.Property(row => row.PestType).HasMaxLength(30);
        address.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id }).HasName("dedetizacao_endereco_local_escopo_unico");

        var place = model.Entity<PestServicePlace>().ToTable("manejo_local_revisao");
        place.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id });
        place.HasIndex(row => new { row.CompanyId, row.BranchId, row.AddressId, row.AddressVersion }).IsUnique();
        place.Property(row => row.Name).HasMaxLength(150);
        place.Property(row => row.City).HasMaxLength(100);
        place.Property(row => row.State).HasMaxLength(2);
        place.Property(row => row.Type).HasMaxLength(30);
        place.HasOne<ClientAddress>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.AddressId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        place.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ClientUnitId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        Link<PestOpportunity>(model, "manejo_oportunidade");
        Link<PestQuote>(model, "manejo_orcamento");
        Link<PestVisit>(model, "manejo_visita");
        Link<PestInspection>(model, "manejo_inspecao");
    }

    private static void Link<T>(ModelBuilder model, string table) where T : class, IPestServicePlaceRecord =>
        model.Entity<T>().HasOne<PestServicePlace>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, Id = row.PlaceId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.ClientUnitId, row.Id }).HasConstraintName($"dedetizacao_{table}_local_fk")
            .OnDelete(DeleteBehavior.Restrict);
}
