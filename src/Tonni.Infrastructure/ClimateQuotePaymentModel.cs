using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateQuotePaymentModel
{
    internal static void Configure(ModelBuilder model)
    {
        var settings = model.Entity<ClimateQuotePaymentSettings>().ToTable("pagamento_orcamento_clima");
        settings.HasKey(row => new { row.CompanyId, row.BranchId });
        settings.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        settings.Property(row => row.KeyType).HasMaxLength(10);
        settings.Property(row => row.MaskedKey).HasMaxLength(32);
        settings.Property(row => row.ProtectedKey).HasMaxLength(600);
        settings.Property(row => row.Receiver).HasMaxLength(25);
        settings.Property(row => row.City).HasMaxLength(15);
        settings.Property(row => row.CardRates).HasColumnType("json");
        settings.Property(row => row.Version).IsConcurrencyToken();

        var audit = model.Entity<ClimateQuotePaymentAudit>().ToTable("pagamento_orcamento_clima_historico");
        audit.Property(row => row.Id).ValueGeneratedNever();
        audit.Property(row => row.Actor).HasMaxLength(150);
        audit.Property(row => row.Action).HasMaxLength(50);
        audit.Property(row => row.PreviousKey).HasMaxLength(32);
        audit.Property(row => row.CurrentKey).HasMaxLength(32);
        audit.HasIndex(row => new { row.CompanyId, row.BranchId, row.Created });
        audit.HasOne<ClimateQuotePaymentSettings>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId })
            .OnDelete(DeleteBehavior.Restrict);

        model.Entity<ClimateQuote>().Property(row => row.PaymentSnapshot).HasColumnType("json");
    }
}
