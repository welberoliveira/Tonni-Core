using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SolarPlanModel
{
    internal static void Configure(ModelBuilder model, bool solar = true)
    {
        var day = new ValueConverter<DateOnly, DateTime>(
            date => date.ToDateTime(TimeOnly.MinValue), timestamp => DateOnly.FromDateTime(timestamp));
        var offer = model.Entity<SolarPlanOffer>().ToTable(solar ? "plano_solar_oferta" : "assinatura_tonni_oferta");
        offer.HasKey(row => row.Code);
        offer.Property(row => row.Code).HasMaxLength(32).UseCollation("utf8mb4_bin");
        offer.Property(row => row.Name).HasMaxLength(100);
        offer.Property(row => row.Description).HasMaxLength(350);
        offer.Property(row => row.Features).HasColumnType("json");
        offer.Property(row => row.Modules).HasColumnType("json");
        offer.Property(row => row.MonthlyPrice).HasPrecision(12, 2);
        offer.Property(row => row.Version).IsConcurrencyToken();

        var invoice = model.Entity<SolarPlanInvoice>().ToTable(solar ? "plano_solar_fatura" : "assinatura_tonni_fatura");
        invoice.Property(row => row.Id).ValueGeneratedNever();
        invoice.Property(row => row.Number).HasColumnType("smallint unsigned");
        invoice.Property(row => row.OfferCode).HasMaxLength(32).UseCollation("utf8mb4_bin");
        invoice.Property(row => row.PlanName).HasMaxLength(100);
        invoice.Property(row => row.Amount).HasPrecision(12, 2);
        invoice.Property(row => row.Modules).HasColumnType("json");
        invoice.Property(row => row.DueOn).HasConversion(day).HasColumnType("date");
        invoice.Property(row => row.PaidOn).HasConversion(day).HasColumnType("date").HasDefaultValueSql("NULL");
        invoice.Property(row => row.StartsOn).HasConversion(day).HasColumnType("date").HasDefaultValueSql("NULL");
        invoice.Property(row => row.EndsBefore).HasConversion(day).HasColumnType("date").HasDefaultValueSql("NULL");
        invoice.Property(row => row.PixReceiver).HasMaxLength(25);
        invoice.Property(row => row.PixCity).HasMaxLength(15);
        invoice.Property(row => row.ProtectedPixKey).HasMaxLength(512);
        invoice.Property(row => row.PixTransactionId).HasMaxLength(25).UseCollation("utf8mb4_bin");
        invoice.Property(row => row.PixReview).HasMaxLength(48).HasDefaultValueSql("NULL");
        invoice.Property(row => row.PixCheckedAt).HasDefaultValueSql("NULL");
        invoice.Property(row => row.PixReceivedAt).HasDefaultValueSql("NULL");
        invoice.HasIndex(row => row.PixTransactionId).IsUnique();
        invoice.HasIndex(row => new { row.ConfirmedAt, row.PixReview, row.PixCheckedAt });
        invoice.Property(row => row.PaymentReference).HasMaxLength(100).UseCollation("utf8mb4_bin").HasDefaultValueSql("NULL");
        invoice.Property(row => row.ConfirmedBy).HasMaxLength(100).HasDefaultValueSql("NULL");
        invoice.Property(row => row.ConfirmedAt).HasDefaultValueSql("NULL");
        invoice.Property(row => row.CancelledAt).HasDefaultValueSql("NULL");
        invoice.Property(row => row.RenewalCancelledAt).HasDefaultValueSql("NULL");
        invoice.Property(row => row.AccessEndedAt).HasDefaultValueSql("NULL");
        invoice.Property(row => row.ReplacedAt).HasDefaultValueSql("NULL");
        invoice.Property(row => row.UpgradeTerms).HasColumnType("json");
        invoice.Property(row => row.Version).IsConcurrencyToken();
        invoice.HasIndex(row => new { row.CompanyId, row.Number }).IsUnique();
        invoice.HasIndex(row => row.PaymentReference).IsUnique();
        invoice.HasIndex(row => new { row.CompanyId, row.StartsOn, row.EndsBefore });
        invoice.HasOne<SolarPlanOffer>().WithMany().HasForeignKey(row => row.OfferCode).OnDelete(DeleteBehavior.Restrict);

        if (!solar)
        {
            invoice.HasOne<Company>().WithMany().HasForeignKey(row => row.CompanyId).OnDelete(DeleteBehavior.Restrict);
            return;
        }

        var coupon = model.Entity<SolarPlanCoupon>().ToTable("plano_solar_cupom");
        coupon.Property(row => row.Id).ValueGeneratedNever();
        coupon.Property(row => row.CodeHash).HasMaxLength(64).UseCollation("utf8mb4_bin");
        coupon.HasIndex(row => row.CodeHash).IsUnique();
        coupon.Property(row => row.Campaign).HasMaxLength(100);
        coupon.Property(row => row.Modules).HasColumnType("json");
        coupon.Property(row => row.RedeemThrough).HasConversion(day).HasColumnType("date");
        coupon.Property(row => row.CreatedBy).HasMaxLength(100);
        coupon.Property(row => row.DisabledBy).HasMaxLength(100);

        var redemption = model.Entity<SolarCouponRedemption>().ToTable("plano_solar_cupom_empresa");
        redemption.Property(row => row.Id).ValueGeneratedNever();
        redemption.Property(row => row.Campaign).HasMaxLength(100);
        redemption.Property(row => row.Modules).HasColumnType("json");
        redemption.Property(row => row.EndsBefore).HasConversion(day).HasColumnType("date");
        redemption.Property(row => row.AccessEndedAt).HasDefaultValueSql("NULL");
        redemption.HasIndex(row => new { row.CompanyId, row.CouponId }).IsUnique();
        redemption.HasIndex(row => new { row.CompanyId, row.EndsBefore });
        redemption.HasOne<SolarPlanCoupon>().WithMany().HasForeignKey(row => row.CouponId).OnDelete(DeleteBehavior.Restrict);
    }
}
