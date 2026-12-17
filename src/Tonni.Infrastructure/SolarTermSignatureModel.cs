using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SolarTermSignatureModel
{
    internal static void Configure(ModelBuilder model, TonniDb db)
    {
        model.Entity<IssuedStageDocument>().HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id })
            .HasName(db.Table("ordem_documento_escopo_unico"));
        var signature = model.Entity<SolarTermSignature>().ToTable("termo_solar_assinatura");
        signature.HasIndex(row => row.SecretHash).IsUnique();
        signature.HasIndex(row => new { row.CompanyId, row.BranchId, row.OrderId, row.DocumentId });
        signature.Property(row => row.Signer).HasMaxLength(150);
        signature.Property(row => row.Recipient).HasMaxLength(1024);
        signature.Property(row => row.MaskedEmail).HasMaxLength(254);
        signature.Property(row => row.SecretHash).HasMaxLength(64).UseCollation("utf8mb4_bin");
        signature.Property(row => row.ShareSecret).HasMaxLength(512);
        signature.Property(row => row.DocumentHash).HasMaxLength(64).UseCollation("utf8mb4_bin");
        signature.Property(row => row.ChallengeHash).HasMaxLength(512);
        signature.Property(row => row.Consent).HasMaxLength(500);
        signature.Property(row => row.ReceiptPdf).HasColumnType("mediumblob");
        signature.Property(row => row.ExpiresOn).HasConversion(new ValueConverter<DateOnly, DateTime>(
            day => day.ToDateTime(TimeOnly.MinValue), time => DateOnly.FromDateTime(time))).HasColumnType("date");
        signature.Property(row => row.Version).IsConcurrencyToken();
        signature.HasOne<IssuedStageDocument>().WithMany()
            .HasForeignKey(row => new { row.CompanyId, row.BranchId, row.OrderId, Id = row.DocumentId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.OrderId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        signature.HasOne<Account>().WithMany().HasForeignKey(row => row.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
