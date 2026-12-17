using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class ClimateTechnicianModel
{
    public static void Configure(ModelBuilder model)
    {
        var row = model.Entity<ClimateTechnician>();
        row.ToTable("tecnico_clima");
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.Active, item.Name });
        row.HasIndex(item => new { item.CompanyId, item.BranchId, item.AccountId }).IsUnique();
        row.HasIndex(item => new { item.CompanyId, item.InvitationId }).IsUnique();
        row.HasOne<Membership>().WithMany().HasForeignKey(item => new { item.CompanyId, item.BranchId, item.AccountId })
            .HasPrincipalKey(item => new { item.CompanyId, item.BranchId, item.AccountId }).OnDelete(DeleteBehavior.Restrict);
        row.HasOne<Invitation>().WithMany().HasForeignKey(item => new { item.CompanyId, Id = item.InvitationId })
            .HasPrincipalKey(item => new { item.CompanyId, item.Id }).OnDelete(DeleteBehavior.Restrict);
        row.Property(item => item.Id).ValueGeneratedNever();
        row.Property(item => item.Version).IsConcurrencyToken();
        row.Property(item => item.Name).HasMaxLength(150);
        row.Property(item => item.Email).HasMaxLength(254);
        row.Property(item => item.Phone).HasMaxLength(16);
        row.Property(item => item.Registration).HasMaxLength(60);
        row.Property(item => item.Specialty).HasMaxLength(30);
        row.Property(item => item.ProtectedCpf).HasMaxLength(512);
        row.Property(item => item.CpfEnding).HasMaxLength(4);
        row.Property(item => item.PlannedCommission).HasPrecision(5, 2);
        var date = new ValueConverter<DateOnly?, DateTime?>(value => value.HasValue ? value.Value.ToDateTime(TimeOnly.MinValue) : null,
            value => value.HasValue ? DateOnly.FromDateTime(value.Value) : null);
        row.Property(item => item.HiredOn).HasConversion(date).HasColumnType("date");
    }
}
