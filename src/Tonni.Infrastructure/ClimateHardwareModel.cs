using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateHardwareModel
{
    internal static void Configure(ModelBuilder model)
    {
        var offer = model.Entity<ClimateHardwareOffer>().ToTable("loja_placa_oferta");
        offer.Property(row => row.Sku).HasMaxLength(40);
        offer.Property(row => row.Name).HasMaxLength(120);
        offer.Property(row => row.Description).HasMaxLength(600);
        offer.Property(row => row.Amount).HasPrecision(14, 2);
        offer.Property(row => row.Version).IsConcurrencyToken();
        offer.HasIndex(row => row.Sku).IsUnique();

        var revision = model.Entity<ClimateHardwareOfferRevision>().ToTable("loja_placa_revisao");
        revision.Property(row => row.Name).HasMaxLength(120);
        revision.Property(row => row.Description).HasMaxLength(600);
        revision.Property(row => row.Amount).HasPrecision(14, 2);
        revision.Property(row => row.Actor).HasMaxLength(150);
        revision.HasIndex(row => new { row.OfferId, row.Version }).IsUnique();
        revision.HasOne<ClimateHardwareOffer>().WithMany().HasForeignKey(row => row.OfferId).OnDelete(DeleteBehavior.Restrict);

        var order = model.Entity<ClimateHardwareOrder>().ToTable("loja_placa_pedido");
        order.Property(row => row.Id).ValueGeneratedNever();
        order.Property(row => row.CreationFingerprint).HasMaxLength(64).IsUnicode(false);
        order.Property(row => row.Recipient).HasMaxLength(150);
        order.Property(row => row.PostalCode).HasMaxLength(8).IsUnicode(false);
        order.Property(row => row.Street).HasMaxLength(150);
        order.Property(row => row.StreetNumber).HasMaxLength(24);
        order.Property(row => row.Complement).HasMaxLength(100);
        order.Property(row => row.District).HasMaxLength(100);
        order.Property(row => row.City).HasMaxLength(100);
        order.Property(row => row.State).HasMaxLength(2).IsUnicode(false);
        order.Property(row => row.Total).HasPrecision(14, 2);
        order.Property(row => row.PaymentReference).HasMaxLength(100);
        order.Property(row => row.Carrier).HasMaxLength(100);
        order.Property(row => row.Tracking).HasMaxLength(80);
        order.Property(row => row.TrackingUrl).HasMaxLength(512);
        order.Property(row => row.Version).IsConcurrencyToken();
        order.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        order.HasIndex(row => row.PaymentReference).IsUnique();
        foreach (var fulfillment in new[] { nameof(ClimateHardwareOrder.Paid), nameof(ClimateHardwareOrder.PaymentReference),
            nameof(ClimateHardwareOrder.Shipped), nameof(ClimateHardwareOrder.Carrier), nameof(ClimateHardwareOrder.Tracking),
            nameof(ClimateHardwareOrder.TrackingUrl), nameof(ClimateHardwareOrder.Delivered), nameof(ClimateHardwareOrder.Cancelled) })
            order.Property(fulfillment).Metadata.SetBeforeSaveBehavior(PropertySaveBehavior.Ignore);
        order.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        order.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);

        var line = model.Entity<ClimateHardwareLine>().ToTable("loja_placa_item");
        line.Property(row => row.Sku).HasMaxLength(40);
        line.Property(row => row.Name).HasMaxLength(120);
        line.Property(row => row.Amount).HasPrecision(14, 2);
        line.HasIndex(row => new { row.OrderId, row.Revision, row.OfferId }).IsUnique();
        line.HasOne<ClimateHardwareOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        line.HasOne<ClimateHardwareOffer>().WithMany().HasForeignKey(row => row.OfferId).OnDelete(DeleteBehavior.Restrict);

        var entry = model.Entity<ClimateHardwareEvent>().ToTable("loja_placa_evento");
        entry.Property(row => row.Action).HasMaxLength(45);
        entry.Property(row => row.Actor).HasMaxLength(150);
        entry.HasIndex(row => new { row.OrderId, row.Created });
        entry.HasOne<ClimateHardwareOrder>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.OrderId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
