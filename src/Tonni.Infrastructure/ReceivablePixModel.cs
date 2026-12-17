using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ReceivablePixModel
{
    public static void Configure(ModelBuilder model, TonniDb db)
    {
        var settings = model.Entity<ReceivablePixSettings>().ToTable("pix_configuracao");
        settings.HasKey(row => new { row.CompanyId, row.BranchId });
        settings.Property(row => row.Version).IsConcurrencyToken();
        settings.Property(row => row.KeyType).HasMaxLength(5);
        settings.Property(row => row.ProtectedKey).HasMaxLength(512);
        settings.Property(row => row.Receiver).HasMaxLength(25);
        settings.Property(row => row.City).HasMaxLength(15);
        settings.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var charge = model.Entity<ReceivablePixCharge>().ToTable("pix_cobranca", table =>
            table.HasCheckConstraint(db.Table("pix_cobranca_valida"), "amount > 0 AND part_number > 0"));
        charge.HasIndex(row => row.TransactionId).IsUnique();
        charge.HasIndex(row => new { row.CompanyId, row.BranchId, row.ReceivableId, row.PartNumber, row.ReceivableVersion, row.SettingsVersion }).IsUnique();
        charge.Property(row => row.TransactionId).HasMaxLength(25);
        charge.Property(row => row.Receiver).HasMaxLength(25);
        charge.Property(row => row.ProtectedPayload).HasMaxLength(900);
        charge.Property(row => row.Amount).HasPrecision(13, 2);
        charge.HasOne<WorkshopReceivable>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ReceivableId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
