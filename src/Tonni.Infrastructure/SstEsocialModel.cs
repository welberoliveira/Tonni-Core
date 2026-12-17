using Microsoft.EntityFrameworkCore;
using Tonni.Modules;

namespace Tonni.Infrastructure;

internal static class SstEsocialModel
{
    public static void Configure(ModelBuilder model)
    {
        var profile = model.Entity<SstEsocialProfile>().ToTable("esocial_empregador");
        profile.HasAlternateKey(row => new { row.CompanyId, row.BranchId, row.Id });
        profile.HasAlternateKey(row => row.SequenceNumber);
        profile.Property(row => row.SequenceNumber).HasColumnType("smallint unsigned").ValueGeneratedOnAdd();
        profile.HasIndex(row => new { row.CompanyId, row.BranchId, row.EmployerId, row.Environment }).IsUnique();
        profile.HasIndex(row => new { row.CompanyId, row.BranchId, row.CreatedBy, row.OperationId }).IsUnique();
        profile.Property(row => row.Environment).HasMaxLength(20);
        profile.Property(row => row.Registration).HasMaxLength(14);
        profile.Property(row => row.Transmitter).HasMaxLength(14);
        profile.Property(row => row.Reference).HasMaxLength(48);
        profile.Property(row => row.Representative).HasMaxLength(150);
        profile.Property(row => row.ValidUntil).HasConversion(day => day.ToDateTime(TimeOnly.MinValue),
            date => DateOnly.FromDateTime(date)).HasColumnType("date");
        profile.Property(row => row.Version).IsConcurrencyToken();
        profile.HasOne<ClientUnit>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.EmployerId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);

        var check = model.Entity<SstEsocialCheck>().ToTable("esocial_certificado_conferencia");
        check.HasIndex(row => new { row.ProfileId, row.ProfileVersion, row.Requested });
        check.HasIndex(row => new { row.ProfileId, row.ActorId, row.OperationId }).IsUnique();
        check.Property(row => row.Actor).HasMaxLength(150);
        check.Property(row => row.Result).HasMaxLength(45);
        check.Property(row => row.Detail).HasMaxLength(350);
        check.Property(row => row.Fingerprint).HasMaxLength(64);
        check.HasOne<SstEsocialProfile>().WithMany().HasForeignKey(row => new { row.CompanyId, row.BranchId, Id = row.ProfileId })
            .HasPrincipalKey(row => new { row.CompanyId, row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
