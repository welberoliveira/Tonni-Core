using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstPpeSignatureModel
{
    public static void Configure(ModelBuilder model)
    {
        var date = new ValueConverter<DateOnly, DateTime>(day => day.ToDateTime(TimeOnly.MinValue), value => DateOnly.FromDateTime(value));
        var signature = model.Entity<SstPpeSignature>().ToTable("epi_assinatura", table =>
            table.HasCheckConstraint("sst_epi_assinatura_origem_v71_ck",
                "(delivery_id IS NOT NULL) + (kit_issue_id IS NOT NULL) + (term_number IS NOT NULL) = 1"));
        signature.HasIndex(row => row.SecretHash).IsUnique();
        signature.HasIndex(row => new { row.CompanyId, row.BranchId, row.SignedAt });
        signature.HasIndex(row => new { row.CompanyId, row.BranchId, row.TermNumber }).IsUnique()
            .HasDatabaseName("sst_epi_termo_numero_uk");
        signature.HasIndex(row => new { row.CompanyId, row.BranchId, row.WorkerId, row.TermNumber })
            .HasDatabaseName("sst_epi_termo_trabalhador_idx");
        signature.Property(row => row.Code).HasMaxLength(10);
        signature.Property(row => row.Signer).HasMaxLength(150);
        signature.Property(row => row.MaskedEmail).HasMaxLength(8);
        signature.Property(row => row.SecretHash).HasMaxLength(64);
        signature.Property(row => row.DocumentHash).HasMaxLength(64);
        signature.Property(row => row.DocumentPdf).HasColumnType("mediumblob");
        signature.Property(row => row.ReceiptPdf).HasColumnType("mediumblob");
        signature.Property(row => row.Consent).HasMaxLength(256);
        signature.Property(row => row.VerifiedEmail).HasMaxLength(1024);
        signature.Property(row => row.ChallengeHash).HasMaxLength(256);
        signature.Property(row => row.ExpiresOn).HasConversion(date).HasColumnType("date");
        signature.Property(row => row.Version).IsConcurrencyToken();
        signature.HasOne<SstPpeDelivery>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.DeliveryId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        signature.HasOne<SstPpeKitIssue>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.WorkerId, Id = row.KitIssueId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.WorkerId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        signature.HasOne<SstWorker>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, Id = row.WorkerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.EstablishmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        signature.HasOne<Account>().WithMany().HasForeignKey(row => row.CreatedBy).OnDelete(DeleteBehavior.Restrict);
    }
}
