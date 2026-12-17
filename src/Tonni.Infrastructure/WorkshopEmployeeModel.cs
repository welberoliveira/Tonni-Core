using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class WorkshopEmployeeModel
{
    public static void Configure(ModelBuilder model, string table)
    {
        var row = model.Entity<WorkshopEmployee>().ToTable(table);
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.Number }).IsUnique();
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.AccountId }).IsUnique();
        row.HasIndex(item => new { item.CompanyId, item.InvitationId }).IsUnique();
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.Active, item.Name });
        row.HasOne<Branch>().WithMany().HasForeignKey(item => new { item.CompanyId, Id = item.BranchId })
            .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        row.HasOne<Membership>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.AccountId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.AccountId }).OnDelete(DeleteBehavior.Restrict);
        row.HasOne<Invitation>().WithMany().HasForeignKey(item => new { item.CompanyId, Id = item.InvitationId })
            .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        row.Property(item => item.Id).ValueGeneratedNever();
        row.Property(item => item.Version).IsConcurrencyToken();
        row.Property(item => item.Name).HasMaxLength(150);
        row.Property(item => item.Job).HasMaxLength(100);
        row.Property(item => item.City).HasMaxLength(100);
        row.Property(item => item.Address).HasMaxLength(250);
        row.Property(item => item.Phone).HasMaxLength(30);
        row.Property(item => item.AlternatePhone).HasMaxLength(30);
        row.Property(item => item.Email).HasMaxLength(254);
        row.Property(item => item.ProtectedCpf).HasMaxLength(512);
        row.Property(item => item.CpfEnding).HasMaxLength(4);
        row.Property(item => item.Commission).HasPrecision(5, 2);
    }
}
