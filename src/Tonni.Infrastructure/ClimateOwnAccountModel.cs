using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateOwnAccountModel
{
    internal static void Configure(ModelBuilder model)
    {
        var entry = model.Entity<ClimateOwnAccount>().ToTable("conta_propria_clima");
        entry.Property(row => row.Id).ValueGeneratedNever();
        entry.Property(row => row.Business).HasMaxLength(150);
        entry.Property(row => row.Provider).HasMaxLength(150);
        entry.Property(row => row.WhatsApp).HasMaxLength(15).IsUnicode(false);
        entry.Property(row => row.Version).IsConcurrencyToken();
        entry.HasIndex(row => new { row.CompanyId, row.BranchId, row.Number }).IsUnique();
        entry.HasIndex(row => row.TargetCompanyId).IsUnique();
        entry.HasIndex(row => row.InvitationId).IsUnique();
        entry.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<Branch>().WithMany().HasForeignKey(row => new { CompanyId = row.TargetCompanyId, Id = row.TargetBranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<Invitation>().WithMany().HasForeignKey(row => new { CompanyId = row.TargetCompanyId, Id = row.InvitationId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        entry.HasOne<Account>().WithMany().HasForeignKey(row => row.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}
