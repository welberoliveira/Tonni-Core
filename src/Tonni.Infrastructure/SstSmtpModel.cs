using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstSmtpModel
{
    public static void Configure(ModelBuilder model)
    {
        var profile = model.Entity<SstSmtpProfile>().ToTable("automacao_smtp");
        profile.HasIndex(row => new { row.CompanyId, row.BranchId }).IsUnique();
        profile.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        profile.Property(row => row.Host).HasMaxLength(253);
        profile.Property(row => row.Security).HasMaxLength(16);
        profile.Property(row => row.Username).HasMaxLength(254);
        profile.Property(row => row.ProtectedPassword).HasColumnType("text");
        profile.Property(row => row.SenderName).HasMaxLength(120);
        profile.Property(row => row.SenderEmail).HasMaxLength(254);
        profile.Property(row => row.Version).IsConcurrencyToken();

        var test = model.Entity<SstSmtpTest>().ToTable("automacao_smtp_teste");
        test.HasIndex(row => new { row.CompanyId, row.BranchId, row.ActorId, row.Operation }).IsUnique();
        test.HasIndex(row => new { row.CompanyId, row.BranchId, row.Requested });
        test.HasOne<Branch>().WithMany().HasForeignKey(row => new { row.CompanyId, Id = row.BranchId })
            .HasPrincipalKey(row => new { row.CompanyId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        test.Property(row => row.ProtectedPayload).HasColumnType("text");
        test.Property(row => row.Status).HasMaxLength(40);
        test.Property(row => row.Result).HasMaxLength(240);
    }
}
